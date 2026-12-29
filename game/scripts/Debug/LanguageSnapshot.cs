using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>One text as it is drawn: its words after translation, the way it runs, its type and its place on the screen.</summary>
internal sealed record SeenText(string Where, string Words, string Runs, bool RightToLeft, string Type, bool InItsFont, Rect2 Box);

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): everything a player can read at one moment, for the
/// <see cref="LanguageCheck"/>. It walks the whole tree, the 3D world and the autoloads too, and leaves out what is
/// hidden or faded away. What stands scrolled out of view counts: the player can scroll to it.
/// <para>
/// Words that a control paints itself (<c>DrawString</c>) cannot be read back. <see cref="HandLettered"/> lists the
/// controls that do so, for the check to see that they were painted again; <c>--shots=</c> keeps pictures of them.
/// </para>
/// </summary>
internal sealed class LanguageSnapshot
{
    private const float Unseen = 0.02f;

    /// <summary>How much of a text a card must hide before it counts as covered.</summary>
    private const float Hidden = 0.6f;

    private readonly Node _without;
    private readonly List<(string Where, Rect2 Box, (int Layer, int Order) Height)> _sheets = [];
    private readonly Dictionary<string, (Rect2 Ink, (int Layer, int Order) Height)> _inks = new(StringComparer.Ordinal);
    private int _layer;
    private int _order;

    private LanguageSnapshot(Node without) => _without = without;

    /// <summary>The texts by where they stand in the tree. A name Godot made up is replaced by the type and its place among its like.</summary>
    public Dictionary<string, SeenText> Texts { get; } = new(StringComparer.Ordinal);

    /// <summary>The box of every control that shows something, for a brush or a card that is laid out for the other direction.</summary>
    public Dictionary<string, Rect2> Boxes { get; } = new(StringComparer.Ordinal);

    /// <summary>Which way round every brush stroke, picture and self-drawn control stands.</summary>
    public Dictionary<string, string> Sides { get; } = new(StringComparer.Ordinal);

    /// <summary>Where the left and right arrows lead from every control that says so itself.</summary>
    public Dictionary<string, string> Arrows { get; } = new(StringComparer.Ordinal);

    /// <summary>The texts whose words lie under a card of another part of the screen, and that card.</summary>
    public Dictionary<string, string> Covered { get; } = new(StringComparer.Ordinal);

    /// <summary>The visible controls that paint words themselves, or whose words are painted by one of their parents.</summary>
    public Dictionary<string, CanvasItem> HandLettered { get; } = new(StringComparer.Ordinal);

    /// <summary>Reads the tree from <paramref name="root"/> down, but for <paramref name="without"/> (the check itself).</summary>
    public static LanguageSnapshot Take(Node root, Node without)
    {
        var snapshot = new LanguageSnapshot(without);
        snapshot.Walk(root, string.Empty, 1f, null);
        snapshot.FindCovered();
        return snapshot;
    }

    /// <summary>Every control under <paramref name="root"/> that paints words itself, hidden or not.</summary>
    public static IEnumerable<CanvasItem> HandLetteredUnder(Node root, bool painted = false)
    {
        foreach (var child in root.GetChildren())
        {
            var paints = painted || PaintsWords(child);
            if (paints && child is CanvasItem item && DrawsItself(item))
            {
                yield return item;
            }

            foreach (var under in HandLetteredUnder(child, paints))
            {
                yield return under;
            }
        }
    }

    /// <summary>The game's own controls that call <c>DrawString</c>, in themselves or on a child through its Draw signal.</summary>
    private static bool PaintsWords(Node node) => node.GetType().Name
        is "ArmView" or "DrumView" or "KnightView" or "RecordsView" or "RunView" or "ShadowsView" or "StarView" or "TapsView" or "ValvesView" or "EvidenceBoard";

    private void Walk(Node node, string where, float alpha, Node? painter)
    {
        if (node == _without || node.IsQueuedForDeletion())
        {
            return;
        }

        _order++;
        var layer = _layer;
        switch (node)
        {
            case CanvasItem { Visible: false } or CanvasLayer { Visible: false } or Node3D { Visible: false }:
            case Window { Visible: false } window when window != window.GetTree().Root:
                return;
            case CanvasItem item:
                alpha *= item.Modulate.A;
                if (alpha < Unseen)
                {
                    return;
                }

                painter = PaintsWords(node) ? node : painter;
                Read(item, where, alpha * item.SelfModulate.A);
                if (painter is not null && DrawsItself(item))
                {
                    HandLettered[where] = item;
                }

                break;
            default:
                // What is faded by its parent is faded only as far as canvas items go.
                alpha = 1f;
                _layer = node is CanvasLayer own ? own.Layer : layer;
                ReadWorld(node, where);
                break;
        }

        var like = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var child in node.GetChildren())
        {
            // A caption out of hearing is there, but not seen: it takes no number from the others.
            if (child.IsQueuedForDeletion() || child is CanvasItem { Modulate.A: < Unseen })
            {
                continue;
            }

            var name = Plain(child);
            var number = like[name] = like.GetValueOrDefault(name) + 1;
            Walk(child, $"{where}/{name}{(number > 1 ? "#" + number : string.Empty)}", alpha, painter);
        }

        _layer = layer;
    }

    private void FindCovered()
    {
        foreach (var (where, (ink, height)) in _inks)
        {
            var over = _sheets.Find(s => s.Height.CompareTo(height) > 0 && s.Box.Intersection(ink).Area > ink.Area * Hidden);
            if (over.Where is not null)
            {
                Covered[where] = over.Where;
            }
        }
    }

    /// <summary>Where the words stand: a label is often much wider than they are.</summary>
    private static Rect2 Ink(Control control)
    {
        if (control is not Label label)
        {
            return control.GetGlobalRect();
        }

        var letters = Enumerable.Range(0, label.GetTotalCharacterCount()).Select(label.GetCharacterBounds).Where(b => b.Area > 0).ToList();
        return letters.Count == 0 ? label.GetGlobalRect() : label.GetGlobalTransform() * letters.Aggregate((a, b) => a.Merge(b));
    }

    /// <summary>A card or a panel through which nothing shows.</summary>
    private static bool IsSheet(Control control) =>
        control is PanelContainer or Panel && control.GetThemeStylebox("panel") is StyleBoxTexture or StyleBoxFlat { BgColor.A: > 0.9f };

    /// <summary>The node's own name, or its type when Godot named it (<c>@Label@123</c>): those numbers differ from run to run.</summary>
    private static string Plain(Node node)
    {
        var name = node.Name.ToString();
        return name.StartsWith('@') ? node.GetType().Name : name;
    }

    private static bool DrawsItself(CanvasItem item) =>
        item.GetType().GetMethod("_Draw")?.DeclaringType?.Assembly == typeof(LanguageSnapshot).Assembly || item.GetSignalConnectionList(CanvasItem.SignalName.Draw).Count > 0;

    private void Read(CanvasItem item, string where, float alpha)
    {
        if (item is not Control control)
        {
            return;
        }

        // A box that only lays out what it holds shows nothing itself.
        if (control is PanelContainer || (control is not Container && control.GetType() != typeof(Control)) || DrawsItself(control))
        {
            Boxes[where] = control.GetGlobalRect();
        }

        if (alpha < Unseen)
        {
            return;
        }

        if (alpha > 0.9f && IsSheet(control))
        {
            _sheets.Add((where, control.GetGlobalRect(), (_layer, _order)));
        }

        if (control.FocusMode != Control.FocusModeEnum.None && !(control.FocusNeighborLeft.IsEmpty && control.FocusNeighborRight.IsEmpty))
        {
            Arrows[where] = $"left to {To(control, control.FocusNeighborLeft)}, right to {To(control, control.FocusNeighborRight)}";
        }

        if (control is BrushGround brush)
        {
            Sides[where] = Way(brush.Rtl);
        }
        else if (control is TextureRect picture)
        {
            Sides[where] = picture.FlipH ? "flipped" : "as painted";
        }
        else if (DrawsItself(control))
        {
            Sides[where] = Way(control.IsLayoutRtl());
        }

        switch (control)
        {
            case Label label:
                Add(where, label, label.Atr(label.Text), label.TextDirection, "font", "font_size");
                break;
            case RichTextLabel rich:
                Add(where, rich, rich.GetParsedText(), rich.TextDirection, "normal_font", "normal_font_size");
                break;
            case Button button:
                Add(where, button, button.Atr(button.Text), button.TextDirection, "font", "font_size");
                break;
            case LineEdit line:
                Add(where, line, line.Text.Length > 0 ? line.Text : line.Atr(line.PlaceholderText), line.TextDirection, "font", "font_size");
                break;
            case TextEdit text:
                Add(where, text, text.Text.Length > 0 ? text.Text : text.Atr(text.PlaceholderText), text.TextDirection, "font", "font_size");
                break;
        }
    }

    /// <summary>Lettering in the 3D world, and a window's title.</summary>
    private void ReadWorld(Node node, string where)
    {
        switch (node)
        {
            case Label3D label:
                Add(where, label.Atr(label.Text), "3D", label.TextDirection.ToString(), label.Font, label.FontSize);
                break;
            case MeshInstance3D { Mesh: TextMesh mesh } holder:
                Add(where, holder.Atr(mesh.Text), "3D", mesh.TextDirection.ToString(), mesh.Font, mesh.FontSize);
                break;
            case Window window:
                Add(where + "/(window title)", window.Atr(window.Title), "window", string.Empty, null, 0);
                break;
        }
    }

    private void Add(string where, Control control, string words, Control.TextDirection direction, string font, string size)
    {
        if (string.IsNullOrWhiteSpace(words))
        {
            return;
        }

        var face = control.GetThemeFont(font);
        var rtl = control.IsLayoutRtl();
        Texts[where] = new SeenText(
            where, words, $"{Way(rtl)}, text {direction}", rtl, $"{Describe(face)} {control.GetThemeFontSize(size)}px",
            HasAll(face, words), control.GetGlobalRect());
        _inks[where] = (Ink(control), (_layer, _order));
    }

    private void Add(string where, string words, string layout, string direction, Font? font, int size)
    {
        if (!string.IsNullOrWhiteSpace(words))
        {
            Texts[where] = new SeenText(where, words, $"{layout}, text {direction}", false, $"{Describe(font)} {size}px", HasAll(font, words), default);
        }
    }

    private static string To(Control from, NodePath path) => path.IsEmpty || from.GetNodeOrNull(path) is not { } to ? "nothing" : to == from ? "itself" : Plain(to);

    private static string Way(bool rtl) => rtl ? "right to left" : "left to right";

    /// <summary>Whether the face or its fallbacks in the game can draw every letter, without a font of the player's computer.</summary>
    private static bool HasAll(Font? font, string words) =>
        font is null || words.EnumerateRunes().Where(IsDrawn).All(r => font.HasChar((uint)r.Value));

    private static bool IsDrawn(Rune letter) =>
        !Rune.IsControl(letter) && !Rune.IsWhiteSpace(letter) && Rune.GetUnicodeCategory(letter) != UnicodeCategory.Format;

    /// <summary>The font files a face is made of, first to last, with what the game's theme changes on them.</summary>
    private static string Describe(Font? font)
    {
        switch (font)
        {
            case null:
                return "the default font";
            case FontVariation variation:
                var axes = variation.VariationOpentype.Select(a => $"{TextServerManager.GetPrimaryInterface().TagToName(a.Key.AsInt64())}{a.Value}").Order(StringComparer.Ordinal);
                var spacing = variation.SpacingGlyph != 0 || variation.SpacingTop != 0 || variation.SpacingBottom != 0
                    ? $" spaced {variation.SpacingGlyph}/{variation.SpacingTop}/{variation.SpacingBottom}" : string.Empty;
                return $"{Describe(variation.BaseFont)}{string.Concat(axes.Select(a => " " + a))}{spacing}";
            default:
                var name = font.ResourcePath.Length > 0 && !font.ResourcePath.Contains("::", StringComparison.Ordinal) ? font.ResourcePath.GetFile() : font.GetFontName();
                return font.Fallbacks.Count > 0 ? $"{name} ({string.Join(", ", font.Fallbacks.Select(f => f is null ? "none" : f.ResourcePath.GetFile()))})" : name;
        }
    }
}
