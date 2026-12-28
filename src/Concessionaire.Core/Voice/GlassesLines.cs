using System.Collections.Generic;

namespace Concessionaire.Core.Voice;

/// <summary>
/// The lines of the voice with no speaker, as text keys. Their Arabic text is what the recording says, letter for letter:
/// one that is corrected falls silent until its hash in the voice manifest is renewed.
/// </summary>
public static class GlassesLines
{
    public const string Hello = "glasses.hello";
    public const string Look = "glasses.look";
    public const string Remember = "glasses.remember";
    public const string Time = "glasses.time";
    public const string Proof = "glasses.proof";
    public const string Curious = "glasses.curious";
    public const string Win = "glasses.win";
    public const string Focus = "glasses.focus";
    public const string Lost = "glasses.lost";
    public const string Wait = "glasses.wait";

    public static IReadOnlyList<string> All { get; } = [Hello, Look, Remember, Time, Proof, Curious, Win, Focus, Lost, Wait];
}
