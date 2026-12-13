<#
.SYNOPSIS
    Captures the screenshots and the gameplay clip used in README.md and docs/how-to-play.md.

.DESCRIPTION
    Runs the game from source with the debug capture tools (ScreenshotRunner, the prologue and
    investigation test drives, the demo reel driver and Godot's movie writer), then re-encodes the
    results into docs/media/:

      menu-en.jpg          the main menu in English
      menu-ar.jpg          the main menu in Egyptian Arabic (right to left)
      tutorial-picker.jpg  the Tutorial's list of offline cases, over the dimmed menu
      loading-card.jpg     the loading card, held part way with --hold-loading
      prologue-hall.jpg    the prologue hall, Nadia's tray and an overheard line
      villa-room.jpg       a villa room, with the Examine prompt on a clue prop
      examine-closeup.jpg  the Examine close-up of that prop
      puzzle-card.jpg      the puzzle cards over the close-up
      evidence-board.jpg   the evidence board, two puzzles into the Tutorial
      gameplay.mp4         26 s of the Tutorial investigation (H.264, 1280x720)
      gameplay.gif         an 8 s loop from the same take, for the top of the README

    Everything runs offline: the Tutorial only, with no model, no key and no network. The run uses a
    throwaway user folder under build/media-capture/, so no saved key, llm.json, save or setting of
    yours is read or changed. Raw captures stay in build/media-capture/ (ignored by Git).

    The captures are windowed and take over the screen for a few minutes; leave the mouse and keyboard
    alone while it runs. Then look at every image: retake any that is dark, mid-transition or glitched.

    Needs a debug run of the game (the Godot .NET editor binary, as below) and ffmpeg on PATH.

.PARAMETER Godot
    Path to Godot_v4.7.2-stable_mono_win64.exe (or its _console.exe). Defaults to $env:GODOT.

.PARAMETER Only
    Capture only these, as a comma list: menu, picker, loading, prologue, investigation, board, clip. Default: all of them.

.PARAMETER ClipStart
    Seconds into the demo take where the MP4 starts.

.PARAMETER ClipLength
    Length of the MP4 in seconds.

.PARAMETER GifStart
    Seconds into the demo take where the GIF loop starts.

.PARAMETER GifLength
    Length of the GIF loop in seconds.

.PARAMETER SkipImport
    Skip the headless asset import, for a project already imported (for example by a separate headless run).

.PARAMETER ReuseTake
    With clip: re-encode the last demo take in build/media-capture/ instead of recording a new one, to try another
    cut. The defaults cut the walk to the first clue, the Examine close-up, the cards, typing and the first hint
    (MP4), and the walk, close-up and cards (GIF).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/docs/capture-media.ps1 -Godot C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/docs/capture-media.ps1 -Only menu,loading
#>
[CmdletBinding()]
param(
    [string]$Godot = $env:GODOT,
    [string]$Only = 'menu,picker,loading,prologue,investigation,board,clip',
    [double]$ClipStart = 2,
    [double]$ClipLength = 26,
    [double]$GifStart = 4.5,
    [double]$GifLength = 8,
    [switch]$ReuseTake,
    [switch]$SkipImport
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# A comma list, so that it works with -File as well as from a PowerShell prompt.
$Parts = @('menu', 'picker', 'loading', 'prologue', 'investigation', 'board', 'clip')
$Selected = @($Only -split '[,\s]+' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($part in $Selected) {
    if ($Parts -notcontains $part) { Write-Host "CAPTURE FAILED: unknown part '$part' (use $($Parts -join ', '))." -ForegroundColor Red; exit 1 }
}

$Repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Game = Join-Path $Repo 'game'
$Media = Join-Path $Repo 'docs\media'
$Scratch = Join-Path $Repo 'build\media-capture'
$Size = '1920x1080'
$MaxStillBytes = 400KB
$RunTimeoutSeconds = 600

function Stop-Capture([string]$Reason) {
    Write-Host "CAPTURE FAILED: $Reason" -ForegroundColor Red
    exit 1
}

function Write-Step([string]$Text) {
    Write-Host "==> $Text" -ForegroundColor Cyan
}

# Quotes one argument for a Windows command line.
function ConvertTo-Arg([string]$Value) {
    if ($Value -match '[\s"]') { return '"' + ($Value -replace '"', '\"') + '"' }
    return $Value
}

# Runs Godot on the project, killed after $RunTimeoutSeconds. Returns its exit code.
function Invoke-Godot([string[]]$EngineArgs, [string[]]$UserArgs = @(), [string]$Log) {
    $all = @('--path', $Game) + $EngineArgs
    if ($UserArgs.Count -gt 0) { $all += @('--') + $UserArgs }
    $line = ($all | ForEach-Object { ConvertTo-Arg $_ }) -join ' '
    Write-Host "    godot $line" -ForegroundColor DarkGray
    $process = Start-Process -FilePath $Godot -ArgumentList $line -PassThru -NoNewWindow `
        -RedirectStandardOutput $Log -RedirectStandardError "$Log.err"
    $null = $process.Handle # keeps the exit code readable after WaitForExit
    if (-not $process.WaitForExit($RunTimeoutSeconds * 1000)) {
        $process.Kill()
        Stop-Capture "Godot did not finish within $RunTimeoutSeconds s (log: $Log)."
    }

    return $process.ExitCode
}

# Saves one still with ScreenshotRunner (--shot=).
function Save-Still([string]$Name, [string[]]$UserArgs) {
    $png = Join-Path $Scratch "$Name.png"
    Remove-Item -LiteralPath $png -ErrorAction SilentlyContinue
    $code = Invoke-Godot @() (@("--shot=$png", "--size=$Size") + $UserArgs) (Join-Path $Scratch "$Name.log")
    if ($code -ne 0 -or -not (Test-Path -LiteralPath $png)) { Stop-Capture "no capture for $Name (exit $code)." }
    return $png
}

# Runs a test drive, which saves its own numbered captures into a folder.
function Invoke-Drive([string]$Name, [string[]]$UserArgs) {
    $dir = Join-Path $Scratch $Name
    if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
    New-Item -ItemType Directory -Path $dir | Out-Null
    $code = Invoke-Godot @() (@('--test-drive', "--shots=$dir", "--size=$Size") + $UserArgs) (Join-Path $Scratch "$Name.log")
    Write-Host "    $Name drive exit $code (captures are kept either way)" -ForegroundColor DarkGray
    return $dir
}

# The first capture in a drive's folder whose name matches the pattern.
function Find-Shot([string]$Dir, [string]$Pattern) {
    $shot = Get-ChildItem -LiteralPath $Dir -Filter '*.png' | Where-Object { $_.Name -match $Pattern } | Sort-Object Name | Select-Object -First 1
    if ($null -eq $shot) { Stop-Capture "no capture matching '$Pattern' in $Dir." }
    return $shot.FullName
}

# Re-encodes a PNG to docs/media/<Name>.jpg at 1920x1080, about quality 85, under $MaxStillBytes.
function Publish-Still([string]$Png, [string]$Name) {
    $jpg = Join-Path $Media "$Name.jpg"
    # ffmpeg's -q:v runs 2 (best) to 31; 4 is roughly JPEG quality 85.
    foreach ($q in 4..12) {
        & ffmpeg -hide_banner -loglevel error -y -i $Png -vf "scale=1920:1080:flags=lanczos" -q:v $q $jpg
        if ($LASTEXITCODE -ne 0) { Stop-Capture "ffmpeg could not encode $Png." }
        if ((Get-Item -LiteralPath $jpg).Length -le $MaxStillBytes) { break }
    }

    Write-Host ("    {0}.jpg  {1:N0} KB" -f $Name, ((Get-Item -LiteralPath $jpg).Length / 1KB))
}

if (-not $Godot -or -not (Test-Path -LiteralPath $Godot)) { Stop-Capture 'pass -Godot or set $env:GODOT to the Godot 4.7.2 .NET executable.' }
if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { Stop-Capture 'ffmpeg is not on PATH.' }

New-Item -ItemType Directory -Force -Path $Scratch, $Media | Out-Null

# A throwaway user folder: no saved key, llm.json, save or settings, and nothing written to the real one.
$env:APPDATA = Join-Path $Scratch 'appdata'
New-Item -ItemType Directory -Force -Path $env:APPDATA | Out-Null
Remove-Item Env:OPENROUTER_API_KEY -ErrorAction SilentlyContinue
Remove-Item Env:CONCESSIONAIRE_API_KEY -ErrorAction SilentlyContinue

Write-Step 'Building and importing'
& dotnet build (Join-Path $Repo 'Concessionaire.sln') --nologo -v q
if ($LASTEXITCODE -ne 0) { Stop-Capture 'dotnet build failed.' }
if (-not $SkipImport) {
    $code = Invoke-Godot @('--headless', '--import') @() (Join-Path $Scratch 'import.log')
    if ($code -ne 0) { Stop-Capture "the import failed (exit $code)." }
}

if ($Selected -contains 'menu') {
    Write-Step 'Main menu, English and Arabic'
    Publish-Still (Save-Still 'menu-en' @('--locale=en_GB', '--delay=9')) 'menu-en'
    Publish-Still (Save-Still 'menu-ar' @('--locale=ar_EG', '--delay=9')) 'menu-ar'
}

if ($Selected -contains 'picker') {
    Write-Step 'Tutorial picker'
    # Tutorial from the menu opens the list of offline cases.
    Publish-Still (Save-Still 'tutorial-picker' @('--locale=en_GB', '--delay=7', '--keys=down,accept', '--settle=2')) 'tutorial-picker'
}

if ($Selected -contains 'loading') {
    Write-Step 'Loading card'
    # Tutorial from the menu, the first case from the picker, then the card held part way through loading.
    Publish-Still (Save-Still 'loading-card' @('--locale=en_GB', '--delay=7', '--keys=down,accept,accept', '--hold-loading=0.6', '--settle=3')) 'loading-card'
}

if ($Selected -contains 'prologue') {
    Write-Step 'Prologue hall'
    $dir = Invoke-Drive 'prologue' @('--locale=en_GB', '--scene=res://scenes/prologue/prologue.tscn')
    Publish-Still (Find-Shot $dir '_02_overhear_') 'prologue-hall'
}

if ($Selected -contains 'investigation') {
    Write-Step 'Tutorial investigation'
    $dir = Invoke-Drive 'investigation' @('--locale=en_GB', '--scene=res://scenes/investigation/investigation.tscn', '--tutorial')
    Publish-Still (Find-Shot $dir '_prop_prompt\.png$') 'villa-room'
    Publish-Still (Find-Shot $dir '^\d+_(?!prop_prompt).+_prop\.png$') 'examine-closeup'
    Publish-Still (Find-Shot $dir '_open\.png$') 'puzzle-card'
}

if ($Selected -contains 'board') {
    Write-Step 'Evidence board, two puzzles in'
    # The save drive opens the board after two puzzles, which gives away less of the Tutorial than the full board.
    $dir = Invoke-Drive 'board' @('--locale=en_GB', '--scene=res://scenes/investigation/investigation.tscn', '--tutorial', '--save-resume')
    Publish-Still (Find-Shot $dir '_board_pinned\.png$') 'evidence-board'
}

if ($Selected -contains 'clip') {
    Write-Step 'Gameplay clip (demo reel, investigate segment)'
    $avi = Join-Path $Scratch 'investigate.avi'
    if (-not ($ReuseTake -and (Test-Path -LiteralPath $avi))) {
        Remove-Item -LiteralPath $avi -ErrorAction SilentlyContinue
        $code = Invoke-Godot @('--write-movie', $avi, '--fixed-fps', '30') `
            @('--demo=investigate', '--scene=res://scenes/investigation/investigation.tscn', '--tutorial', '--locale=en_GB', "--size=$Size") `
            (Join-Path $Scratch 'clip.log')
        if (-not (Test-Path -LiteralPath $avi)) { Stop-Capture "no movie was written (exit $code)." }
    }

    $mp4 = Join-Path $Media 'gameplay.mp4'
    & ffmpeg -hide_banner -loglevel error -y -ss $ClipStart -t $ClipLength -i $avi `
        -vf 'scale=1280:720:flags=lanczos:out_range=tv,format=yuv420p' -c:v libx264 -preset slow -crf 24 -profile:v high `
        -c:a aac -b:a 96k -movflags +faststart $mp4
    if ($LASTEXITCODE -ne 0) { Stop-Capture 'ffmpeg could not write the MP4.' }

    $gif = Join-Path $Media 'gameplay.gif'
    $palette = Join-Path $Scratch 'palette.png'
    # 480 px at 10 fps with 128 colours keeps an 8 s loop near 3.5 MB.
    $filters = 'fps=10,scale=480:-1:flags=lanczos'
    & ffmpeg -hide_banner -loglevel error -y -ss $GifStart -t $GifLength -i $avi -vf "$filters,palettegen=max_colors=128:stats_mode=diff" $palette
    & ffmpeg -hide_banner -loglevel error -y -ss $GifStart -t $GifLength -i $avi -i $palette `
        -lavfi "$filters [x]; [x][1:v] paletteuse=dither=bayer:bayer_scale=3:diff_mode=rectangle" -loop 0 $gif
    if ($LASTEXITCODE -ne 0) { Stop-Capture 'ffmpeg could not write the GIF.' }
    Write-Host ("    gameplay.mp4  {0:N1} MB" -f ((Get-Item -LiteralPath $mp4).Length / 1MB))
    Write-Host ("    gameplay.gif  {0:N1} MB" -f ((Get-Item -LiteralPath $gif).Length / 1MB))
}

Write-Host "Done. Raw captures and logs are in $Scratch. Check every image in docs/media before committing." -ForegroundColor Green
