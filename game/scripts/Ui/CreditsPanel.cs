using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Typefaces and third-party assets with their licences and sources.</summary>
public partial class CreditsPanel : MenuPanel
{
    private const string Ofl = "ui.credits.licence_ofl";

    private CardButton _back = null!;

    protected override float CardWidth => 900;

    public override void _Ready()
    {
        base._Ready();
        Name = "CreditsPanel";
        AddHeader("ui.credits.title");

        Section("ui.credits.typefaces", first: true);
        Entry("Besley", "© 2022 The Besley Project Authors · github.com/indestructible-type/Besley", Ofl);
        Entry("Archivo", "© 2020 The Archivo Project Authors · github.com/Omnibus-Type/Archivo", Ofl);
        Entry("Rakkas", "© 2016 Zeynep Akay · github.com/zeynepakay/rakkas", Ofl);
        Entry("Aref Ruqaa", "© 2015–2022 The Aref Ruqaa Project Authors · github.com/aliftype/aref-ruqaa", Ofl);
        Entry("Noto Naskh Arabic", "© 2022 The Noto Project Authors · github.com/notofonts/arabic", Ofl);
        Entry("Courier Prime", "© 2015 The Courier Prime Project Authors · github.com/quoteunquoteapps/CourierPrime", Ofl);

        Section("ui.credits.textures");
        Entry("ui.credits.polyhaven", "old_wooden_floor_02 · dark_wood · decrepit_wallpaper · polyhaven.com", "ui.credits.licence_cc0");
        Entry("ui.credits.original", null, null);

        Section("ui.credits.engine");
        Entry("Godot Engine", "© 2014–present Godot Engine contributors · godotengine.org/license", "ui.credits.licence_mit");

        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 16) });
        var buttons = new HBoxContainer();
        Body.AddChild(buttons);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
        buttons.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
    }

    public override void FocusFirst() => _back.GrabFocus();

    private void Section(string key, bool first = false)
    {
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, first ? 0 : 14) });
        var label = new Label { Text = key, ThemeTypeVariation = "SectionLabel" };
        var margin = Indent();
        margin.AddChild(label);
        Body.AddChild(margin);
    }

    private void Entry(string title, string? detail, string? licenceKey)
    {
        var margin = Indent();
        var entry = new VBoxContainer();
        entry.AddThemeConstantOverride("separation", 0);
        margin.AddChild(entry);
        Body.AddChild(margin);

        // Name and licence share the first line; the copyright and source run underneath.
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 16);
        entry.AddChild(head);
        head.AddChild(new Label
        {
            Text = title,
            // A string key is translated; a proper name stays Latin in every locale.
            ThemeTypeVariation = title.StartsWith("ui.", StringComparison.Ordinal) ? "CreditName" : "CreditNameLatin",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Bottom,
        });
        if (licenceKey is not null)
        {
            head.AddChild(new Label
            {
                Text = licenceKey,
                ThemeTypeVariation = "CreditDetail",
                VerticalAlignment = VerticalAlignment.Bottom,
            });
        }

        if (detail is not null)
        {
            entry.AddChild(new Label
            {
                Text = detail,
                ThemeTypeVariation = "CreditSource",
                TextDirection = TextDirection.Ltr,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            });
        }
    }

    private static MarginContainer Indent()
    {
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddThemeConstantOverride("margin_top", 3);
        margin.AddThemeConstantOverride("margin_bottom", 3);
        return margin;
    }
}
