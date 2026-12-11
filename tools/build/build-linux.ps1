<#
.SYNOPSIS
    Builds the packaged Linux (x86_64) release of Concessionaire's Crime. Experimental.

.DESCRIPTION
    Runs on Linux in PowerShell 7 (natively, in WSL, or in the container from tools/linux). Runs the lint,
    build and test gate, refuses to package any model or speech settings, key file or OpenRouter key,
    exports the "Linux" preset to build/linux/ConcessionairesCrime.x86_64 (one binary with the game data
    and the .NET assemblies embedded), copies the player files (README.txt from
    tools/build/player-readme-linux.txt) and the llm templates, runs the release smoke check headless and,
    when a display is available, windowed (each killed after 120 s), writes MANIFEST.txt (sha256sum format)
    into the folder, checks the folder holds exactly the expected files, then packs it into a reproducible
    build/ConcessionairesCrime-<Version>-linux-x86_64.tar.gz with one top folder and the binary at mode 0755,
    with a .sha256 beside it in sha256sum format.

    Exits 0 on success. On failure it prints one line starting "BUILD FAILED:" and exits 1.

.PARAMETER Godot
    Path to Godot_v4.7.2-stable_mono_linux.x86_64. Defaults to $env:GODOT.

.PARAMETER Version
    Release version. Must match application/product_version in game/export_presets.cfg.

.PARAMETER SkipGate
    Skip dotnet format, build and test.

.PARAMETER WindowedSmoke
    Auto (default): run the windowed smoke check when DISPLAY or WAYLAND_DISPLAY is set, and fail the build
    if it fails. Optional: run it when a display exists but only warn on failure (software rendering in a
    container). Skip: do not run it.

.EXAMPLE
    pwsh tools/build/build-linux.ps1 -Godot ~/godot/Godot_v4.7.2-stable_mono_linux.x86_64 -Version 0.4.0
#>
#Requires -Version 7
[CmdletBinding()]
param(
    [string]$Godot = $env:GODOT,
    [string]$Version = '0.4.0',
    [switch]$SkipGate,
    [ValidateSet('Auto', 'Optional', 'Skip')]
    [string]$WindowedSmoke = 'Auto'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

. (Join-Path $PSScriptRoot 'BuildCommon.ps1')

$BinName = 'ConcessionairesCrime.x86_64'
$PackageName = "ConcessionairesCrime-$Version-linux-x86_64"
$SmokeTimeoutMs = 120000

if (-not $IsLinux) {
    Stop-Build 'build-linux.ps1 runs on Linux (PowerShell 7). On Windows, use WSL or tools/linux/run-in-docker.ps1.'
}

$Repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$GameDir = Join-Path $Repo 'game'
$BuildDir = Join-Path $Repo 'build'
$OutDir = Join-Path $BuildDir 'linux'
$BinPath = Join-Path $OutDir $BinName
$StageRoot = Join-Path $BuildDir 'linux-package'
$TarPath = Join-Path $BuildDir "$PackageName.tar.gz"
$HashPath = "$TarPath.sha256"

# Runs one smoke check and returns its exit code and output. Kills the process tree and fails (or, with
# -Optional, warns) if it has not exited within $SmokeTimeoutMs.
function Invoke-Smoke([string]$What, [string[]]$Arguments, [switch]$Optional) {
    $log = Join-Path $BuildDir "smoke-$What.txt"
    $err = Join-Path $BuildDir "smoke-$What.err.txt"
    $process = Start-Process -FilePath $BinPath -ArgumentList $Arguments -PassThru -NoNewWindow `
        -RedirectStandardOutput $log -RedirectStandardError $err
    if (-not $process.WaitForExit($SmokeTimeoutMs)) {
        $process.Kill($true)
        $process.WaitForExit()
        $reason = "The $What smoke check did not exit within $($SmokeTimeoutMs / 1000) s and was killed."
        if ($Optional) {
            Write-Warning $reason
            return [pscustomobject]@{ ExitCode = -1; Output = '' }
        }
        Stop-Build $reason
    }
    $process.WaitForExit()
    $output = Get-Content -LiteralPath $log -Raw
    $errors = Get-Content -LiteralPath $err -Raw
    Remove-Item -LiteralPath $log, $err -Force
    Write-Host $output
    if ($process.ExitCode -ne 0 -and $errors) {
        Write-Host $errors
    }
    [pscustomobject]@{ ExitCode = $process.ExitCode; Output = "$output" }
}

# Godot.
if ([string]::IsNullOrWhiteSpace($Godot)) {
    Stop-Build 'Godot not given. Pass -Godot <path to Godot_v4.7.2-stable_mono_linux.x86_64> or set $env:GODOT.'
}
if (-not (Test-Path -LiteralPath $Godot -PathType Leaf)) {
    Stop-Build "Godot not found at $Godot."
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path

Assert-Version $GameDir $Version

Push-Location $Repo
try {
    # 1. The gate.
    Invoke-Gate -Skip:$SkipGate

    # 2. Export templates (free, official), in Godot's data folder.
    $dataHome = if ($env:XDG_DATA_HOME) { $env:XDG_DATA_HOME } else { Join-Path $HOME '.local/share' }
    $templates = Join-Path $dataHome "godot/export_templates/$GodotVersion"
    if (-not (Test-Path -LiteralPath (Join-Path $templates 'linux_release.x86_64'))) {
        Stop-Build ("Godot $GodotVersion export templates are missing from $templates. Download " +
            "Godot_v4.7.2-stable_mono_export_templates.tpz (free) from $TemplateUrl, check it against " +
            'SHA512-SUMS.txt there, then install it with Editor > Manage Export Templates > Install From File ' +
            "(or unzip its templates/ folder to $templates).")
    }

    # Anything matching the preset's include filter is packed into the binary, so refuse local settings in game/.
    Assert-NoSecrets $GameDir 'game/ (it would be packed into the build)' $TextExtensions @((Join-Path $GameDir '.godot'))

    # 3. Import and export.
    foreach ($dir in @($OutDir, $StageRoot)) {
        if (Test-Path -LiteralPath $dir) {
            Remove-Item -LiteralPath $dir -Recurse -Force
        }
    }
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

    Write-Step 'Importing assets'
    Invoke-Checked 'Godot import' { & $Godot --headless --path $GameDir --import }

    Write-Step "Exporting $BinName"
    Invoke-Checked 'Godot export' { & $Godot --headless --path $GameDir --export-release 'Linux' $BinPath }
    if (-not (Test-Path -LiteralPath $BinPath)) {
        Stop-Build "The export wrote no $BinName."
    }
    & chmod 0755 $BinPath

    # A single binary: the .NET build outputs should be embedded.
    $dataDirs = @(Get-ChildItem -LiteralPath $OutDir -Directory -Filter 'data_*')
    if ($dataDirs.Count -gt 0) {
        Write-Warning "Godot wrote $($dataDirs.Name -join ', ') beside the binary; it ships inside the archive and must stay next to it."
    }

    # 4. Player files, then no settings or keys anywhere in the folder, the binary included.
    Write-Step 'Copying player files'
    Copy-PlayerFiles $Repo $OutDir (Join-Path $PSScriptRoot 'player-readme-linux.txt')
    Assert-NoSecrets $OutDir 'the build'

    # 5. Smoke runs. The renderer line says whether the run fell back to the Compatibility renderer.
    Write-Step 'Smoke check, headless'
    $smoke = Invoke-Smoke 'headless' @('--headless', '--', '--smoke')
    if ($smoke.ExitCode -ne 0 -or $smoke.Output -notmatch 'SMOKE OK') {
        Stop-Build "The headless smoke check failed (exit $($smoke.ExitCode))."
    }

    $hasDisplay = -not [string]::IsNullOrEmpty($env:DISPLAY) -or -not [string]::IsNullOrEmpty($env:WAYLAND_DISPLAY)
    if ($WindowedSmoke -eq 'Skip' -or -not $hasDisplay) {
        Write-Step 'Skipping the windowed smoke check (no display, or -WindowedSmoke Skip)'
    }
    else {
        $optional = $WindowedSmoke -eq 'Optional'
        Write-Step "Smoke check, windowed$(if ($optional) { ' (optional)' })"
        $smoke = Invoke-Smoke 'windowed' @('--', '--smoke', '--smoke-frames=120') -Optional:$optional
        if ($smoke.ExitCode -ne 0) {
            if ($optional) {
                Write-Warning "The windowed smoke check failed (exit $($smoke.ExitCode)); carrying on, as -WindowedSmoke Optional asks."
            }
            else {
                Stop-Build "The windowed smoke check failed (exit $($smoke.ExitCode))."
            }
        }
    }

    # Godot may leave logs or caches beside the binary after a run; none of them ship.
    Get-ChildItem -LiteralPath $OutDir -Force | Where-Object { $_.Name -like '*.log' } | Remove-Item -Force

    # 6. Manifest: every shipped file's SHA-256, so `sha256sum -c MANIFEST.txt` checks an extracted copy.
    Write-Step 'Writing MANIFEST.txt'
    $manifest = New-Object Text.StringBuilder
    Get-ChildItem -LiteralPath $OutDir -Recurse -File -Force |
        ForEach-Object { [IO.Path]::GetRelativePath($OutDir, $_.FullName).Replace('\', '/') } |
        Sort-Object -CaseSensitive |
        ForEach-Object { [void]$manifest.Append((Get-Sha256Line (Join-Path $OutDir $_) $_)) }
    [IO.File]::WriteAllText((Join-Path $OutDir 'MANIFEST.txt'), $manifest.ToString(), [Text.Encoding]::ASCII)

    # 7. Check again just before packing: nothing forbidden, no key marker, and exactly the expected files.
    Assert-NoSecrets $OutDir 'the build'
    $expected = @($BinName) + $LlmTemplates + @('LICENSE', 'CREDITS.md', 'HOW-TO-PLAY.md', 'README.txt', 'MANIFEST.txt') +
        @($dataDirs | ForEach-Object { $_.Name })
    Assert-ExactFiles $OutDir $expected

    # 8. A reproducible tar.gz: one top folder, sorted names, fixed owner and times (the commit's), fixed
    # modes (0755 for the binary and folders, 0644 for the rest) and a gzip header without a timestamp.
    Write-Step "Packing $PackageName.tar.gz"
    $stage = Join-Path $StageRoot $PackageName
    New-Item -ItemType Directory -Path $StageRoot -Force | Out-Null
    Copy-Item -LiteralPath $OutDir -Destination $stage -Recurse
    & find $stage -type d -exec chmod 0755 '{}' +
    & find $stage -type f -exec chmod 0644 '{}' +
    & chmod 0755 (Join-Path $stage $BinName)
    $epoch = if ($env:SOURCE_DATE_EPOCH) { $env:SOURCE_DATE_EPOCH } else { "$(& git -c "safe.directory=$Repo" -C $Repo log -1 --format=%ct)".Trim() }
    if ($epoch -notmatch '^\d+$') {
        Stop-Build 'No commit time for the archive. Set SOURCE_DATE_EPOCH or build from a Git checkout.'
    }
    foreach ($old in @($TarPath, $HashPath)) {
        if (Test-Path -LiteralPath $old) {
            Remove-Item -LiteralPath $old -Force
        }
    }
    $tarFile = "$TarPath.tar"
    Invoke-Checked 'tar' {
        & tar --sort=name --format=gnu --mtime="@$epoch" --owner=0 --group=0 --numeric-owner `
            -C $StageRoot -cf $tarFile $PackageName
    }
    Invoke-Checked 'gzip' { & gzip -n -9 -f $tarFile }
    Move-Item -LiteralPath "$tarFile.gz" -Destination $TarPath -Force
    Remove-Item -LiteralPath $StageRoot -Recurse -Force

    # The archive must carry the binary executable, under the one top folder.
    $listing = & tar -tvzf $TarPath
    $binLine = @($listing | Where-Object { $_ -match "\s$([regex]::Escape("$PackageName/$BinName"))$" })
    if ($binLine.Count -ne 1 -or $binLine[0] -notmatch '^-rwxr-xr-x') {
        Stop-Build "The archive does not hold $PackageName/$BinName at mode 0755."
    }
    $outside = @($listing | Where-Object { $_ -notmatch "\s$([regex]::Escape($PackageName))/" })
    if ($outside.Count -gt 0) {
        Stop-Build "The archive holds entries outside $PackageName/: $($outside -join '; ')."
    }

    # 9. Checksum, in sha256sum format.
    $hashLine = Get-Sha256Line $TarPath ([IO.Path]::GetFileName($TarPath))
    [IO.File]::WriteAllText($HashPath, $hashLine, [Text.Encoding]::ASCII)

    $size = (Get-Item -LiteralPath $BinPath).Length / 1MB
    Write-Host ("Built {0} ({1:N1} MB)" -f $BinPath, $size) -ForegroundColor Green
    Write-Host "Archive: $TarPath" -ForegroundColor Green
    Write-Host "SHA256:  $($hashLine.Split(' ')[0])" -ForegroundColor Green
}
finally {
    Pop-Location
}
exit 0
