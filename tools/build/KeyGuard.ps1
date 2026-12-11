# Helpers that stop the build from shipping an OpenRouter key. Dot-sourced by build-windows.ps1.

$KeyMarker = 'sk-or-v1-'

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
            $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($_.FullName))
            $text.IndexOf($ascii, [StringComparison]::Ordinal) -ge 0 -or $text.IndexOf($utf16, [StringComparison]::Ordinal) -ge 0
        }
}
