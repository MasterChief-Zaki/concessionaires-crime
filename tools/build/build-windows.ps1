<#
.SYNOPSIS
    Builds the packaged Windows release of Concessionaire's Crime.

.DESCRIPTION
    Runs the lint, build and test gate, exports the "Windows Desktop" preset to
    build/windows/ConcessionairesCrime.exe (one exe with the game data embedded, plus the
    ConcessionairesCrime.console.exe wrapper), copies the player files (README.txt from
    tools/build/player-readme.txt) and the llm templates, refuses to package any model or speech settings, key file or
    OpenRouter key (it also scans the packed text and the built exe for "sk-or-v1-"),
    runs the release smoke check twice (each killed after 120 s), checks the folder holds
    exactly the expected files, then zips the folder to build/ConcessionairesCrime-<Version>-win64.zip with a .sha256 beside it.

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
    [string]$Version = '0.4.0',
    [switch]$SkipGate
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$GodotVersion = '4.7.2.stable.mono'
$TemplateUrl = 'https://github.com/godotengine/godot/releases/tag/4.7.2-stable'
$ExeName = 'ConcessionairesCrime'
$Forbidden = @('llm.json', 'speech.json', '*.key', '.env', '*.local.json', '*secret*', 'openrouter_key.bin')
$LlmTemplates = @('llm.example.json', 'llm.openrouter.example.json', 'llm.openrouter-free.example.json')
$SmokeTimeoutMs = 120000
$TextExtensions = @('.json', '.cs', '.cfg', '.csv', '.tscn', '.tres', '.gd', '.md', '.txt', '.import')
$HowToPlayLink = 'For installation, see [setup.md](setup.md).'
$HowToPlayLocal = 'For installation and connecting a model, see README.txt in this folder.'

# Find-KeyLeak: refuses any OpenRouter key marker in the packed files or the build.
. (Join-Path $PSScriptRoot 'KeyGuard.ps1')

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
            (($Forbidden | Where-Object { $name -like $_ }) -or ($name -like '*.bin' -and $path -match '[\\/]user[\\/]')) -and
            -not ($SkipDirectories | Where-Object { $path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) })
        }
}

# Runs one smoke check and returns its exit code. Kills the process tree and fails the build if it
# has not exited within $SmokeTimeoutMs. With -Capture, stdout is saved to a file and printed.
function Invoke-Smoke([string]$What, [string]$Exe, [string[]]$Arguments, [switch]$Capture) {
    $start = @{ FilePath = $Exe; ArgumentList = $Arguments; PassThru = $true }
    $log = Join-Path $BuildDir 'smoke-output.txt'
    if ($Capture) {
        $start.NoNewWindow = $true
        $start.RedirectStandardOutput = $log
    }
    $process = Start-Process @start
    $null = $process.Handle  # keeps the exit code readable after exit in Windows PowerShell
    if (-not $process.WaitForExit($SmokeTimeoutMs)) {
        & taskkill.exe /T /F /PID $process.Id | Out-Null
        Stop-Build "The $What smoke check did not exit within $($SmokeTimeoutMs / 1000) s and was killed."
    }
    $process.WaitForExit()
    $output = ''
    if ($Capture) {
        $output = Get-Content -LiteralPath $log -Raw
        Remove-Item -LiteralPath $log -Force
        Write-Host $output
    }
    [pscustomobject]@{ ExitCode = $process.ExitCode; Output = "$output" }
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

    $leaked = @(Find-KeyLeak $GameDir $TextExtensions @((Join-Path $GameDir '.godot')))
    if ($leaked.Count -gt 0) {
        Stop-Build "An OpenRouter key (sk-or-v1-) is in game/ and would be packed into the build: $($leaked.FullName -join ', ')."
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
    foreach ($llmFile in $LlmTemplates) {
        Copy-Item -LiteralPath (Join-Path $Repo "src\Concessionaire.Llm\$llmFile") -Destination $OutDir
    }
    Copy-Item -LiteralPath (Join-Path $Repo 'LICENSE') -Destination $OutDir
    Copy-Item -LiteralPath (Join-Path $Repo 'game\art\ASSET_CREDITS.md') -Destination (Join-Path $OutDir 'CREDITS.md')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'player-readme.txt') -Destination (Join-Path $OutDir 'README.txt')
    # The repository guide links to docs/setup.md, which is not shipped: point it at README.txt instead.
    $howToPlay = Get-Content -LiteralPath (Join-Path $Repo 'docs\how-to-play.md') -Raw -Encoding UTF8
    if (-not $howToPlay.Contains($HowToPlayLink)) {
        Stop-Build "docs/how-to-play.md no longer contains '$HowToPlayLink'; update `$HowToPlayLink in this script."
    }
    $howToPlay = $howToPlay.Replace($HowToPlayLink, $HowToPlayLocal)
    # The screenshots in docs/media are not shipped either: drop the lines that show them.
    $howToPlay = [regex]::Replace($howToPlay, '(?m)(?:^[ \t]*\r?\n)?^[ \t]*(?:!\[[^\]]*\]\(media/[^)]+\)[ \t]*)+\r?\n', '')
    $howToPlay = [regex]::Replace($howToPlay, '!\[[^\]]*\]\(media/[^)]+\)', '')
    # Keep captions for gameplay clips, but make them plain text because the media files are not shipped.
    $howToPlay = [regex]::Replace($howToPlay, '\[([^\]]+)\]\(media/[^)]+\.mp4\)', '$1')
    if ($howToPlay -match '\]\((?!https?://|#)[^)]+\)') {
        Stop-Build "HOW-TO-PLAY.md would ship a relative link that is not in the zip: $($Matches[0])."
    }
    [IO.File]::WriteAllText((Join-Path $OutDir 'HOW-TO-PLAY.md'), $howToPlay, (New-Object Text.UTF8Encoding $false))

    # 6. Never ship settings or keys (checked again before zipping).
    $leaked = @(Find-Forbidden $OutDir)
    if ($leaked.Count -gt 0) {
        Stop-Build "Settings or keys found in the build: $($leaked.FullName -join ', ')."
    }

    # The exe holds the game data and the assemblies, and the folder the player files: no key may be in any of them.
    $leaked = @(Find-KeyLeak $OutDir)
    if ($leaked.Count -gt 0) {
        Stop-Build "An OpenRouter key (sk-or-v1-) is in the build: $($leaked.FullName -join ', ')."
    }

    # 7. Smoke runs.
    Write-Step 'Smoke check, headless'
    $smoke = Invoke-Smoke 'headless' $ConsolePath @('--headless', '--', '--smoke') -Capture
    if ($smoke.ExitCode -ne 0 -or $smoke.Output -notmatch 'SMOKE OK') {
        Stop-Build "The headless smoke check failed (exit $($smoke.ExitCode))."
    }

    Write-Step 'Smoke check, windowed'
    $smoke = Invoke-Smoke 'windowed' $ExePath @('--', '--smoke', '--smoke-frames=120')
    if ($smoke.ExitCode -ne 0) {
        Stop-Build "The windowed smoke check failed (exit $($smoke.ExitCode))."
    }

    # 8. Check again just before zipping: nothing forbidden, no key marker, and exactly the expected files.
    $leaked = @(Find-Forbidden $OutDir)
    if ($leaked.Count -gt 0) {
        Stop-Build "Settings or keys found in the build: $($leaked.FullName -join ', ')."
    }
    $leaked = @(Find-KeyLeak $OutDir)
    if ($leaked.Count -gt 0) {
        Stop-Build "An OpenRouter key (sk-or-v1-) is in the build: $($leaked.FullName -join ', ')."
    }
    $expected = @("$ExeName.exe", "$ExeName.console.exe") + $LlmTemplates + @('LICENSE', 'CREDITS.md', 'HOW-TO-PLAY.md', 'README.txt') +
        @($dataDirs | ForEach-Object { $_.Name })
    $actual = @(Get-ChildItem -LiteralPath $OutDir -Force | ForEach-Object { $_.Name })
    $extra = @($actual | Where-Object { $expected -notcontains $_ })
    $missing = @($expected | Where-Object { $actual -notcontains $_ })
    if ($extra.Count -gt 0 -or $missing.Count -gt 0) {
        Stop-Build "build/windows does not hold the expected files. Unexpected: [$($extra -join ', ')]. Missing: [$($missing -join ', ')]."
    }

    # 9. Zip and checksum.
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
