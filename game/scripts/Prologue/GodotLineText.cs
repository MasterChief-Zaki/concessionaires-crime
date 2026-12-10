using Concessionaire.Core.Prologue;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>Resolves line IDs from the game's translation table (<c>content/strings.csv</c>) in a given locale.</summary>
public sealed class GodotLineText : ILineText
{
    public string Resolve(string lineId, string locale)
    {
        foreach (var translation in TranslationServer.FindTranslations(locale, exact: false))
        {
            var text = translation.GetMessage(lineId).ToString();
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }

        return lineId;
    }
}
