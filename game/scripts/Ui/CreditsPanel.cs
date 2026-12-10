using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Typefaces and third-party assets with their licences.</summary>
public partial class CreditsPanel : MenuPanel
{
    private Button _back = null!;

    public override void _Ready()
    {
        base._Ready();
        Name = "CreditsPanel";
        AddHeader("ui.credits.title");
        Body.AddThemeConstantOverride("separation", 2);

        Section("ui.credits.typefaces");
        Entry("Cormorant SC · Cormorant Garamond", "© 2015 The Cormorant Project Authors", "ui.credits.licence_ofl");
        Entry("Amiri", "© 2010–2022 The Amiri Project Authors", "ui.credits.licence_ofl");

        Section("ui.credits.textures");
        Entry("ui.credits.polyhaven", "old_wooden_floor_02 · dark_wood · decrepit_wallpaper · polyhaven.com", "ui.credits.licence_cc0");
        Entry("ui.credits.original", null, null);

        Section("ui.credits.engine");
        Entry("Godot Engine", "© 2014–present Godot Engine contributors · godotengine.org/license", "ui.credits.licence_mit");

        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12) });
        var buttons = new HBoxContainer();
        Body.AddChild(buttons);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _back = AddPanelButton(buttons, "ui.common.back", RequestClose);
    }

    public override void FocusFirst() => _back.GrabFocus();

    private void Section(string key)
    {
        Body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        Body.AddChild(new Label { Text = key, ThemeTypeVariation = "SectionLabel" });
    }

    private void Entry(string title, string? detail, string? licenceKey)
    {
        var entry = new VBoxContainer();
        entry.AddThemeConstantOverride("separation", -4);
        Body.AddChild(entry);
        var heading = new Label
        {
            Text = title,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(740, 0),
        };
        heading.AddThemeFontSizeOverride("font_size", 28);
        entry.AddChild(heading);
        if (detail is not null || licenceKey is not null)
        {
            var line = new HFlowContainer();
            line.AddThemeConstantOverride("h_separation", 14);
            line.AddThemeConstantOverride("v_separation", -6);
            if (detail is not null)
            {
                line.AddChild(Small(detail, translate: false));
            }

            if (licenceKey is not null)
            {
                line.AddChild(Small(licenceKey, translate: true, gold: true));
            }

            entry.AddChild(line);
        }
    }

    private static Label Small(string text, bool translate, bool gold = false)
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = "HintLabel",
            AutoTranslateMode = translate ? AutoTranslateModeEnum.Always : AutoTranslateModeEnum.Disabled,
        };
        label.AddThemeFontSizeOverride("font_size", 23);
        if (gold)
        {
            label.AddThemeColorOverride("font_color", new Color(UiPalette.Gold, 0.95f));
        }

        return label;
    }
}
