namespace Concessionaire.Core.Voice;

/// <summary>Which lines have a recorded voice, and how long each takes to say.</summary>
public interface IVoicedLines
{
    /// <summary>The length of the clip heard for a line in a locale, in seconds, or null if the line has no voice there.</summary>
    double? SecondsFor(string lineId, string locale);
}
