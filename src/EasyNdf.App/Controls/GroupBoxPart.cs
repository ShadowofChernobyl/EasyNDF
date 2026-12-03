namespace EasyNdf.App.Controls;

/// <summary>
/// Which part of a group's box a line of a list is: a group is drawn as a sunken box holding its heading and its
/// members (the Mods tab's mods, rule sets and rules). The lines draw the box's edges between them.
/// </summary>
public enum GroupBoxPart
{
    /// <summary>In no group: no box.</summary>
    None,

    /// <summary>A heading with members under it: the box's top and sides.</summary>
    Top,

    /// <summary>A member with more under it: the box's sides.</summary>
    Middle,

    /// <summary>A group's last member: the box's sides and bottom.</summary>
    Bottom,

    /// <summary>A heading alone (folded, or with no members): the whole box.</summary>
    Whole,
}
