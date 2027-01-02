namespace EasyNdf.App.Units;

/// <summary>A value of a unit or a weapon that a change makes another, as the Unit and Weapon panes name and write it.</summary>
/// <param name="Name">Its name: "Road speed".</param>
/// <param name="Part">The pane's section it is in: "Stats".</param>
/// <param name="Was">What it is now; empty for one with nothing short to write, such as the weapons.</param>
/// <param name="Will">What it is then.</param>
internal sealed record ValueChange(string Name, string Part, string Was = "", string Will = "")
{
    /// <summary>The name where the section is not seen: with it when the name alone is not clear, "Front armor", "Ground (Range)".</summary>
    public string Label { get; init; } = Name;

    /// <summary>"260 → 280"; empty for one with nothing short to write.</summary>
    public string Values => Was == "" && Will == "" ? "" : Was + " → " + Will;

    /// <summary>"Cost 260 → 280".</summary>
    public string Short => Values == "" ? Label : Label + " " + Values;
}
