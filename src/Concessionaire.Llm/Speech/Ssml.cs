using System;
using System.Globalization;
using System.Text;
using System.Xml;
using Concessionaire.Core.Voice;

namespace Concessionaire.Llm.Speech;

/// <summary>Builds Azure SSML for one line. Text (which may come from a model) is always escaped, never markup.</summary>
public static class Ssml
{
    public static string Build(SpeechRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var voice = request.Voice;
        var inner = new StringBuilder();
        inner.Append("<prosody rate=\"").Append(Rate(voice.Rate)).Append("\" pitch=\"").Append(Pitch(voice.PitchSemitones)).Append("\">")
            .Append(Escape(request.Text))
            .Append("</prosody>");
        if (!string.IsNullOrWhiteSpace(voice.Style))
        {
            inner.Insert(0, "<mstts:express-as style=\"" + Escape(voice.Style) + "\">").Append("</mstts:express-as>");
        }

        return "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xmlns:mstts=\"https://www.w3.org/2001/mstts\" xml:lang=\""
            + Escape(Lang(request.Locale)) + "\"><voice name=\"" + Escape(voice.VoiceName) + "\">" + inner + "</voice></speak>";
    }

    /// <summary>The BCP 47 tag for a game locale: en_GB to en-GB, ar_EG to ar-EG, fr to fr-FR, es to es-ES.</summary>
    public static string Lang(string locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        return locale switch
        {
            "fr" => "fr-FR",
            "es" => "es-ES",
            "ru" => "ru-RU",
            "zh" => "zh-CN",
            "en" => "en-GB",
            "ar" => "ar-EG",
            _ => locale.Replace('_', '-'),
        };
    }

    private static string Rate(double rate)
    {
        var percent = (int)Math.Round((rate - 1.0) * 100, MidpointRounding.AwayFromZero);
        return (percent >= 0 ? "+" : string.Empty) + percent.ToString(CultureInfo.InvariantCulture) + "%";
    }

    private static string Pitch(double semitones) =>
        (semitones >= 0 ? "+" : string.Empty) + semitones.ToString("0.##", CultureInfo.InvariantCulture) + "st";

    /// <summary>Escapes XML markup and drops characters XML 1.0 cannot carry.</summary>
    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(c).Append(text[++i]);
                continue;
            }

            if (!XmlConvert.IsXmlChar(c))
            {
                continue;
            }

            builder.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&apos;",
                _ => c.ToString(),
            });
        }

        return builder.ToString();
    }
}
