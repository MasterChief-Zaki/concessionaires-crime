# Steps shared by the packaged builds. Dot-sourced by build-linux.ps1. Works in Windows PowerShell 5.1 and
# PowerShell 7, so build-windows.ps1 can move onto it later; it still carries its own copies of these steps
# for now; the Windows and Linux release scripts keep their platform-specific export steps.

# Find-KeyLeak: refuses any OpenRouter key marker in the packed files or the build.
. (Join-Path $PSScriptRoot 'KeyGuard.ps1')

$GodotVersion = '4.7.2.stable.mono'
$TemplateUrl = 'https://github.com/godotengine/godot/releases/tag/4.7.2-stable'
$Forbidden = @('llm.json', 'speech.json', '*.key', '.env', '*.local.json', '*secret*', 'openrouter_key.bin')
$LlmTemplates = @('llm.example.json', 'llm.openrouter.example.json', 'llm.openrouter-free.example.json')
$TextExtensions = @('.json', '.cs', '.cfg', '.csv', '.tscn', '.tres', '.gd', '.md', '.txt', '.import')
$HowToPlayLink = 'For installation, see [setup.md](setup.md).'
$HowToPlayLocal = 'For installation and connecting a model, see README.txt in this folder.'

function Stop-Build([string]$Reason) {
    Write-Host "BUILD FAILED: $Reason" -ForegroundColor Red
    exit 1
}

function Write-Step([string]$Text) {
    Write-Host "==> $Text" -ForegroundColor Cyan
}

function Invoke-Checked([string]$What, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) {
        Stop-Build "$What failed (exit $LASTEXITCODE)."
    }
}

# Files that must never ship: model or speech settings, keys, and any .bin under a user folder.
function Find-Forbidden([string]$Root, [string[]]$SkipDirectories = @()) {
    Get-ChildItem -LiteralPath $Root -Recurse -Force -File -ErrorAction SilentlyContinue |
        Where-Object {
            $name = $_.Name
            $path = $_.FullName
            (($Forbidden | Where-Object { $name -like $_ }) -or ($name -like '*.bin' -and $path -match '[\\/]user[\\/]')) -and
            -not ($SkipDirectories | Where-Object { $path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) })
        }
}

# Fails the build if $Root holds a forbidden file or an OpenRouter key marker. $Where names it in the message.
function Assert-NoSecrets([string]$Root, [string]$Where, [string[]]$Extensions = @(), [string[]]$SkipDirectories = @()) {
    $leaked = @(Find-Forbidden $Root $SkipDirectories)
    if ($leaked.Count -gt 0) {
        Stop-Build "Settings or keys found in ${Where}: $($leaked.FullName -join ', ')."
    }

    $leaked = @(Find-KeyLeak $Root $Extensions $SkipDirectories)
    if ($leaked.Count -gt 0) {
        Stop-Build "An OpenRouter key (sk-or-v1-) is in ${Where}: $($leaked.FullName -join ', ')."
    }
}

# The gate: format, build and test, as in CI.
function Invoke-Gate([switch]$Skip) {
    if ($Skip) {
        Write-Step 'Skipping the format, build and test gate'
        return
    }

    Write-Step 'Gate: format, build, test'
    Invoke-Checked 'dotnet format' { dotnet format Concessionaire.sln --verify-no-changes }
    Invoke-Checked 'dotnet build' { dotnet build Concessionaire.sln --nologo -v q }
    Invoke-Checked 'dotnet test' { dotnet test Concessionaire.sln --nologo -v q }
}

# The release version must match application/product_version in the presets (the Windows preset carries it).
function Assert-Version([string]$GameDir, [string]$Version) {
    $preset = Get-Content -LiteralPath (Join-Path $GameDir 'export_presets.cfg') -Raw
    if ($preset -notmatch 'application/product_version="([^"]*)"') {
        Stop-Build 'game/export_presets.cfg has no application/product_version.'
    }
    if ($Matches[1] -ne $Version) {
        Stop-Build "Version $Version does not match application/product_version $($Matches[1]) in game/export_presets.cfg."
    }
}

# Copies the files every package carries beside the game: the llm templates, LICENSE, CREDITS.md,
# README.txt (from $Readme) and HOW-TO-PLAY.md (docs/how-to-play.md, pointed at README.txt, screenshots dropped).
function Copy-PlayerFiles([string]$Repo, [string]$OutDir, [string]$Readme) {
    foreach ($llmFile in $LlmTemplates) {
        Copy-Item -LiteralPath (Join-Path $Repo (Join-Path 'src/Concessionaire.Llm' $llmFile)) -Destination $OutDir
    }
    Copy-Item -LiteralPath (Join-Path $Repo 'LICENSE') -Destination $OutDir
    Copy-Item -LiteralPath (Join-Path $Repo 'game/art/ASSET_CREDITS.md') -Destination (Join-Path $OutDir 'CREDITS.md')
    Copy-Item -LiteralPath $Readme -Destination (Join-Path $OutDir 'README.txt')

    # The repository guide links to docs/setup.md, which is not shipped: point it at README.txt instead.
    $howToPlay = [IO.File]::ReadAllText((Join-Path $Repo 'docs/how-to-play.md'), [Text.Encoding]::UTF8)
    if (-not $howToPlay.Contains($HowToPlayLink)) {
        Stop-Build "docs/how-to-play.md no longer contains '$HowToPlayLink'; update `$HowToPlayLink in BuildCommon.ps1."
    }
    $howToPlay = $howToPlay.Replace($HowToPlayLink, $HowToPlayLocal)
    # The screenshots in docs/media are not shipped either: drop the lines that show them.
    $howToPlay = [regex]::Replace($howToPlay, '(?m)(?:^[ \t]*\r?\n)?^[ \t]*(?:!\[[^\]]*\]\(media/[^)]+\)[ \t]*)+\r?\n', '')
    $howToPlay = [regex]::Replace($howToPlay, '!\[[^\]]*\]\(media/[^)]+\)', '')
    # Keep captions for gameplay clips, but make them plain text because the media files are not shipped.
    $howToPlay = [regex]::Replace($howToPlay, '\[([^\]]+)\]\(media/[^)]+\.mp4\)', '$1')
    if ($howToPlay -match '\]\((?!https?://|#)[^)]+\)') {
        Stop-Build "HOW-TO-PLAY.md would ship a relative link that is not in the package: $($Matches[0])."
    }
    [IO.File]::WriteAllText((Join-Path $OutDir 'HOW-TO-PLAY.md'), $howToPlay, (New-Object Text.UTF8Encoding $false))
}

# Fails unless $Dir holds exactly $Expected (names at its top level).
function Assert-ExactFiles([string]$Dir, [string[]]$Expected) {
    $actual = @(Get-ChildItem -LiteralPath $Dir -Force | ForEach-Object { $_.Name })
    $extra = @($actual | Where-Object { $Expected -notcontains $_ })
    $missing = @($Expected | Where-Object { $actual -notcontains $_ })
    if ($extra.Count -gt 0 -or $missing.Count -gt 0) {
        Stop-Build "$Dir does not hold the expected files. Unexpected: [$($extra -join ', ')]. Missing: [$($missing -join ', ')]."
    }
}

# A lowercase SHA-256 line in sha256sum format: "<hash>  <name>" and a line feed.
function Get-Sha256Line([string]$Path, [string]$Name) {
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $Name`n"
}
