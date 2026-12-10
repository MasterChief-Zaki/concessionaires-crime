namespace Concessionaire.Core.Localization;

/// <summary>A shipped language.</summary>
/// <param name="Code">Godot / POSIX locale code, e.g. <c>ar_EG</c>.</param>
/// <param name="Endonym">The language's name in itself, shown in the language picker.</param>
/// <param name="IsRightToLeft">Whether UI layout mirrors for this language.</param>
public sealed record Locale(string Code, string Endonym, bool IsRightToLeft);
