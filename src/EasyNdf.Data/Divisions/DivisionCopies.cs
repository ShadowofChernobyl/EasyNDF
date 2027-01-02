using System.Text.RegularExpressions;
using EasyNdf.Data.Game;
using EasyNdf.Data.Units;

namespace EasyNdf.Data.Divisions;

/// <summary>
/// What a division made from one of the game's starts out with where rules for every division run after the Armory's. A
/// new division's rules write all of it from the game's, so what a rule does to the one it is made from by name does not
/// reach it; what a rule does to every division does. To tell the two apart, the rules that run after are run on the
/// game's files with each division under a name no rule gives it, as a new one has (<see cref="Renamed"/>).
/// </summary>
public sealed partial class DivisionCopies
{
    /// <summary>The files a division's units, costs and details are read from.</summary>
    public static readonly string[] Files = ["Divisions.ndf", "DivisionRules.ndf", "DivisionCostMatrix.ndf"];

    private readonly Dictionary<string, string> names = new(StringComparer.Ordinal), back = new(StringComparer.Ordinal);

    /// <param name="game">The game's divisions.</param>
    public DivisionCopies(IReadOnlyList<Division> game)
    {
        for (int at = 0; at < game.Count; at++)
        {
            // named as a new division's are (ModDivision.NewDescriptor)
            string cfgName = "Copy_" + (at + 1) + "_multi", descriptor = "Descriptor_Deck_Division_" + cfgName;
            Name(game[at].Descriptor, descriptor);
            Name(game[at].RuleName, descriptor + "_Rule");
            Name(game[at].CostMatrixName, "MatrixCostName_" + cfgName);
            Name(game[at].CfgName, cfgName);
        }

        void Name(string name, string copy)
        {
            if (name != "" && names.TryAdd(name, copy)) back.TryAdd(copy, name);
        }
    }

    /// <summary>One of the files' text, with each of the game's divisions, its rule and its costs under a copy's name.</summary>
    public string Renamed(string text) => With(names, text);

    /// <summary>The text with each under the game's name again.</summary>
    public string NamedBack(string text) => With(back, text);

    private static string With(Dictionary<string, string> names, string text) =>
        Names().Replace(text, name => names.GetValueOrDefault(name.Value, name.Value));

    // a division's descriptor or rule, its costs, or its internal name: CfgName = 'RFA_1_Luftlande_multi'
    [GeneratedRegex(@"\b(?:Descriptor_Deck_Division|MatrixCostName)_\w+|(?<=\bCfgName\s*=\s*['""])\w+")]
    private static partial Regex Names();

    /// <summary>
    /// The game's divisions as one made from each starts out: read from the files as the rules that run after make them,
    /// with its battlegroup as the game has it, as the new one's is written from that.
    /// </summary>
    /// <param name="loaded">The units as the source has them.</param>
    /// <param name="changedFiles">The files with what the rules made of them, under the game's names again.</param>
    public static IReadOnlyList<Division> Read(LoadedUnits loaded, IReadOnlyList<ChangedFile> changedFiles)
    {
        using var files = new GameDataFiles(GameInstall.BaseZipOf(loaded.Source.GameFolder), loaded.Source.Mod?.Folder, changedFiles);
        return Of(loaded.Catalog.Divisions, DivisionReader.Read(files, loaded.Texts, []));
    }

    /// <summary>The game's divisions, each as read where it was read again.</summary>
    internal static IReadOnlyList<Division> Of(IReadOnlyList<Division> game, IReadOnlyList<Division> read)
    {
        var made = new Dictionary<string, Division>(StringComparer.Ordinal);
        foreach (Division division in read) made.TryAdd(division.Descriptor, division);
        return [.. game.Select(division => made.TryGetValue(division.Descriptor, out Division? copy) ? copy with { Battlegroup = division.Battlegroup } : division)];
    }
}
