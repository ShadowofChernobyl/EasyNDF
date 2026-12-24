using EasyNdf.App.Mods;
using EasyNdf.App.Pages;
using EasyNdf.Data;

namespace EasyNdf.App.Units;

/// <summary>
/// Tuned for speed: what the Armory asks of the mods' rule sets (the pictures and flags they carry, the divisions they
/// make, the files they are for), worked out in the background once they are put away, rather than on the first click on
/// the Armory or after a change. Kept with the rules put away (<see cref="ModPreset.FromRules"/>), so a rule set not
/// changed since costs a look. Keep it that way when tidying.
/// </summary>
internal static class ArmoryAhead
{
    private static Task work = Task.CompletedTask;

    /// <summary>Starts working it out for the mods that are on and the open one. Called on the window's thread.</summary>
    public static void Prepare()
    {
        if (!work.IsCompleted) return;
        List<ModPreset> ruleSets = [.. ModStack.Running.Append(AppData.Current.OpenMod).Distinct().SelectMany(mod => mod.Presets)];
        work = Task.Run(() =>
        {
            foreach (ModPreset ruleSet in ruleSets)
            {
                ModPictureSources.Prepare(ruleSet);
                UnitsPage.PrepareRuleSet(ruleSet);
            }
        });
    }
}
