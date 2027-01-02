using System.Text.Json.Nodes;
using EasyNdf.App.Dialogs;
using EasyNdf.App.Editor;
using EasyNdf.App.Mods;
using EasyNdf.App.Pages;
using EasyNdf.App.Text;
using EasyNdf.Data;
using EasyNdf.Data.FileList;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Files;

/// <summary>
/// The lines of the popup of an export that stops: a name as the Armory gives it, and what is wrong in a few words. What
/// is wrong with many things alike is one line that counts them. A name no file makes keeps its own columns: what names
/// it, its kind, and the name.
/// </summary>
public static class StopLines
{
    /// <summary>The most things with one problem that still have a line each.</summary>
    public const int MostApart = 3;

    /// <summary>How many names the tooltip of a line that counts them gives.</summary>
    private const int NamesInTip = 12;

    /// <summary>The lines, in the order the problems were found.</summary>
    /// <param name="rules">Where a rule behind a line opens.</param>
    /// <param name="showFile">Shows a file's row on the Files tab: where a line with no rule behind it leads.</param>
    public static List<PopupLine> Of(IReadOnlyList<FileRunner.Stop> stops, RulesPage rules, Action<FileEntry> showFile)
    {
        Func<FileRunner.Stop, Action?> opens = Opener(stops, rules, showFile);
        var lines = new List<PopupLine>();
        // the first word of a kind and problem holds the place of all those like it
        foreach (IGrouping<object, FileRunner.Stop> alike in stops.GroupBy(stop => stop.Name is null ? (object)(StopNames.KindOf(stop.About), stop.Problem) : stop))
        {
            // each thing once: a loadout's six weapons can all have the one problem
            List<FileRunner.Stop> same = [.. alike.DistinctBy(stop => stop.About)];
            FileRunner.Stop first = same[0];
            if (first.Name is { } missing) lines.Add(new PopupLine(StopNames.Of(missing.In), KindOf(missing.Kind), missing.Name, IsBad: true, opens(first)));
            else if (same.Count <= MostApart) lines.AddRange(same.Select(stop => new PopupLine(StopNames.Of(stop.About), "", stop.Problem, IsBad: true, opens(stop)) { Tip = TipOf(stop, stop.Problem) }));
            else
            {
                string problem = first.OfSeveral?.Invoke(same.Count) ?? first.Problem;
                lines.Add(new PopupLine(StopNames.Several(StopNames.KindOf(first.About), same.Count), "", problem, IsBad: true, opens(first)) { Tip = TipOf(first, problem, same) });
            }
        }
        return lines;
    }

    /// <summary>All of what is wrong, what it does, and where: its own name in the file, or the names of all those counted.</summary>
    private static string TipOf(FileRunner.Stop stop, string problem, List<FileRunner.Stop>? several = null)
    {
        string name = stop.Look?.Name ?? stop.About;
        string where = several is null
            ? stop.Row is null || name == stop.Row.Name ? name : Texts.Get("Files.Run.Stop.Where", ("name", name), ("file", stop.Row.Name))
            : string.Join(", ", several.Take(NamesInTip).Select(each => StopNames.Of(each.About))) + (several.Count > NamesInTip ? ", …" : "");
        return problem + "\n" + (stop.Effect ?? Texts.Get("Editor.Value.GenerationFails")) + "\n" + where;
    }

    /// <summary>
    /// What a click on a problem opens: the rule that wrote the value, or the wrong name; else the last that changed what
    /// the problem is about, or names it; else the row of its file.
    /// </summary>
    private static Func<FileRunner.Stop, Action?> Opener(IReadOnlyList<FileRunner.Stop> stops, RulesPage rules, Action<FileEntry> showFile)
    {
        // Tuned for speed: all the names are looked for in the mods' rules at once (RulesNaming)
        List<string> names = [.. stops.SelectMany(stop => new[] { stop.Name?.Name ?? stop.Wrong, stop.Look?.Name ?? "", stop.About }).Where(name => name != "").Distinct()];
        List<(Mod Mod, Dictionary<string, JsonNode> Rules)> running = [.. ModStack.Running.Select(mod => (mod, RulesNaming.LastWith(mod, names)))];
        Action? RuleWith(string name)
        {
            // the last mod that has one wins
            foreach ((Mod mod, Dictionary<string, JsonNode> found) in Enumerable.Reverse(running))
                if (found.TryGetValue(name, out JsonNode? rule)) return () => rules.ShowRule(mod, rule);
            return null;
        }
        return stop =>
        {
            if (stop is { Value: { Rule: >= 0 } value, Row: { LastRun: { } run } written }) return () => rules.OpenRuleOfRun(run, value.Rule, written);
            if (stop.Look is var (look, type)) return RuleOfRunNaming(stop, rules, look) ?? RuleOfRun(stop, rules, about: type) ?? RuleWith(look) ?? (stop.Row is FileEntry its ? () => showFile(its) : null);
            return (stop.Name is { } missing ? RuleWith(missing.Name) : stop.Wrong != "" ? RuleOfRun(stop, rules, stop.Wrong) ?? RuleWith(stop.Wrong) : null)
                ?? RuleOfRun(stop, rules) ?? RuleWith(stop.About) ?? (stop.Row is FileEntry row ? () => showFile(row) : null);
        };
    }

    /// <summary>The last rule of the run that changed what a problem is about.</summary>
    /// <param name="written">Given, the last that wrote this there.</param>
    /// <param name="about">What the log calls it, where that is not what the problem is about.</param>
    private static Action? RuleOfRun(FileRunner.Stop stop, RulesPage rules, string written = "", string? about = null)
    {
        if (stop.Name is not null || stop.Row is not { LastRun: { } run } row) return null;
        about ??= stop.About;
        int last = RunValueError.LastRuleOf(run.Result.Logs, about, written);
        // a division's units are in a list of its own
        if (last < 0) last = RunValueError.LastRuleOf(run.Result.Logs, about + "_Rule", written);
        return last < 0 ? null : () => rules.OpenRuleOfRun(run, last, row);
    }

    /// <summary>
    /// The last rule of the run on the problem's file that names something: the one that makes it, or the last that changes it
    /// by its name. For what the run's log can't tell from others of its class.
    /// </summary>
    private static Action? RuleOfRunNaming(FileRunner.Stop stop, RulesPage rules, string name)
    {
        if (stop.Row is not { LastRun: { } run } row) return null;
        foreach (RuleSource source in run.RuleSources.Reverse())
        {
            if (ModStack.Running.FirstOrDefault(mod => mod.Name == source.Mod)?.Presets.FirstOrDefault(each => each.Name == source.RuleSet) is not ModPreset ruleSet) continue;
            JsonArray its = ruleSet.RulesToRead();
            for (int at = Math.Min(source.Count, its.Count) - 1; at >= 0; at--)
            {
                int place = source.First + at;
                if (run.Result.Stats[place] is { Enabled: true, OffByGroup: false, Kind: not "Group" } && RulesNaming.Names(its[at], name)) return () => rules.OpenRuleOfRun(run, place, row);
            }
        }
        return null;
    }

    private static string KindOf(MissingKind kind) => Texts.Get(kind switch
    {
        MissingKind.Unit => "Units.Table.Unit",
        MissingKind.Weapon => "Units.Weapons.Weapon",
        MissingKind.Ability => "Armory.Update.Ability",
        MissingKind.Division => "Divisions.Pane.Division",
        MissingKind.Orders => "Files.Run.Stop.Orders",
        _ => "Armory.Update.Loadout",
    });
}
