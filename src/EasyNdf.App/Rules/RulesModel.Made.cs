using System.Text.Json.Nodes;

namespace EasyNdf.App.Rules;

/// <summary>
/// A rule of the Armory's that stays empty until the export makes what it writes
/// (<see cref="Files.FileRunner.IsMadeAtExport"/>), shown in the rule window with that: the window reads a copy that has
/// it in the rule's place, which is never saved.
/// </summary>
public sealed partial class RulesModel
{
    /// <summary>The rule shown so, and its copy; null for none.</summary>
    private JsonNode? madeOf;
    private JsonObject? madeRule;

    /// <summary>The open rule's copy with what the export writes; null when it has none.</summary>
    private JsonObject? OpenMadeRule => madeRule is not null && CurrentRule < Rules.Count && ReferenceEquals(Rules[CurrentRule], madeOf) ? madeRule : null;

    /// <summary>Whether the open rule is shown with what the export writes.</summary>
    public bool IsOpenRuleMade => OpenMadeRule is not null;

    /// <summary>Shows a rule with what the export writes.</summary>
    /// <param name="rule">The rule, as the rule set has it.</param>
    /// <param name="made">Its copy with what the export writes.</param>
    public void ShowMade(JsonObject rule, JsonObject made)
    {
        (madeOf, madeRule) = (rule, made);
        // nothing in it is a change to save
        if (IsEditingRule) ruleBeforeEditing = made;
        Refresh();
    }

    /// <summary>The window closes on a rule shown so: nothing was changed. False when none is.</summary>
    private bool ForgetMade()
    {
        if (madeRule is null) return false;
        (madeOf, madeRule) = (null, null);
        ruleBeforeEditing = null;
        addedBeforeEditing = null;
        Refresh();
        return true;
    }
}
