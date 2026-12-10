namespace Concessionaire.Game.Ui;

/// <summary>
/// How far the house has decayed; the UI follows it. Act I is painted, Act II is soot over
/// paint, Act III drops the painted faces for flat fluorescent fills. Documents and the
/// codex never decay.
/// </summary>
public enum UiStage
{
    /// <summary>The mansion: cream and crimson sign paint, card stock.</summary>
    Act1 = 1,

    /// <summary>The burned foyer: a dry soot brush, ash and scorched crimson.</summary>
    Act2 = 2,

    /// <summary>The fluorescent maze: Archivo and Noto Naskh only, flat fills, flicker.</summary>
    Act3 = 3,
}

/// <summary>Which brush ground to lay.</summary>
public enum BrushRole
{
    /// <summary>Behind letters on the dark scene (cream brush, lamp-black letters).</summary>
    OnDark,

    /// <summary>Behind letters on card stock (crimson brush, cream letters).</summary>
    OnCard,

    /// <summary>A tag, toast or panel title band (crimson).</summary>
    Tag,
}
