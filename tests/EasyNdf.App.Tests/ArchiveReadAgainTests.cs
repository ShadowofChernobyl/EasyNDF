using System.IO;
using System.IO.Compression;
using EasyNdf.App.Files;
using EasyNdf.Data.FileList;

namespace EasyNdf.App.Tests;

/// <summary>
/// ⟳ beside the Source with the game's own files listed: an update of the game replaces its base.zip, and the list takes
/// the files as they are in it now, without losing what the user did to them.
/// </summary>
[Collection(AppModsTests.Name)]
public sealed class ArchiveReadAgainTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "EasyNdf.App.Tests", Guid.NewGuid().ToString("N"));

    public ArchiveReadAgainTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Zip => Path.Combine(folder, "base.zip");

    private string Start => Zip + " > ";

    /// <summary>Writes the archive anew and reads its files.</summary>
    private List<FileToAdd> Archive(params (string Path, string Text)[] files)
    {
        File.Delete(Zip);
        using (ZipArchive zip = ZipFile.Open(Zip, ZipArchiveMode.Create))
            foreach ((string path, string text) in files)
                using (var writer = new StreamWriter(zip.CreateEntry(path).Open())) writer.Write(text);
        return ArchiveReader.WithContent(Zip, ArchiveReader.NdfFilesListedIn(Zip));
    }

    private static async Task<FileListModel> Listing(List<FileToAdd> files)
    {
        var model = new FileListModel();
        await model.AddFiles(files, fromFolder: true, (_, _) => throw new InvalidOperationException("The files are all different."));
        return model;
    }

    private static FileEntry Row(FileListModel model, string name) => model.Entries.Single(entry => entry.Name == name);

    private static bool NoEdits(FileEntry entry) => false;

    [Fact]
    public async Task Files_the_archive_has_anew_are_replaced_and_keep_their_row()
    {
        FileListModel model = await Listing(Archive(("GameData/A.ndf", "A is 1"), ("GameData/B.ndf", "B is 1")));
        FileEntry a = Row(model, "A.ndf"), b = Row(model, "B.ndf");
        (a.On, a.ExportFolder, a.Scanned, b.Scanned) = (false, @"C:\Out", true, true);
        var replaced = new List<FileEntry>();
        model.RowReplaced += replaced.Add;

        IReadOnlyList<FileEntry> toRead = model.ReadArchiveAgain(Start, Archive(("GameData/A.ndf", "A is 2"), ("GameData/B.ndf", "B is 1")), adds: true, NoEdits);

        Assert.Equal("A is 2", FileContent.Text(Row(model, "A.ndf")));
        Assert.Equal([a], toRead);
        Assert.Equal([a], replaced);
        Assert.Equal((false, @"C:\Out", false), (a.On, a.ExportFolder, a.Scanned));
        Assert.True(b.Scanned);
    }

    [Theory]
    [InlineData(true, "A.ndf New.ndf")]
    [InlineData(false, "A.ndf")]
    public async Task Files_the_archive_lost_leave_the_list_and_those_it_gained_come_in_when_asked(bool adds, string listed)
    {
        FileListModel model = await Listing(Archive(("GameData/A.ndf", "A is 1"), ("GameData/Old.ndf", "B is 1")));

        model.ReadArchiveAgain(Start, Archive(("GameData/A.ndf", "A is 1"), ("GameData/New.ndf", "C is 1")), adds, NoEdits);

        Assert.Equal(listed, string.Join(' ', model.Entries.Select(entry => entry.Name)));
    }

    [Fact]
    public async Task Edits_made_by_hand_are_kept()
    {
        FileListModel model = await Listing(Archive(("GameData/Used.ndf", "A is 1"), ("GameData/Typed.ndf", "B is 1"), ("GameData/Gone.ndf", "C is 1")));
        foreach (string name in new[] { "Used.ndf", "Gone.ndf" })
        {
            // "Use in File List": the row has the edited text, and keeps the first one beside it
            FileEntry edited = Row(model, name);
            (edited.FirstContent, edited.ArchivedContent) = (edited.ArchivedContent, PackedBytes.Pack("Mine is 1"u8));
        }

        model.ReadArchiveAgain(Start, Archive(("GameData/Used.ndf", "A is 2"), ("GameData/Typed.ndf", "B is 2")), adds: true, entry => entry.Name == "Typed.ndf");

        Assert.Equal("Mine is 1", FileContent.Text(Row(model, "Used.ndf")));
        Assert.Equal("B is 1", FileContent.Text(Row(model, "Typed.ndf")));
        Assert.Equal("Mine is 1", FileContent.Text(Row(model, "Gone.ndf")));
    }

    [Fact]
    public async Task Files_from_elsewhere_are_let_be_and_the_same_archive_changes_nothing()
    {
        string own = Path.Combine(folder, "A.ndf");
        File.WriteAllText(own, "Own is 1");
        FileListModel model = await Listing([new FileToAdd("A.ndf", "GameData", own), .. Archive(("GameData/B.ndf", "B is 1"))]);
        int told = 0;
        model.FilesChanged += () => told++;

        Assert.Empty(model.ReadArchiveAgain(Start, Archive(("GameData/B.ndf", "B is 1")), adds: false, NoEdits));
        Assert.Equal(0, told);

        // the game's file of the same name does not take the place of the user's own
        model.ReadArchiveAgain(Start, Archive(("GameData/A.ndf", "A is 1"), ("GameData/B.ndf", "B is 1")), adds: true, NoEdits);
        Assert.Equal(["Own is 1", "B is 1"], model.Entries.Select(FileContent.Text));
    }
}
