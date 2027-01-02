using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using EasyNdf.App.Text;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The tooltip of a line for what WARNO gives by itself, in Edit Specialty and Edit Trait: its name, whom it works on and
/// when, what it does, and dim at the bottom the file that is in.
/// </summary>
internal static class EffectTip
{
    /// <summary>A line of it: what, how much of it, and how much WARNO gives where the mod changes that.</summary>
    public sealed record Line(string Name, string Amount, string? Was = null);

    /// <summary>The least it is wide, and the gap between its two columns.</summary>
    private const double Narrowest = 190, Gap = 22;

    /// <param name="title">The name of what it is for.</param>
    /// <param name="when">Whom it works on and when; none for what always works.</param>
    /// <param name="does">What it does.</param>
    /// <param name="file">Where that is, in the game's files.</param>
    /// <param name="mods">The mods whose rules add to what it does, over <paramref name="added"/>.</param>
    /// <param name="added">What they add; null for nothing.</param>
    public static ToolTip Of(string title, IReadOnlyList<Line> when, IReadOnlyList<Line> does, string file, string mods = "", IReadOnlyList<Line>? added = null)
    {
        var name = new TextBlock { Text = title, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "accent");
        var parts = new StackPanel { MinWidth = Narrowest, Children = { name } };
        if (when.Count > 0)
        {
            Grid rows = Rows(when);
            rows.SetResourceReference(TextElement.ForegroundProperty, "muted");
            parts.Children.Add(rows);
            parts.Children.Add(Divider());
        }
        parts.Children.Add(Rows(does));
        if (added is { Count: > 0 })
        {
            parts.Children.Add(Divider());
            if (mods != "") parts.Children.Add(Small(mods));
            parts.Children.Add(Rows(added));
        }
        parts.Children.Add(Divider());
        parts.Children.Add(Small(file));
        return new ToolTip { Content = parts };
    }

    /// <summary>A dim, small line of it: the file at the bottom, or the mods over what they add.</summary>
    private static TextBlock Small(string text)
    {
        var line = new TextBlock { Text = text, FontSize = 11, LineHeight = 15, TextWrapping = TextWrapping.Wrap };
        line.SetResourceReference(TextBlock.ForegroundProperty, "muted");
        return line;
    }

    /// <summary>
    /// The tooltip of one of WARNO's abilities, with the numbers it has now beside WARNO's where they differ, and under
    /// them what the rules of the mods that are on add.
    /// </summary>
    /// <param name="title">The ability's name, as its line shows it.</param>
    /// <param name="ability">It as WARNO has it.</param>
    /// <param name="now">It with the mod's numbers.</param>
    /// <param name="rules">What rules make of it; null for nothing.</param>
    public static ToolTip Of(string title, GameAbilityParts ability, GameAbilityParts now, AbilityByRules? rules)
    {
        // a number of the mod's own goes before what a rule makes of it
        List<Line> does = [.. ability.Effects.Zip(now.Effects).Select((effect, at) =>
            rules is null || effect.First.Effect != effect.Second.Effect ? Does(effect.First.Effect, effect.Second.Effect)
                : rules.Now[at] is GameEffect made ? Does(effect.First.Effect, made.Effect) : TakenOut(effect.First.Effect))];
        string packs = string.Join(", ", ability.Effects.Select(effect => effect.Pack).Distinct());
        return Of(title, [.. When(rules?.Made ?? ability)], does, Texts.Get("Units.Ability.Tip.File", ("name", packs), ("file", AbilityChangeRules.EffectsFile)),
            string.Join(", ", rules?.Mods ?? []), [.. (rules?.Added ?? []).Select(effect => Does(effect.Effect, effect.Effect))]);
    }

    /// <summary>An effect of WARNO's that a rule takes out: "Suppression: −20% → –".</summary>
    private static Line TakenOut(AbilityEffect was) => new(AbilityPopup.EffectList.KindText(was.Kind), "–", AbilityPopup.EffectList.AmountText(was));

    private static Line Does(AbilityEffect was, AbilityEffect now)
    {
        string name = AbilityPopup.EffectList.KindText(was.Kind), amount = AbilityPopup.EffectList.AmountText(was);
        return was.Amount != now.Amount ? new Line(name, AbilityPopup.EffectList.AmountText(now, withOption: false), amount)
            : new Line(name, amount == "" ? Texts.Get("Units.Ability.Yes") : amount);
    }

    /// <summary>Whom an ability works on and when, each a line: "Targets: Enemy units, 3,887 m", "Only tagged: AA_radar", "When: Not moving".</summary>
    private static IEnumerable<Line> When(GameAbilityParts parts)
    {
        ModAbility ability = parts.Ability;
        var lines = new List<Line>();
        // with effects on the unit itself, the targets only have to be near
        if (ability.RangeGru > 0)
            lines.Add(new(Texts.Get(parts.OnItself.Count > 0 ? "Units.Ability.Tip.Near" : "Units.Ability.Targets"),
                Texts.Get("Units.Ability.Tip.Reach", ("units", AbilityPopup.AffectsText(ability.Affects)), ("range", Texts.Number(ability.RangeGru)))));
        if (ability.OnlyTag is string only) lines.Add(new(Texts.Get("Units.Ability.OnlyTagged"), only));
        if (ability.NeverTag is string never) lines.Add(new(Texts.Get("Units.Ability.NeverTagged"), never));
        string when = Texts.Get("Units.Ability.When");
        foreach (AbilityCondition condition in ability.Conditions)
            lines.Add(condition.Kind switch
            {
                AbilityCondition.HasTag => new(Texts.Get("Units.Ability.Condition.HasTag"), condition.Tag ?? ""),
                AbilityCondition.HasNotTag => new(Texts.Get("Units.Ability.Condition.HasNotTag"), condition.Tag ?? ""),
                AbilityCondition.NotMoving => new(when, Texts.Get("Units.Ability.Tip.NotMoving")),
                AbilityCondition.Moving => new(when, Texts.Get("Units.Ability.Tip.Moving")),
                _ => new(when, AbilityPopup.ConditionText(condition)),
            });
        if (ability.Delay > 0) lines.Add(new(Texts.Get("Units.Ability.Delay"), ability.Delay.ToString("0.##", Texts.Catalog.Culture) + " " + Texts.Get("Units.Ability.Delay.Unit")));
        return lines.Count > 0 ? lines : [new Line(when, Texts.Get("Units.Ability.Tip.Always"))];
    }

    /// <summary>Lines in two columns: what at the left, how much at the right edge.</summary>
    private static Grid Rows(IReadOnlyList<Line> lines)
    {
        var rows = new Grid();
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rows.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (Line line in lines)
        {
            int row = rows.RowDefinitions.Count;
            rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = line.Name };
            var amount = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, Margin = new Thickness(Gap, 0, 0, 0) };
            if (line.Was is string was)
            {
                var before = new Run(was + " → ");
                before.SetResourceReference(TextElement.ForegroundProperty, "muted");
                var after = new Run(line.Amount);
                after.SetResourceReference(TextElement.ForegroundProperty, "accent");
                amount.Inlines.AddRange(new Inline[] { before, after });
            }
            else amount.Text = line.Amount;
            Grid.SetRow(name, row);
            Grid.SetRow(amount, row);
            Grid.SetColumn(amount, 1);
            rows.Children.Add(name);
            rows.Children.Add(amount);
        }
        return rows;
    }

    private static Border Divider()
    {
        var line = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 4) };
        line.SetResourceReference(Border.BackgroundProperty, "line");
        return line;
    }
}
