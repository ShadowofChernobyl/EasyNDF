using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Mods;
using EasyNdf.App.Text;
using EasyNdf.Data;

namespace EasyNdf.App;

/// <summary>
/// The mod the app comes with (WARNO Tactical Overhaul) may be newer in a new version of the app than the copy in the
/// user's Mods. After an update that brings a different one, the user is asked whether to update theirs: replace its
/// rule sets, keep both, or leave it. A tick stops the question for good (Settings > Data turns it back on).
/// </summary>
public partial class MainView
{
    /// <summary>Where the saved state keeps which bundled mod the user was last offered (a short hash of its text).</summary>
    public const string BundledModKey = "bundledMod";

    /// <summary>The setting that lets the question be asked.</summary>
    public const string AskBundledModSetting = "askBundledModUpdate";

    /// <summary>Where the saved state keeps that the question was answered Not Now, so the next start asks again.</summary>
    public const string BundledModLaterKey = "bundledModLater";

    /// <summary>Whether the question was answered Not Now at an earlier start.</summary>
    private static bool BundledModAskedLater() => AppData.Current.State[BundledModLaterKey] is JsonValue later && later.TryGetValue(out bool yes) && yes;

    /// <summary>A short name for the bundled mod's text: another text, another name.</summary>
    public static string BundledModMark(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    /// <summary>
    /// Update: the user's copy takes the new one's rule sets, their groups and every Armory change, as the question
    /// says, in place: it keeps its place in the list, its switch, its group, and its deck numbers, so decks shared as
    /// codes still read.
    /// </summary>
    public static void UpdateInPlace(Mod existing, Mod bundled)
    {
        existing.Presets = bundled.Presets;
        existing.PresetGroups = bundled.PresetGroups;
        existing.Divisions = bundled.Divisions;
        existing.Units = bundled.Units;
        existing.UnitEdits = bundled.UnitEdits;
        existing.Tabs = bundled.Tabs;
        existing.TabOrder = bundled.TabOrder;
        existing.Weapons = bundled.Weapons;
        existing.WeaponEdits = bundled.WeaponEdits;
        // what those are given: without these the game stops on a name nothing makes
        existing.WeaponTraits = bundled.WeaponTraits;
        existing.Specialties = bundled.Specialties;
        existing.Abilities = bundled.Abilities;
        existing.EffectEdits = bundled.EffectEdits;
        existing.Nations = bundled.Nations;
    }

    /// <summary>
    /// Whether to ask: the bundled mod is not the one last offered, the setting allows it, and the user still has a mod
    /// of its name. The state remembers the mod offered either way, so each new one is offered once.
    /// </summary>
    public static bool BundledModUpdateIsDue(JsonObject state, JsonObject settings, string bundledText, IEnumerable<string> modNames, string bundledName)
    {
        string mark = BundledModMark(bundledText);
        string? offered = state[BundledModKey] is JsonValue value && value.TryGetValue(out string? kept) ? kept : null;
        state[BundledModKey] = mark;
        if (offered == mark) return false;
        if (settings[AskBundledModSetting]?.GetValue<bool>() == false) return false;
        return modNames.Contains(bundledName);
    }

    /// <summary>Remembers the bundled mod as offered without asking: a first start, which has just been given it.</summary>
    private static void RememberBundledMod()
    {
        if (AppData.Current.State[BundledModKey] is not null) return;
        AppData.Current.State[BundledModKey] = BundledModMark(DefaultMods.Text);
        AppData.Current.SaveState();
    }

    /// <summary>
    /// What of the user's own copy of the bundled mod an update removes: its rule sets, divisions, units (new ones and
    /// changes to the game's) and weapons (new ones and changes) that the new copy doesn't have.
    /// </summary>
    public static (int RuleSets, int Divisions, int Units, int Weapons) RemovedByUpdate(Mod existing, Mod bundled)
    {
        static int Missing<T>(IEnumerable<T> own, IEnumerable<T> next, Func<T, string> key)
        {
            HashSet<string> kept = [.. next.Select(key)];
            return own.Count(item => !kept.Contains(key(item)));
        }
        return (Missing(existing.Presets.Where(set => set.ArmoryPart is null), bundled.Presets, set => set.Name),
            Missing(existing.Divisions, bundled.Divisions, division => division.Descriptor),
            Missing(existing.Units, bundled.Units, unit => unit.Descriptor) + Missing(existing.UnitEdits, bundled.UnitEdits, edit => edit.Descriptor),
            Missing(existing.Weapons, bundled.Weapons, weapon => weapon.Descriptor) + Missing(existing.WeaponEdits, bundled.WeaponEdits, edit => edit.Descriptor));
    }

    /// <summary>"1 rule set, 3 divisions, 1 unit, 4 weapons." for the question; null when an update removes nothing.</summary>
    private static string? RemovedByUpdateText(Mod existing, Mod bundled)
    {
        (int ruleSets, int divisions, int units, int weapons) = RemovedByUpdate(existing, bundled);
        List<string> parts = [];
        if (ruleSets > 0) parts.Add(Texts.Count("Main.BundledMod.Removes.RuleSets", ruleSets));
        if (divisions > 0) parts.Add(Texts.Count("Main.BundledMod.Removes.Divisions", divisions));
        if (units > 0) parts.Add(Texts.Count("Main.BundledMod.Removes.Units", units));
        if (weapons > 0) parts.Add(Texts.Count("Main.BundledMod.Removes.Weapons", weapons));
        return parts.Count == 0 ? null : Texts.Get("Main.BundledMod.Removes.List", ("list", string.Join(Texts.Get("Main.BundledMod.Removes.Separator"), parts)));
    }

    /// <summary>After an update: asks whether to update the user's copy of the bundled mod, when it is due.</summary>
    private async Task OfferBundledModUpdate()
    {
        Mod bundled = DefaultMods.TacticalOverhaul;
        // the user's copy is there but can't be read just now: it is asked at the first start at which it can
        if (AppData.Current.ModStore.Unreadable.Any(file => file.Mod == bundled.Name))
        {
            AppData.Current.State[BundledModLaterKey] = true;
            AppData.Current.SaveState();
            return;
        }
        JsonNode? offeredBefore = AppData.Current.State[BundledModKey]?.DeepClone();
        AppData.Current.State.Remove(BundledModLaterKey);
        bool due = BundledModUpdateIsDue(AppData.Current.State, AppData.Current.Settings, DefaultMods.Text, AppData.Current.Mods.Select(mod => mod.Name), bundled.Name);
        AppData.Current.SaveState();
        if (!due || AppData.Current.Mods.FirstOrDefault(mod => mod.Name == bundled.Name) is not Mod existing) return;
        // until a button answers it, the question counts as Not Now: closing the app while it is open asks it again at
        // the next start
        JsonNode? offeredNow = AppData.Current.State[BundledModKey]?.DeepClone();
        AppData.Current.State[BundledModKey] = offeredBefore?.DeepClone();
        AppData.Current.State[BundledModLaterKey] = true;
        AppData.Current.SaveState();

        var never = new CheckBox { Content = Texts.Get("Main.BundledMod.DontShow") };
        never.SetResourceReference(StyleProperty, "Tick");
        System.Windows.UIElement? removed = null;
        if (RemovedByUpdateText(existing, bundled) is string list)
        {
            // what Update takes from the user's own copy, under the words: its label in the headings' colour, then the counts
            var label = new System.Windows.Documents.Run(Texts.Get("Main.BundledMod.Removes"));
            label.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "accent");
            var line = new TextBlock { TextWrapping = System.Windows.TextWrapping.Wrap, Margin = new System.Windows.Thickness(44, 0, 0, 16) };
            line.Inlines.Add(label);
            line.Inlines.Add(new System.Windows.Documents.Run("  " + list));
            removed = line;
        }
        DialogAnswer answer = await Messages.Ask(Texts.Get("Main.BundledMod.Ask"), new DialogOptions
        {
            Icon = DialogIcon.Question,
            Title = Texts.Get("Main.BundledMod.Title", ("mod", bundled.Name)),
            Extra = removed,
            BesideButtons = never,
            Ok = Texts.Get("Main.BundledMod.Update"),
            OkTip = Texts.Get("Main.BundledMod.Update.Tip", ("mod", bundled.Name)),
            Alternative = Texts.Get("Main.BundledMod.KeepBoth"),
            AlternativeTip = Texts.Get("Main.BundledMod.KeepBoth.Tip", ("mod", bundled.Name)),
            AlternativeIsDefault = true,
            Cancel = Texts.Get("Main.BundledMod.NotNow"),
            CancelTip = Texts.Get("Main.BundledMod.NotNow.Tip"),
        });
        if (never.IsChecked == true)
        {
            AppData.Current.Settings[AskBundledModSetting] = false;
            AppData.Current.SaveSettings();
        }
        // answered (or turned off): this mod is not offered again
        if (answer.Choice is DialogChoice.Ok or DialogChoice.Alternative || never.IsChecked == true)
        {
            AppData.Current.State[BundledModKey] = offeredNow;
            AppData.Current.State.Remove(BundledModLaterKey);
            AppData.Current.SaveState();
        }
        if (answer.Choice == DialogChoice.Ok)
        {
            UpdateInPlace(existing, bundled);
            ArmoryRulesMade.Forget(existing.Name);
            AppData.Current.Save(existing);
        }
        else if (answer.Choice == DialogChoice.Alternative)
        {
            AppData.Current.ModStore.Import([bundled], (_, _) => ImportChoice.KeepBoth);
            // beside the user's own, switched off: both on would change every value twice
            ModStack.SetOn(bundled, false);
        }
        else
        {
            // Not Now: asked again at the next start (kept so above), unless the question was turned off
            return;
        }
        // steps to undo taken before this would bring back rule sets that are gone
        History.Forget();
        AppData.Current.TellModsChanged(new ModsChange(PresetsAdded: true));
        RulesTab.Model.Refresh();
    }
}
