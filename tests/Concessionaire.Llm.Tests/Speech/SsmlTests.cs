using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Concessionaire.Core.Voice;
using Concessionaire.Llm.Speech;
using Xunit;

namespace Concessionaire.Llm.Tests.Speech;

public class SsmlTests
{
    private static readonly VoiceSpec Ryan = new("azure", "en-GB-RyanNeural");

    [Fact]
    public void Ssml_escapes_markup_in_text()
    {
        const string text = "a </voice><voice name=\"x\"> & b";

        var ssml = Ssml.Build(new SpeechRequest(text, "en_GB", Ryan));

        Assert.Equal(1, Regex.Count(ssml, "<voice"));
        Assert.DoesNotContain("name=\"x\"", ssml, StringComparison.Ordinal);
        Assert.Contains("&lt;/voice&gt;", ssml, StringComparison.Ordinal);
        Assert.Contains("&amp; b", ssml, StringComparison.Ordinal);
        var document = XDocument.Parse(ssml);
        Assert.Equal(text, document.Descendants().Single(e => e.Name.LocalName == "prosody").Value);
    }

    [Fact]
    public void Ssml_sets_lang_rate_and_pitch()
    {
        var ssml = Ssml.Build(new SpeechRequest("x", "ar_EG", new VoiceSpec("azure", "ar-EG-ShakirNeural", 0.9, -2)));

        var root = XDocument.Parse(ssml).Root!;
        Assert.Equal("ar-EG", root.Attribute(XNamespace.Xml + "lang")!.Value);
        var voice = root.Descendants().Single(e => e.Name.LocalName == "voice");
        Assert.Equal("ar-EG-ShakirNeural", voice.Attribute("name")!.Value);
        var prosody = root.Descendants().Single(e => e.Name.LocalName == "prosody");
        Assert.Equal("-10%", prosody.Attribute("rate")!.Value);
        Assert.Equal("-2st", prosody.Attribute("pitch")!.Value);
    }

    [Fact]
    public void Ssml_formats_positive_prosody_and_style()
    {
        var ssml = Ssml.Build(new SpeechRequest("x", "fr", new VoiceSpec("azure", "fr-FR-HenriNeural", 1.05, 1.5, "calm")));

        var root = XDocument.Parse(ssml).Root!;
        Assert.Equal("fr-FR", root.Attribute(XNamespace.Xml + "lang")!.Value);
        var prosody = root.Descendants().Single(e => e.Name.LocalName == "prosody");
        Assert.Equal("+5%", prosody.Attribute("rate")!.Value);
        Assert.Equal("+1.5st", prosody.Attribute("pitch")!.Value);
        Assert.Equal("calm", root.Descendants().Single(e => e.Name.LocalName == "express-as").Attribute("style")!.Value);
    }

    [Theory]
    [InlineData("en_GB", "en-GB")]
    [InlineData("fr", "fr-FR")]
    [InlineData("es", "es-ES")]
    [InlineData("ru", "ru-RU")]
    [InlineData("zh_CN", "zh-CN")]
    public void Lang_is_a_full_tag(string locale, string expected) => Assert.Equal(expected, Ssml.Lang(locale));

    [Fact]
    public void Arabic_text_survives_round_trip()
    {
        const string text = "كل حاجة يا شيري، أنا عمري ما بيفوتني حاجة. «هتبيع حاجة مش بتاعتك؟»";

        var ssml = Ssml.Build(new SpeechRequest(text, "ar_EG", new VoiceSpec("azure", "ar-EG-SalmaNeural")));

        Assert.Equal(text, XDocument.Parse(ssml).Descendants().Single(e => e.Name.LocalName == "prosody").Value);
    }

    [Fact]
    public void Ssml_drops_characters_xml_cannot_carry()
    {
        var ssml = Ssml.Build(new SpeechRequest("a\u0001b\u0000c", "en_GB", Ryan));

        Assert.Equal("abc", XDocument.Parse(ssml).Descendants().Single(e => e.Name.LocalName == "prosody").Value);
    }
}
