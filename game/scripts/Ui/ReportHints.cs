using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The keys of the report, at the foot of the sheet: choose, the other page and open, or, over an opened page, read on, the
/// other page and back. A pad's own signs stand in their place when a pad was used last.
/// </summary>
public partial class ReportHints : HBoxContainer
{
    private readonly bool _onPaper;
    private Label _updownVerb = null!;
    private Control _updown = null!;
    private Control _across = null!;
    private Control _open = null!;
    private Control _back = null!;
    private bool _pad;

    /// <param name="onPaper">Printed in ink on the page, rather than in cream on the dark.</param>
    public ReportHints(bool onPaper) => _onPaper = onPaper;

    public ReportHints()
    {
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 30);
        (_updown, _updownVerb) = Pair(new Cap(_onPaper, vertical: true), "ui.report.hint.choose");
        (_across, _) = Pair(new Cap(_onPaper, vertical: false), "ui.report.hint.page");
        (_open, _) = Pair(new Cap(_onPaper, "ui.key.enter", "A"), "ui.report.hint.open");
        (_back, _) = Pair(new Cap(_onPaper, "ui.key.esc", "B"), "ui.hint.back");
        Show(opened: false, scrolls: false, opens: false);
    }

    /// <summary>Follows what the keys do now.</summary>
    /// <param name="opened">A page is open.</param>
    /// <param name="scrolls">Up and down read on in it.</param>
    /// <param name="opens">Something that opens is in focus. When not, the sign keeps its room so the others stay put.</param>
    /// <param name="alone">There is nothing to choose, only something to read.</param>
    public void Show(bool opened, bool scrolls, bool opens, bool alone = false)
    {
        var reads = opened || alone;
        _updownVerb.Text = Tr(reads && scrolls ? "ui.report.hint.read" : "ui.report.hint.choose");
        _updown.Visible = !reads || scrolls;
        _across.Visible = !alone;
        _open.Visible = !reads;
        _open.Modulate = Colors.White with { A = opens ? 1f : 0f };
        _back.Visible = opened;
    }

    public override void _Input(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _pad);
        if (pad != _pad)
        {
            _pad = pad;
            foreach (var pair in GetChildren())
            {
                pair.GetChild<Cap>(0).SetPad(pad);
            }
        }
    }

    private (Control Pair, Label Verb) Pair(Cap cap, string verb)
    {
        var pair = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        pair.AddThemeConstantOverride("separation", 10);
        AddChild(pair);
        pair.AddChild(cap);
        var words = new Label
        {
            Text = Tr(verb),
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        if (_onPaper)
        {
            words.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        }

        pair.AddChild(words);
        return (pair, words);
    }

    /// <summary>A key: its name, or two arrows. On a pad a letter, or the cross with the arms that count in full ink.</summary>
    private sealed partial class Cap : Label
    {
        private readonly bool _onPaper;
        private readonly string _key = string.Empty;
        private readonly string _button = string.Empty;
        private readonly bool? _vertical;
        private bool _pad;

        public Cap(bool onPaper, string key, string button)
        {
            _onPaper = onPaper;
            _key = key;
            _button = button;
        }

        public Cap(bool onPaper, bool vertical)
        {
            _onPaper = onPaper;
            _vertical = vertical;
        }

        public Cap()
        {
        }

        public override void _Ready()
        {
            ThemeTypeVariation = "HintKey";
            AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            VerticalAlignment = VerticalAlignment.Center;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
            TextDirection = TextDirection.Ltr;
            if (_onPaper)
            {
                var cap = (StyleBox)GetThemeStylebox("normal").Duplicate();
                if (cap is StyleBoxFlat flat)
                {
                    flat.BgColor = UiTheme.Palette("ink");
                }

                AddThemeStyleboxOverride("normal", cap);
                AddThemeColorOverride("font_color", UiTheme.Palette("text"));
            }

            SetPad(false);
        }

        public void SetPad(bool pad)
        {
            _pad = pad;
            if (_vertical is null)
            {
                Text = pad ? _button : Tr(_key).ToUpperInvariant();
                return;
            }

            // The height of a named key, and room for the arrows.
            Text = " ";
            CustomMinimumSize = new Vector2(pad ? 40 : 52, 0);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_vertical is not { } vertical)
            {
                return;
            }

            var ink = GetThemeColor("font_color");
            var centre = Size / 2;
            if (_pad)
            {
                const float arm = 10f;
                const float half = 3.5f;
                var faint = ink with { A = 0.35f };
                DrawRect(new Rect2(centre - new Vector2(half, arm), new Vector2(half * 2, arm * 2)), vertical ? ink : faint);
                DrawRect(new Rect2(centre - new Vector2(arm, half), new Vector2(arm * 2, half * 2)), vertical ? faint : ink);
                return;
            }

            foreach (var side in new[] { -1, 1 })
            {
                var at = centre + new Vector2(side * 11, 0);
                var way = vertical ? new Vector2(0, side) : new Vector2(side, 0);
                var across = new Vector2(way.Y, way.X);
                DrawLine(at - (way * 7), at + (way * 3), ink, 2.4f, antialiased: true);
                DrawColoredPolygon([at + (way * 8), at + (across * 5), at - (across * 5)], ink);
            }
        }
    }
}
