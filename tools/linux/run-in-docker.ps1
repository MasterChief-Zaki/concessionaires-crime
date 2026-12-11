<#
.SYNOPSIS
    Builds and tests the Linux release in a Docker container (Ubuntu 24.04), from Windows or Linux.

.DESCRIPTION
    1. Checks the official Godot 4.7.2 .NET files you downloaded against SHA512-SUMS.txt, and stages the
       Linux editor and the x86_64 Linux export templates as the image's "godot" build context.
    2. Builds the image from tools/linux/Dockerfile (Ubuntu 24.04, .NET SDKs, PowerShell 7, Godot, Xvfb
       with lavapipe, D-Bus and gnome-keyring). Docker caches it after the first build.
    3. Archives the commit -Ref (committed files only, so the test matches what would ship) and runs
       tools/linux/container-run.sh on it in the container: the gate, the export and package with the
       headless smoke check and a non-blocking windowed one, a non-blocking Compatibility fallback run,
       and the keyring tests.

    The work tree and the NuGet cache live in named volumes (concessionaire-linux-work and
    concessionaire-linux-nuget), so the Godot import is reused between runs. The archive, its .sha256,
    the logs and summary.txt land in -Out. Exits with the container's exit code.

.PARAMETER Downloads
    Folder holding Godot_v4.7.2-stable_mono_linux_x86_64.zip, Godot_v4.7.2-stable_mono_export_templates.tpz
    and SHA512-SUMS.txt from https://github.com/godotengine/godot/releases/tag/4.7.2-stable (subfolders are
    searched too).

.PARAMETER Version
    Version passed to build-linux.ps1; must match application/product_version in game/export_presets.cfg.

.PARAMETER Ref
    The commit to build. Defaults to HEAD.

.PARAMETER Steps
    Comma list of gate, package, fallback, keyring. Defaults to all four.

.PARAMETER Out
    Where results go. Defaults to build/linux-docker in the repository.

.PARAMETER Memory
    Memory limit for the container. Defaults to 6g.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/linux/run-in-docker.ps1 -Downloads D:\godot-4.7.2 -Version 0.4.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Downloads,
    [string]$Version = '0.4.0',
    [string]$Ref = 'HEAD',
    [string]$Steps = 'gate,package,fallback,keyring',
    [string]$Out,
    [string]$Memory = '6g',
    [string]$Image = 'concessionaire-linux:4.7.2'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$EditorZip = 'Godot_v4.7.2-stable_mono_linux_x86_64.zip'
$TemplatesTpz = 'Godot_v4.7.2-stable_mono_export_templates.tpz'
$TemplateFiles = @('templates/linux_release.x86_64', 'templates/linux_debug.x86_64', 'templates/version.txt')

function Stop-Run([string]$Reason) {
    Write-Host "DOCKER RUN FAILED: $Reason" -ForegroundColor Red
    exit 1
}

function Find-Download([string]$Name) {
    $found = @(Get-ChildItem -LiteralPath $Downloads -Recurse -File -Filter $Name -ErrorAction SilentlyContinue)
    if ($found.Count -eq 0) {
        Stop-Run "$Name is not under $Downloads. Download it from https://github.com/godotengine/godot/releases/tag/4.7.2-stable."
    }
    $found[0].FullName
}

function Assert-Sha512([string]$Path, [string]$Sums) {
    $name = [IO.Path]::GetFileName($Path)
    $line = Get-Content -LiteralPath $Sums | Where-Object { $_ -match "^([0-9a-f]{128})\s+\*?$([regex]::Escape($name))$" } | Select-Object -First 1
    if (-not $line) {
        Stop-Run "SHA512-SUMS.txt has no line for $name."
    }
    $expected = ($line -split '\s+')[0]
    $actual = (Get-FileHash -LiteralPath $Path -Algorithm SHA512).Hash.ToLowerInvariant()
    if ($actual -ne $expected) {
        Stop-Run "$name does not match SHA512-SUMS.txt; download it again."
    }
    Write-Host "SHA-512 ok: $name"
}

$Repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (-not $Out) {
    $Out = Join-Path $Repo 'build/linux-docker'
}
New-Item -ItemType Directory -Path $Out -Force | Out-Null
$Out = (Resolve-Path -LiteralPath $Out).Path

& docker version --format '{{.Server.Version}}' | Out-Null
if ($LASTEXITCODE -ne 0) {
    Stop-Run 'Docker is not running. Start Docker Desktop (or the Docker daemon) and try again.'
}

# The container is heavy (the Godot import and export); keep room for the rest of the machine.
if ($env:OS -eq 'Windows_NT') {
    $freeGb = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB
    if ($freeGb -lt 6) {
        Stop-Run ("Only {0:N1} GB of RAM is free; close something and try again (6 GB needed)." -f $freeGb)
    }
}

# 1. Stage the checked Godot files as the "godot" build context.
$sums = Find-Download 'SHA512-SUMS.txt'
$zip = Find-Download $EditorZip
$tpz = Find-Download $TemplatesTpz
Assert-Sha512 $zip $sums
Assert-Sha512 $tpz $sums

$context = Join-Path ([IO.Path]::GetTempPath()) 'concessionaire-godot-context'
if (Test-Path -LiteralPath $context) {
    Remove-Item -LiteralPath $context -Recurse -Force
}
New-Item -ItemType Directory -Path (Join-Path $context 'templates') -Force | Out-Null
Copy-Item -LiteralPath $sums -Destination $context
Copy-Item -LiteralPath $zip -Destination $context
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($tpz)
try {
    foreach ($file in $TemplateFiles) {
        $entry = $archive.GetEntry($file)
        if ($null -eq $entry) {
            Stop-Run "$TemplatesTpz has no $file."
        }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $context $file), $true)
    }
}
finally {
    $archive.Dispose()
}

# 2. The image.
Write-Host "==> Building the image $Image" -ForegroundColor Cyan
& docker build --build-context "godot=$context" -t $Image (Join-Path $Repo 'tools/linux')
if ($LASTEXITCODE -ne 0) {
    Stop-Run 'docker build failed.'
}
Remove-Item -LiteralPath $context -Recurse -Force

# 3. The source: the committed tree of -Ref, and its commit time for a reproducible archive.
$sha = (& git -C $Repo rev-parse --verify "$Ref^{commit}").Trim()
$epoch = (& git -C $Repo log -1 --format=%ct $sha).Trim()
$sourceTar = Join-Path ([IO.Path]::GetTempPath()) "concessionaire-src-$sha.tar"
& git -C $Repo archive --format=tar -o $sourceTar $sha
if ($LASTEXITCODE -ne 0) {
    Stop-Run "git archive $Ref failed."
}

Write-Host "==> Running $Steps on $sha in the container" -ForegroundColor Cyan
# Clears the work tree but keeps game/.godot (the import cache), then unpacks the source over it.
$inside = @'
set -e
find /work -mindepth 1 -maxdepth 1 ! -name game -exec rm -rf {} +
if [ -d /work/game ]; then find /work/game -mindepth 1 -maxdepth 1 ! -name .godot -exec rm -rf {} +; fi
tar -xf /src.tar -C /work
cd /work
set +e
bash tools/linux/container-run.sh "$VERSION" "$STEPS"
'@
try {
    & docker run --rm --memory $Memory `
        -v concessionaire-linux-work:/work `
        -v concessionaire-linux-nuget:/home/builder/.nuget/packages `
        -v "${sourceTar}:/src.tar:ro" `
        -v "${Out}:/out" `
        -e "SOURCE_DATE_EPOCH=$epoch" -e "VERSION=$Version" -e "STEPS=$Steps" `
        $Image bash -c ($inside -replace "`r", '')
    $code = $LASTEXITCODE
}
finally {
    Remove-Item -LiteralPath $sourceTar -Force -ErrorAction SilentlyContinue
}

Write-Host "Results in $Out (summary.txt, one log per step, the archive and its .sha256)."
exit $code
