using System.Text.Json.Nodes;
using System.Windows;
using EasyNdf.App.Divisions;
using EasyNdf.App.Text;
using EasyNdf.App.Weapons;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Weapons;

namespace EasyNdf.App.Rules;

/// <summary>
/// One line of the rule list (the HTML app's <c>renderRuleList</c>): its switch, its type's symbol, its name, and the
/// buttons that move, copy and delete it. A Group's line has a fold button too, and the rules under it are indented.
/// </summary>
public sealed class RuleRow : System.ComponentModel.INotifyPropertyChanged
{
    /// <summary>The rule's place in the preset, from 0.</summary>
    public required int Index { get; init; }

    /// <summary>The rule, as stored in the mod.</summary>
    public required JsonObject Rule { get; init; }

    /// <summary>
    /// Whether the line is selected. It can change on a line already shown: a click only changes the selection, so the
    /// lines are kept and told (see <see cref="ShowsTheSameAs"/>).
    /// </summary>
    public required bool IsSelected
    {
        get => isSelected;
        set
        {
            if (value == isSelected) return;
            isSelected = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }
    private bool isSelected;

    /// <inheritdoc/>
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Whether another line shows the same as this one, apart from being selected: the same rule in the same place,
    /// with the same name, type, switch, group and fold. Then this line can be kept, and only its selection changed.
    /// </summary>
    public bool ShowsTheSameAs(RuleRow other) =>
        Index == other.Index && ReferenceEquals(Rule, other.Rule) && IsInGroup == other.IsInGroup && BoxPart == other.BoxPart && IsOff == other.IsOff
        && HiddenCount == other.HiddenCount && IsLocked == other.IsLocked && Name == other.shownName && Kind == other.shownKind
        && IsOn == other.shownIsOn && IsFolded == other.IsFolded && Shows == other.shownShows && IsCut == other.IsCut && FoundText == other.FoundText && Piece == other.Piece;

    /// <summary>
    /// What the line showed when it was made. The rule is changed in place when its window saves it, so a line kept
    /// from before compares what it showed then, not what its rule holds now.
    /// </summary>
    private string? shownName, shownKind, shownShows;
    private bool shownIsOn;

    /// <summary>Notes what the line shows now, for <see cref="ShowsTheSameAs"/>.</summary>
    public RuleRow NoteShown()
    {
        (shownName, shownKind, shownShows, shownIsOn) = (Name, Kind, Shows, IsOn);
        return this;
    }

    /// <summary>Whether the rule sits under a Group's heading.</summary>
    public required bool IsInGroup { get; init; }

    /// <summary>Which part of its group's box the line is (<see cref="Controls.GroupBoxPart"/>); none for a rule in no group.</summary>
    public Controls.GroupBoxPart BoxPart { get; init; }

    /// <summary>The heading of the group the rule is in (the rule itself for a heading); null for a rule in no group.</summary>
    public JsonObject? Heading { get; init; }

    /// <summary>Whether the rule is cut and waits for a paste to move it: its line is faded.</summary>
    public bool IsCut { get; init; }

    /// <summary>Whether the rule is switched off, or its group is.</summary>
    public required bool IsOff { get; init; }

    /// <summary>For a folded Group: how many rules it hides.</summary>
    public required int HiddenCount { get; init; }

    /// <summary>A folded Group's count, shown beside its name: "12 rules hidden".</summary>
    public string HiddenText => Texts.CountWide("Rules.Group.Hidden", HiddenCount);

    /// <summary>
    /// Whether the rule is locked: made from the Armory in an Armory preset, and changed there. It shows a lock
    /// in place of its move, copy and delete buttons.
    /// </summary>
    public bool IsLocked { get; init; }

    /// <summary>The file a rule of an Armory preset writes: "UNITS.csv"; "Scorcher.fbx +14" for the first of several; empty for none.</summary>
    public static string FileLabelOf(JsonNode? rule)
    {
        IReadOnlyList<string> files = ArmoryFileAndTextRules.PathsWrittenBy(rule);
        return files.Count == 0 ? "" : files[0][(files[0].LastIndexOf('/') + 1)..] + (files.Count > 1 ? " +" + (files.Count - 1) : "");
    }

    /// <summary>What a rule made from the Armory changes: "Name" or "Picture" for those, else its kind; "" for any other rule.</summary>
    public string Shows => (string?)Rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.ShowsKey] ?? "";

    /// <summary>Whether the rule's symbol is a picture: a division's emblem, a unit's card picture, a specialty's or a weapon trait's icon.</summary>
    public bool ShowsPicture => Shows == "Picture";

    /// <summary>
    /// The picture a picture rule gives, small, in place of the type's symbol: one of the user's own, or one of the game's.
    /// A weapon trait's icon is a black shape, drawn light as everywhere else in the app.
    /// </summary>
    public FrameworkElement? Picture
    {
        get
        {
            if (!ShowsPicture || Rule[DivisionChangeRules.ArmoryKey] is not JsonObject armory) return null;
            var file = (string?)armory[DivisionChangeRules.PictureFileKey];
            if (file is not null && ((string?)armory[DivisionChangeRules.ChangeKey])?.StartsWith(WeaponTraitChangeRules.ChangePrefix, StringComparison.Ordinal) == true)
                return TraitIcon.From(ModFolders.FindPicture(file) ?? file, 8);
            return new DivisionEmblem((string?)armory[DivisionChangeRules.PictureSourceKey], 16, keepsRoom: true, file);
        }
    }

    /// <summary>The rule's type: "Edit", "Add", ... "Group", "Variable".</summary>
    public string Kind => (string?)Rule["Kind"] is { Length: > 0 } kind ? kind : "Edit";

    /// <summary>Whether this is a Group's heading.</summary>
    public bool IsGroup => Kind == "Group";

    /// <summary>The rule's name, or "(unnamed)".</summary>
    public string Name => (string?)Rule["Name"] is { Length: > 0 } name ? name : Texts.Get("Rules.Rule.Unnamed");

    /// <summary>The rule's own switch.</summary>
    public bool IsOn => Rule["Enabled"]?.GetValue<bool>() != false;

    /// <summary>Whether this Group's rules are folded away: as the mod keeps it, or, among rules a search found, for that search.</summary>
    public bool IsFolded { get; init; }

    /// <summary>For a Group a search found some rules of: "3 of 12"; empty when all of them show.</summary>
    public string FoundText { get; init; } = "";

    /// <summary>What a Group's line says at its right: how many of its rules were found, or how many are folded away.</summary>
    public string CountText => FoundText != "" ? FoundText : HiddenText;

    /// <summary>Whether <see cref="CountText"/> shows.</summary>
    public bool ShowsCount => FoundText != "" || IsFolded;

    /// <summary>For a rule found by what it holds and not by its name: the piece that holds the words, such as "MaximumRangeGRU"; else empty.</summary>
    public string Piece { get; init; } = "";

    /// <summary>Whether <see cref="Piece"/> shows.</summary>
    public bool HasPiece => Piece != "";

    /// <summary>
    /// The type's symbol (the HTML app's <c>KSYM</c>), such as ✎ for Edit; "Aa" for a rule that names a division, and
    /// none for one that gives it a picture, which shows the picture instead.
    /// </summary>
    public string SymbolText => Shows switch
    {
        "Name" => NameSymbol,
        "Picture" => "",
        _ => Symbols.GetValueOrDefault(Kind, ("", "muted")).Item1,
    };

    /// <summary>The theme colour the symbol is drawn in, such as "muted" for Edit.</summary>
    public string SymbolColour => Shows == "Name" ? "accent" : Symbols.GetValueOrDefault(Kind, ("", "muted")).Item2;

    /// <summary>The symbol of a rule that names a division.</summary>
    public const string NameSymbol = "Aa";

    /// <summary>The symbol's tooltip, such as "Edit rule. Click to open."</summary>
    public string SymbolTip => Shows switch
    {
        "Name" => Texts.Get("Rules.Rule.SymbolTip", ("kind", Texts.Get("Rules.Kind.DivisionName"))),
        "Picture" => Texts.Get("Rules.Rule.SymbolTip", ("kind", Texts.Get(Rule[DivisionChangeRules.ArmoryKey]?[DivisionChangeRules.DivisionKey] is null ? "Weapons.Pane.Picture" : "Rules.Kind.DivisionEmblem"))),
        _ => Texts.Get("Rules.Rule.SymbolTip", ("kind", RuleKindNames.Of(Kind))),
    };

    /// <summary>A rule type's symbol and the theme colour it is drawn in, as the rule list shows them.</summary>
    public static (string Text, string Colour) SymbolOf(string kind) => Symbols.GetValueOrDefault(kind, ("", "muted"));

    /// <summary>What each rule type does, in a line: the New rule menu's tooltips, from the Help page on rule types.</summary>
    public static string SummaryOf(string kind) => kind switch
    {
        "Edit" => Texts.Get("Rules.KindSummary.Edit"),
        "Add" => Texts.Get("Rules.KindSummary.Add"),
        "Clone" => Texts.Get("Rules.KindSummary.Clone"),
        "Remove" => Texts.Get("Rules.KindSummary.Remove"),
        "Replace" => Texts.Get("Rules.KindSummary.Replace"),
        "Scale" => Texts.Get("Rules.KindSummary.Scale"),
        "Formula" => Texts.Get("Rules.KindSummary.Formula").Replace("`", ""),
        "Table" => Texts.Get("Rules.KindSummary.Table"),
        "Lookup" => Texts.Get("Rules.KindSummary.Lookup"),
        "Text" => Texts.Get("Rules.KindSummary.Text"),
        "File" => Texts.Get("Rules.KindSummary.File"),
        "Check" => Texts.Get("Rules.KindSummary.Check"),
        "Group" => Texts.Get("Rules.KindSummary.Group"),
        "Variable" => Texts.Get("Rules.KindSummary.Variable").Replace("`", ""),
        _ => "",
    };

    /// <summary>The Group rule's symbol, a folder: drawn by <see cref="Controls.FolderGlyph"/> wherever it is shown, not written.</summary>
    public const string FolderSymbol = "\U0001F5C0";

    private static readonly Dictionary<string, (string, string)> Symbols = new()
    {
        ["Edit"] = ("✎", "muted"), ["Add"] = ("⊞", "d-add"), ["Clone"] = ("⧉", "s-keyword"),
        ["Remove"] = ("⊟", "d-del"), ["Replace"] = ("⇄", "s-param"), ["Scale"] = ("⇅", "s-number"),
        ["Formula"] = ("ƒ", "s-func"), ["Table"] = ("▦", "s-field"), ["Lookup"] = ("⌕", "s-const"),
        ["Text"] = ("¶", "s-string"), ["File"] = ("❏", "s-keyword"),
        ["Check"] = ("✓", "ok"), ["Variable"] = ("\U0001D465", "s-string"), ["Group"] = (FolderSymbol, "accent"),
    };
}
