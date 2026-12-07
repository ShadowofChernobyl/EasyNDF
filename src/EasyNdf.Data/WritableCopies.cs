namespace EasyNdf.Data;

/// <summary>
/// Copies into a mod's folder that a later export can replace. File.Copy keeps the source's read-only flag, and a
/// read-only copy could not be overwritten: exporting a second time into the same folder failed with "access denied"
/// for pictures that came from read-only files.
/// </summary>
public static class WritableCopies
{
    /// <summary>Copies a file over any earlier copy, read-only or not, and leaves the new copy writable.</summary>
    public static void Copy(string from, string to)
    {
        MakeWritable(to);
        File.Copy(from, to, overwrite: true);
        MakeWritable(to);
    }

    private static void MakeWritable(string path)
    {
        if (!File.Exists(path)) return;
        FileAttributes attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
    }
}
