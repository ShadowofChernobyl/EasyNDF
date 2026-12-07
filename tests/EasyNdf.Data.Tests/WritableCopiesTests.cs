namespace EasyNdf.Data.Tests;

/// <summary>Copies into a mod's folder stay writable, so exporting again into the same folder can replace them.</summary>
public class WritableCopiesTests
{
    [Fact]
    public void A_read_only_source_can_be_copied_over_its_earlier_copy()
    {
        string folder = Directory.CreateTempSubdirectory("easyndf-copies-").FullName;
        try
        {
            string source = Path.Combine(folder, "Emblem.png"), target = Path.Combine(folder, "Out", "Emblem.png");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(source, [1, 2, 3]);
            File.SetAttributes(source, FileAttributes.ReadOnly);

            WritableCopies.Copy(source, target);
            Assert.False(File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly));

            // a copy left read-only by an earlier export is replaced too
            File.SetAttributes(target, FileAttributes.ReadOnly);
            File.SetAttributes(source, FileAttributes.Normal);
            File.WriteAllBytes(source, [4, 5]);
            File.SetAttributes(source, FileAttributes.ReadOnly);
            WritableCopies.Copy(source, target);

            Assert.Equal([4, 5], File.ReadAllBytes(target));
            Assert.False(File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly));
        }
        finally
        {
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(folder, recursive: true);
        }
    }
}
