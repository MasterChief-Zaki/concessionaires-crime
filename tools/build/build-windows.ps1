<#
.SYNOPSIS
    Builds the packaged Windows release of Concessionaire's Crime.

.DESCRIPTION
    Runs the lint, build and test gate, exports the "Windows Desktop" preset to
    build/windows/ConcessionairesCrime.exe (one exe with the game data embedded, plus the
    ConcessionairesCrime.console.exe wrapper), copies the player files, refuses to package
    any model or speech settings or keys, runs the release smoke check twice, then zips the
    folder to build/ConcessionairesCrime-<Version>-win64.zip with a .sha256 beside it.

    Exits 0 on success. On failure it prints one line starting "BUILD FAILED:" and exits 1.

.PARAMETER Godot
    Path to Godot_v4.7.2-stable_mono_win64.exe (or its _console.exe). Defaults to $env:GODOT.

.PARAMETER Version
    Release version. Must match application/product_version in game/export_presets.cfg.

.PARAMETER SkipGate
    Skip dotnet format, build and test.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/build/build-windows.ps1 -Godot C:\Godot\Godot_v4.7.2-stable_mono_win64.exe
#>
[CmdletBinding()]
param(
    [string]$Godot = $env:GODOT,
    [string]$Version = '0.1.0',
    [switch]$SkipGate
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$GodotVersion = '4.7.2.stable.mono'
$TemplateUrl = 'https://github.com/godotengine/godot/releases/tag/4.7.2-stable'
$ExeName = 'ConcessionairesCrime'
$Forbidden = @('llm.json', 'speech.json', '*.key', '.env')

function Stop-Build([string]$Reason) {
    Write-Host "BUILD FAILED: $Reason" -ForegroundColor Red
    exit 1
}

function Write-Step([string]$Text) {
    Write-Host "==> $Text" -ForegroundColor Cyan
}

function Find-Forbidden([string]$Root, [string[]]$SkipDirectories = @()) {
    Get-ChildItem -LiteralPath $Root -Recurse -Force -File -ErrorAction SilentlyContinue |
        Where-Object {
            $name = $_.Name
            $path = $_.FullName
            ($Forbidden | Where-Object { $name -like $_ }) -and
            -not ($SkipDirectories | Where-Object { $path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) })
        }
}

function Invoke-Checked([string]$What, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) {
        Stop-Build "$What failed (exit $LASTEXITCODE)."
    }
}

$Repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$GameDir = Join-Path $Repo 'game'
$BuildDir = Join-Path $Repo 'build'
$OutDir = Join-Path $BuildDir 'windows'
$ExePath = Join-Path $OutDir "$ExeName.exe"
$ConsolePath = Join-Path $OutDir "$ExeName.console.exe"
$ZipPath = Join-Path $BuildDir "$ExeName-$Version-win64.zip"
$HashPath = "$ZipPath.sha256"

# Godot: prefer the _console.exe beside the given exe, so its output reaches this terminal.
if ([string]::IsNullOrWhiteSpace($Godot)) {
    Stop-Build 'Godot not given. Pass -Godot <path to Godot_v4.7.2-stable_mono_win64.exe> or set $env:GODOT.'
}
if (-not (Test-Path -LiteralPath $Godot -PathType Leaf)) {
    Stop-Build "Godot not found at $Godot."
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path
if ($Godot -notmatch '_console\.exe$') {
    $console = [IO.Path]::ChangeExtension($Godot, $null).TrimEnd('.') + '_console.exe'
    if (Test-Path -LiteralPath $console) {
        $Godot = $console
    }
}

$preset = Get-Content -LiteralPath (Join-Path $GameDir 'export_presets.cfg') -Raw
if ($preset -notmatch 'application/product_version="([^"]*)"') {
    Stop-Build 'game/export_presets.cfg has no application/product_version.'
}
if ($Matches[1] -ne $Version) {
    Stop-Build "Version $Version does not match application/product_version $($Matches[1]) in game/export_presets.cfg."
}

Push-Location $Repo
try {
    # 1. The gate.
    if ($SkipGate) {
        Write-Step 'Skipping the format, build and test gate'
    }
    else {
        Write-Step 'Gate: format, build, test'
        Invoke-Checked 'dotnet format' { dotnet format Concessionaire.sln --verify-no-changes }
        Invoke-Checked 'dotnet build' { dotnet build Concessionaire.sln --nologo -v q }
        Invoke-Checked 'dotnet test' { dotnet test Concessionaire.sln --nologo -v q }
    }

    # 2. Export templates (free, official).
    $templates = Join-Path $env:APPDATA "Godot\export_templates\$GodotVersion"
    if (-not (Test-Path -LiteralPath (Join-Path $templates 'windows_release_x86_64.exe'))) {
        Stop-Build ("Godot $GodotVersion export templates are missing from $templates. Download " +
            "Godot_v4.7.2-stable_mono_export_templates.tpz (free) from $TemplateUrl, check it against " +
            'SHA512-SUMS.txt there, then install it with Editor > Manage Export Templates > Install From File.')
    }

    # Anything matching the preset's include filter is packed into the exe, so refuse local settings in game/.
    $leaked = @(Find-Forbidden $GameDir @((Join-Path $GameDir '.godot')))
    if ($leaked.Count -gt 0) {
        Stop-Build "Local settings or keys in game/ would be packed into the build: $($leaked.FullName -join ', ')."
    }

    # 3. Import and export.
    if (Test-Path -LiteralPath $OutDir) {
        Remove-Item -LiteralPath $OutDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

    Write-Step 'Importing assets'
    Invoke-Checked 'Godot import' { & $Godot --headless --path $GameDir --import }

    Write-Step "Exporting $ExeName.exe"
    Invoke-Checked 'Godot export' { & $Godot --headless --path $GameDir --export-release 'Windows Desktop' $ExePath }
    if (-not (Test-Path -LiteralPath $ExePath)) {
        Stop-Build "The export wrote no $ExeName.exe."
    }
    if (-not (Test-Path -LiteralPath $ConsolePath)) {
        Stop-Build "The export wrote no $ExeName.console.exe."
    }

    # 4. Single exe: the .NET build outputs should be embedded.
    $dataDirs = @(Get-ChildItem -LiteralPath $OutDir -Directory -Filter 'data_*')
    if ($dataDirs.Count -gt 0) {
        Write-Warning "Godot wrote $($dataDirs.Name -join ', ') beside the exe; it ships inside the zip and must stay next to the exe."
    }

    # 5. Player files.
    Write-Step 'Copying player files'
    Copy-Item -LiteralPath (Join-Path $Repo 'src\Concessionaire.Llm\llm.example.json') -Destination $OutDir
    Copy-Item -LiteralPath (Join-Path $Repo 'LICENSE') -Destination $OutDir
    Copy-Item -LiteralPath (Join-Path $Repo 'game\art\ASSET_CREDITS.md') -Destination (Join-Path $OutDir 'CREDITS.md')
    Copy-Item -LiteralPath (Join-Path $Repo 'docs\how-to-play.md') -Destination (Join-Path $OutDir 'HOW-TO-PLAY.md')

    # 6. Never ship settings or keys.
    $leaked = @(Find-Forbidden $OutDir)
    if ($leaked.Count -gt 0) {
        Stop-Build "Settings or keys found in the build: $($leaked.FullName -join ', ')."
    }

    # 7. Smoke runs.
    Write-Step 'Smoke check, headless'
    $output = & $ConsolePath --headless -- --smoke | Out-String
    $code = $LASTEXITCODE
    Write-Host $output
    if ($code -ne 0 -or $output -notmatch 'SMOKE OK') {
        Stop-Build "The headless smoke check failed (exit $code)."
    }

    Write-Step 'Smoke check, windowed'
    $process = Start-Process -FilePath $ExePath -ArgumentList '--', '--smoke', '--smoke-frames=120' -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        Stop-Build "The windowed smoke check failed (exit $($process.ExitCode))."
    }

    # 8. Zip and checksum.
    Write-Step "Zipping $([IO.Path]::GetFileName($ZipPath))"
    foreach ($old in @($ZipPath, $HashPath)) {
        if (Test-Path -LiteralPath $old) {
            Remove-Item -LiteralPath $old -Force
        }
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($OutDir, $ZipPath, [IO.Compression.CompressionLevel]::Optimal, $false)
    $hash = (Get-FileHash -LiteralPath $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($HashPath, "$hash  $([IO.Path]::GetFileName($ZipPath))`n", [Text.Encoding]::ASCII)

    $size = (Get-Item -LiteralPath $ExePath).Length / 1MB
    Write-Host ("Built {0} ({1:N1} MB)" -f $ExePath, $size) -ForegroundColor Green
    Write-Host "Zip:    $ZipPath" -ForegroundColor Green
    Write-Host "SHA256: $hash" -ForegroundColor Green
}
finally {
    Pop-Location
}
exit 0
