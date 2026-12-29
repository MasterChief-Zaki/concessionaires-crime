using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>What was learnt, as a column on card stock: the topic and each idea with its explanation.</summary>
public static class TopicRecap
{
    /// <summary>Each idea in the order solved, then those left unsolved, marked and faded.</summary>
    public static void Fill(VBoxContainer column, string topicName, DebriefData debrief)
    {
        var ink = UiTheme.Palette("ink");
        if (topicName.Length > 0)
        {
            var topic = PanelKit.Text(topicName);
            topic.Name = "Topic";
            topic.ThemeTypeVariation = "SectionLabel";
            topic.AddThemeFontSizeOverride("font_size", topic.GetThemeFontSize("font_size", "SectionLabel") + 6);
            topic.AddThemeColorOverride("font_color", ink);
            column.AddChild(topic);
            column.AddChild(PanelKit.Spacer(16));
        }

        var ideas = debrief.IdeasInFoundOrder.Select(i => (Idea: i, Solved: true))
            .Concat(debrief.UnsolvedIdeas.Select(i => (Idea: i, Solved: false)));
        foreach (var (idea, solved) in ideas)
        {
            var header = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            header.AddThemeConstantOverride("separation", 14);
            var title = PanelKit.Text(idea.Title);
            title.Name = "Idea_" + idea.Id;
            title.ThemeTypeVariation = "SectionLabel";
            title.AddThemeColorOverride("font_color", solved ? ink : ink with { A = 0.6f });
            header.AddChild(title);
            if (!solved)
            {
                var mark = new Label { Text = "ui.debrief.unsolved", MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                PanelType.Reading(mark, -5);
                mark.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
                header.AddChild(mark);
            }

            column.AddChild(header);
            column.AddChild(PanelKit.Spacer(4));
            var explanation = PanelKit.Text(idea.Explanation);
            PanelType.Reading(explanation, -2);
            explanation.AddThemeColorOverride("font_color", solved ? ink : ink with { A = 0.6f });
            column.AddChild(explanation);
            column.AddChild(PanelKit.Spacer(20));
        }
    }
}
