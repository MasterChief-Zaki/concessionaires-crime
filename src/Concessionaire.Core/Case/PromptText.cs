namespace Concessionaire.Core.Case;

/// <summary>Prepares data for a prompt tag.</summary>
internal static class PromptText
{
    /// <summary>
    /// Trims the text and swaps <c>&lt;</c> and <c>&gt;</c> for the full-width look-alikes U+FF1C and U+FF1E, so data can't
    /// open or close a tag but comparisons such as "a &lt; b" still read the same.
    /// </summary>
    public static string Quote(string? text) =>
        (text ?? string.Empty).Replace('<', '\uFF1C').Replace('>', '\uFF1E').Trim();
}
