using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using EasyNdf.Engine.Editing;
using Xunit.Abstractions;

namespace EasyNdf.Engine.Tests;

/// <summary>Export's warning for value names and classes the game no longer has.</summary>
public class RemovedNamesTests(ITestOutputHelper output)
{
    private const string NewGame = """
        export Ammo_Rifle is TAmmunitionDescriptor
        (
            ShotsCountPerSalvo = 7
        )
        export Selector is TUIMouseWidgetSelector_Attack
        (
            Other = 1
        )
        """;

    private const string ModText = """
        // AffecteParNombre = True in a comment is passed over
        export Ammo_Rifle is TAmmunitionDescriptor
        (
            ShotsCountPerSalvo = 7
            AffecteParNombre = True
            Name = "MaxAccelerationGRU = 1"
        )
        export Ammo_Missile is TAmmunitionDescriptor
        (
            MaxAccelerationGRU = 2826
            Effects = [ TUnitEffectIncreaseSpecializedDetectionDescriptor(VisionType = 1, BonusValueGRU = 0) ]
        )
        export Other is TSomethingElse
        (
            AffecteParNombre = True
        )
        """;

    private static IReadOnlySet<string> ClassesOf(params string[] texts)
    {
        var classes = new HashSet<string>(StringComparer.Ordinal);
        foreach (string text in texts) ExportValueCheck.AddClassesOf(text, classes);
        return classes;
    }

    [Fact]
    public void NamesTheGameNoLongerUsesAreFoundInTheirClassOnly()
    {
        RemovedSet removed = RemovedNames.From([NewGame], ClassesOf(NewGame));
        Assert.Equal(["AffecteParNombre", "MaxAccelerationGRU"], removed.Fields["TAmmunitionDescriptor"].Order());
        Assert.Equal(["BlinkingInterval"], removed.Fields["TUIMouseWidgetSelector_Attack"]);
        // classes the game's files don't have are not asked about
        Assert.False(removed.Fields.ContainsKey("TWorldInterfaceDescriptor"));
        Assert.Contains("TUnitEffectIncreaseSpecializedDetectionDescriptor", removed.Classes);

        Assert.Equal(
            [new RemovedName("Ammo_Rifle", "AffecteParNombre"), new RemovedName("Ammo_Missile", "MaxAccelerationGRU"),
             new RemovedName("Ammo_Missile", "TUnitEffectIncreaseSpecializedDetectionDescriptor")],
            RemovedNames.Find(ModText, removed));
    }

    [Fact]
    public void AGameBeforeTheUpdateReportsNothing()
    {
        // the game's ammunition still writes the names, and still has the class
        RemovedSet removed = RemovedNames.From([ModText], ClassesOf(ModText));
        Assert.False(removed.Fields.ContainsKey("TAmmunitionDescriptor"));
        Assert.DoesNotContain("TUnitEffectIncreaseSpecializedDetectionDescriptor", removed.Classes);
        Assert.Empty(RemovedNames.Find(ModText, removed));
        Assert.Empty(RemovedNames.Find(ModText, RemovedSet.None));
    }

    [Fact]
    public void ARenamedOrDeclaredClassIsNotReportedHere()
    {
        // an older form of a class the game has is the renamed-class check's
        Assert.DoesNotContain("TGDOperatorInteger", RemovedNames.From([], new HashSet<string> { "TGDOperatorInteger_New" }).Classes);
        RemovedSet removed = RemovedNames.From([], new HashSet<string>());
        Assert.Contains("TGDOperatorInteger", removed.Classes);
        Assert.Empty(RemovedNames.Find("template TGDOperatorInteger [] is TBase ()\nexport A is TGDOperatorInteger ()", removed));
        Assert.Equal([new RemovedName("A", "TGDOperatorInteger")], RemovedNames.Find("export A is TGDOperatorInteger\n(\n)", removed));
    }

    /// <summary>On WARNO v217301's own files (kept on the test machine): the set found, and the time of a check of every file.</summary>
    [Fact]
    public void RealGameFilesGiveTheUpdatesNamesQuickly()
    {
        const string zip = @"E:\work\EasyNDF\warno-217301\base-new.zip";
        if (!File.Exists(zip)) return;
        var texts = new List<string>();
        using (ZipArchive archive = ZipFile.OpenRead(zip))
            foreach (ZipArchiveEntry entry in archive.Entries.Where(entry => entry.FullName.EndsWith(".ndf", StringComparison.OrdinalIgnoreCase)))
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                texts.Add(reader.ReadToEnd());
            }
        var clock = Stopwatch.StartNew();
        IReadOnlySet<string> classes = ClassesOf([.. texts]);
        RemovedSet removed = RemovedNames.From(texts, classes);
        output.WriteLine($"set from {texts.Count} files: {clock.ElapsedMilliseconds} ms");
        Assert.Equal(["AffecteParNombre", "MaxAccelerationGRU"], removed.Fields["TAmmunitionDescriptor"].Order());
        Assert.Equal(["OptionManager"], removed.Fields["TUISpecificInGameResources"]);
        Assert.Equal(["World3D"], removed.Fields["TWorldInterfaceDescriptor"]);
        Assert.Equal(["TGDOperatorInteger", "TUnitEffectIncreaseSpecializedDetectionDescriptor"], removed.Classes.Order());

        // the game's own files write none of them; every file checked as an export would
        clock.Restart();
        int found = texts.Sum(text => RemovedNames.Find(text, removed).Count);
        output.WriteLine($"check of {texts.Count} files: {clock.ElapsedMilliseconds} ms");
        Assert.Equal(0, found);
        Assert.True(clock.ElapsedMilliseconds < 5000);
    }
}
