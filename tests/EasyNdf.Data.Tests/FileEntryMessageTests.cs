using EasyNdf.Data.FileList;

namespace EasyNdf.Data.Tests;

/// <summary>A row's status made again after a change of language.</summary>
public class FileEntryMessageTests
{
    [Fact]
    public void A_message_said_from_texts_is_made_again_and_one_set_as_text_is_kept()
    {
        string language = "en";
        var entry = new FileEntry();
        entry.Say(() => language == "en" ? "Preview: 1 edit" : "Vorschau: 1 Bearbeitung");
        Assert.Equal("Preview: 1 edit", entry.Message);

        language = "de";
        entry.SayAgain();
        Assert.Equal("Vorschau: 1 Bearbeitung", entry.Message);

        entry.Message = "Failed";
        language = "en";
        entry.SayAgain();
        Assert.Equal("Failed", entry.Message);
    }

    [Fact]
    public void What_a_file_holds_is_made_again_in_the_new_language()
    {
        string language = "en";
        var entry = new FileEntry();
        entry.Holds(() => language == "en" ? "1,589 descriptors" : "1.589 Deskriptoren");
        language = "de";
        entry.SayAgain();
        Assert.Equal("1.589 Deskriptoren", entry.Info);
    }
}
