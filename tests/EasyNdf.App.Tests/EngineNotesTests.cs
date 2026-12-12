using EasyNdf.App.Files;

namespace EasyNdf.App.Tests;

/// <summary>Details shows the rules' notes in the chosen language: in English each reads exactly as the rules write it.</summary>
public sealed class EngineNotesTests
{
    [Theory]
    [InlineData("Removed from the file.")]
    [InlineData("Removed from its list.")]
    [InlineData("Not removed. It is not in a list.")]
    [InlineData("Nothing removed. A Remove rule needs at least one condition.")]
    [InlineData("Nothing replaced. The text to find is empty.")]
    [InlineData("No descriptor with this name in the file.")]
    [InlineData("No property named \"MaxSpeed\" in this descriptor.")]
    [InlineData("The file \"GameData/Gameplay/Units.ndf\" could not be read. Nothing was read from it.")]
    [InlineData("The new name has no {Title}, so every copy would get the same name: only the first is made.")]
    [InlineData("\"Range\" was left alone. \"1,5\" is not a number. Write decimals with a point, like 1.5, and leave out any other text.")]
    [InlineData("Not run. The rule needs an object type.")]
    [InlineData("Not run. The rule needs a target.")]
    [InlineData("Not run. The rule needs a target and a number.")]
    [InlineData("Not run. The table needs a header row, a name column and at least one property column.")]
    [InlineData("Not run. The rule needs a source file.")]
    [InlineData("Not run. \"Ammunition.ndf\" is not on the Files tab.")]
    [InlineData("Not run. \"2.5\" is not a whole number.")]
    [InlineData("Not run. In \"Speed\", \"fast\" is not a number. Write decimals with a point, like 1.5, and leave out any other text.")]
    [InlineData("Not added. The descriptor text is empty.")]
    [InlineData("Not added. The text holds no descriptor.")]
    [InlineData("Not added. \"Only add when\" needs at least one condition.")]
    [InlineData("Not added. No descriptor passes the conditions.")]
    [InlineData("Not added. 1 descriptor passes the conditions.")]
    [InlineData("Not added. 3 descriptors pass the conditions.")]
    [InlineData("Not cloned. The rule needs a new name.")]
    [InlineData("Not cloned. \"Each descriptor that passes\" needs at least one condition.")]
    [InlineData("Not cloned. The rule needs a source name and a new name.")]
    [InlineData("Not cloned. \"2Bad\" is not a valid descriptor name.")]
    [InlineData("Not cloned. \"Descriptor_Unit_X\" was not found.")]
    public void Each_note_the_rules_write_reads_the_same_in_English(string note) => Assert.Equal(note, EngineNotes.Translated(note));

    [Theory]
    [InlineData("My own note on this rule.")]
    [InlineData("Not run. Unexpected ')' at 4.")]
    [InlineData("Failed. Expected at least 3, found 1.")]
    public void Other_notes_are_shown_as_written(string note)
    {
        Assert.Null(EngineNotes.Translated(note));
        Assert.Equal(note, EngineNotes.Shown(note));
    }
}
