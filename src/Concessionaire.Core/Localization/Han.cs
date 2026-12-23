namespace Concessionaire.Core.Localization;

/// <summary>Chinese characters, which are written with no spaces between words.</summary>
internal static class Han
{
    /// <summary>Whether <paramref name="c"/> is a Chinese character of the basic plane (〇 included).</summary>
    public static bool Is(char c) => c is (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF') or '\u3007';
}
