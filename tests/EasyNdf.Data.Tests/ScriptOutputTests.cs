namespace EasyNdf.Data.Tests;

/// <summary>Reading GenerateMod.bat's output as it comes: whole lines, and the question or PAUSE prompt printed with no line end.</summary>
public class ScriptOutputTests
{
    private const string Question = "Would you like to remove unmodified files (recommended)? (y/n) ";

    [Fact]
    public void Lines_split_at_any_line_end_even_when_it_comes_in_two_pieces()
    {
        var output = new ScriptOutput();
        Assert.Equal(["one"], output.Add("one\r"));
        Assert.Equal(["two", "three"], output.Add("\ntwo\nthree\r\nfou"));
        Assert.Equal("fou", output.Partial);
        Assert.Equal(["four"], output.Add("r\n"));
        Assert.Equal("", output.Partial);
        Assert.Null(output.Flush());
    }

    [Fact]
    public void The_question_shows_as_the_unfinished_line_and_is_taken_out_once_answered()
    {
        var output = new ScriptOutput();
        List<string> lines = output.Add("WARNING: GameData\\a.ndf is unmodified\r\n\r\nWARNING: Your mod contains 12 unmodified files (see above). This *will* reduce your mod's compatibility with other mods.\r\nWould you like to remove ");
        Assert.Equal(12, lines.Select(ScriptOutput.UnmodifiedCount).Single(count => count is not null));
        Assert.False(ScriptOutput.IsRemoveUnmodifiedQuestion(output.Partial));
        output.Add("unmodified files (recommended)? (y/n) ");
        Assert.True(ScriptOutput.IsRemoveUnmodifiedQuestion(output.Partial));
        Assert.Equal(Question, output.TakePartial());
        Assert.Equal(["Generating mod..."], output.Add("Generating mod...\r\n"));
    }

    [Fact]
    public void Other_lines_are_not_the_question_nor_a_count()
    {
        Assert.False(ScriptOutput.IsRemoveUnmodifiedQuestion("Generating mod..."));
        Assert.False(ScriptOutput.IsRemoveUnmodifiedQuestion("Continue? (y/n) "));
        Assert.Null(ScriptOutput.UnmodifiedCount("WARNING: GameData\\a.ndf is unmodified"));
    }

    [Fact]
    public void Each_unmodified_file_line_is_told_apart_from_the_count_and_other_warnings()
    {
        Assert.True(ScriptOutput.IsUnmodifiedFileLine("WARNING: GameData\\Generated\\Gameplay\\Gfx\\Ammunition.ndf is unmodified"));
        Assert.False(ScriptOutput.IsUnmodifiedFileLine("WARNING: Your mod contains 12 unmodified files (see above). This *will* reduce your mod's compatibility with other mods."));
        Assert.False(ScriptOutput.IsUnmodifiedFileLine("WARNING: something else"));
    }

    [Fact]
    public void The_PAUSE_prompt_is_found_in_this_Windows_language_or_English_with_any_text_before_it()
    {
        Assert.Equal("", ScriptOutput.BeforePausePrompt("Press any key to continue . . . ", ""));
        Assert.Equal("", ScriptOutput.BeforePausePrompt("Drücken Sie eine beliebige Taste . . . ", "Drücken Sie eine beliebige Taste . . . "));
        Assert.Equal("Done", ScriptOutput.BeforePausePrompt("DonePress any key to continue . . . ", "Press any key to continue . . . "));
        Assert.Null(ScriptOutput.BeforePausePrompt(Question, "Press any key to continue . . . "));
        Assert.Null(ScriptOutput.BeforePausePrompt("", ""));
    }
}
