# Helpers that stop the build from shipping an OpenRouter key. Dot-sourced by build-windows.ps1.

# This guard is best effort. It reads the bytes of each file, so it relies on the export being unencrypted
# (encrypt_pck=false); turning pck encryption on needs a rethink. Source code that needs the marker literal
# must build it from two pieces, or the exe scan will fail the build.
$KeyMarker = 'sk-or-v1-'

# True if the file holds one of the markers. Reads it in pieces that overlap by a marker's length, because the
# game's exe is too large for one string.
function Test-FileHolds([string]$Path, [string[]]$Markers) {
    $latin = [Text.Encoding]::GetEncoding(28591)
    $overlap = ($Markers | Measure-Object -Property Length -Maximum).Maximum - 1
    $buffer = New-Object byte[] (64MB)
    $stream = [IO.File]::OpenRead($Path)
    try {
        $kept = 0
        while (($read = $stream.Read($buffer, $kept, $buffer.Length - $kept)) -gt 0) {
            $held = $kept + $read
            $text = $latin.GetString($buffer, 0, $held)
            foreach ($marker in $Markers) {
                if ($text.IndexOf($marker, [StringComparison]::Ordinal) -ge 0) {
                    return $true
                }
            }
            $kept = [Math]::Min($overlap, $held)
            [Array]::Copy($buffer, $held - $kept, $buffer, 0, $kept)
        }
    }
    finally {
        $stream.Dispose()
    }
    $false
}

# Finds files that hold an OpenRouter key marker, as UTF-8/ASCII text or as UTF-16 (how .NET stores string
# literals inside an assembly). Scans every file under $Root, or only $Extensions when given. A key marker
# is never legitimate in a build: the game stores no key, and a player's key lives outside the game folder.
function Find-KeyLeak([string]$Root, [string[]]$Extensions = @(), [string[]]$SkipDirectories = @()) {
    $ascii = [Text.Encoding]::ASCII.GetString([Text.Encoding]::ASCII.GetBytes($KeyMarker))
    $utf16 = [Text.Encoding]::GetEncoding(28591).GetString([Text.Encoding]::Unicode.GetBytes($KeyMarker))
    Get-ChildItem -LiteralPath $Root -Recurse -Force -File -ErrorAction SilentlyContinue |
        Where-Object {
            $file = $_
            ($Extensions.Count -eq 0 -or $Extensions -contains $file.Extension.ToLowerInvariant()) -and
            -not ($SkipDirectories | Where-Object { $file.FullName.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) })
        } |
        Where-Object {
            Test-FileHolds $_.FullName @($ascii, $utf16)
        }
}
