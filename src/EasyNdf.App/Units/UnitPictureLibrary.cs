using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EasyNdf.Data.Divisions;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// The pictures of the units shown on the Units tab, and their nations' flags, ready to draw. The first time a picture
/// is wanted it is taken out of the game's files (see <see cref="UnitPictureStore"/>), in the background; after that
/// it is read from the app's cache folder. The pictures drawn most recently are kept in memory, made only as big as
/// they are drawn, so scrolling back is instant without holding every picture.
/// </summary>
public sealed class UnitPictureLibrary(UnitPictureStore store, IReadOnlyDictionary<string, string> flagSources)
{
    /// <summary>
    /// How much memory the pictures kept may take: a few screens of cards. A picture takes 4 bytes a pixel, so a card's
    /// takes about 100 to 400 KB, by the screen's scaling.
    /// </summary>
    private const long BytesKept = 32L * 1024 * 1024;

    /// <summary>How much memory the pictures kept take now.</summary>
    private long bytesInUse;

    /// <summary>How much memory the pictures kept take now, for the usage readout.</summary>
    public long BytesInUse => Interlocked.Read(ref bytesInUse);

    /// <summary>The pictures of the source the Units tab shows; null until one is read.</summary>
    public static UnitPictureLibrary? Current { get; set; }

    /// <summary>The pictures in memory, by their source and size; null for one the game does not have.</summary>
    private readonly Dictionary<(string Source, int Width), ImageSource?> kept = [];

    /// <summary>The order the kept pictures were last used in, oldest first, so the oldest is the one let go.</summary>
    private readonly LinkedList<(string Source, int Width)> lastUsed = [];

    /// <summary>The pictures asked for and not yet read, so two cards with the same picture read it once.</summary>
    private readonly Dictionary<(string Source, int Width), Asked> reading = [];

    /// <summary>A picture asked for: who waits for it, and for each, whether it still does.</summary>
    private sealed class Asked
    {
        public TaskCompletionSource<ImageSource?> Answer { get; } = new();
        public List<Func<bool>> Waiting { get; } = [];
        public bool IsWanted => Waiting.Exists(still => still());
    }

    /// <summary>
    /// The pictures waiting to be read, newest last. The newest is read first: while a list scrolls fast, the cards
    /// now on screen were asked for last, and those scrolled past can wait.
    /// </summary>
    private readonly List<(string Source, int Width)> waiting = [];

    /// <summary>How many pictures are being read at once, in the background.</summary>
    private int readers;

    /// <summary>At most two pictures are read at once, so reading them never keeps the computer busy.</summary>
    private const int MostReaders = 2;

    /// <summary>Whether pictures are still waiting to be read.</summary>
    internal bool IsBusy => readers > 0 || waiting.Count > 0;

    /// <summary>Whether the game's weapon pictures are shown in their own colours (<see cref="Data.Game.GameTitle.WeaponPicturesInColour"/>).</summary>
    public bool WeaponPicturesInColour { get; init; }

    /// <summary>Whether the game's unit cards show their numbers in boxes (<see cref="Data.Game.GameTitle.CardMarksInBoxes"/>).</summary>
    public bool CardMarksInBoxes { get; init; }

    /// <summary>
    /// A nation's flag's source, such as "GameData:/.../Flags/US.png": a mod's own for a nation it adds or gives a new
    /// flag, else the game's; null when neither has one.
    /// </summary>
    public string? FlagSourceOf(string nation) => modFlags.GetValueOrDefault(nation) ?? flagSources.GetValueOrDefault(nation)
        // Steel Division 2's German divisions, whose nation its units name otherwise
        ?? (nation == SteelDivisionDivisions.GermanDivisions ? FlagSourceOf(SteelDivisionDivisions.GermanUnits) : null);

    /// <summary>The flags the mods shown give their nations, by nation code.</summary>
    private IReadOnlyDictionary<string, string> modFlags = new Dictionary<string, string>();

    /// <summary>
    /// The pictures and flags the mods shown bring (<see cref="ModPictureSources"/>). The pictures not found before
    /// are looked for again, as a mod may have them. True when they differ from those used before.
    /// </summary>
    public bool UseModPictures(ModPictureSources mods)
    {
        if (mods.SameAs(modPictures) && !modPictures.FindsOneMissed()) return false;
        // a picture a mod now finds in another file (a nation's flag chosen again) is read again
        foreach (var key in kept.Keys.Where(key => key.Item1.StartsWith("GameData:/", StringComparison.OrdinalIgnoreCase)
                     && !mods.HasSameFileFor(key.Item1["GameData:/".Length..], modPictures)).ToList())
        {
            kept.Remove(key);
            lastUsed.Remove(key);
        }
        modPictures = mods;
        modFlags = mods.Flags;
        store.ModPictures = mods.FileFor;
        foreach (var key in kept.Where(pair => pair.Value is null).Select(pair => pair.Key).ToList())
        {
            kept.Remove(key);
            lastUsed.Remove(key);
        }
        return true;
    }

    private ModPictureSources modPictures = ModPictureSources.None;

    /// <summary>A picture already in memory, so it can be drawn at once; false when it must be read first.</summary>
    public bool TryGetKept(string source, double width, out ImageSource? picture)
    {
        var key = (source, SizeFor(width));
        if (!kept.TryGetValue(key, out picture)) return false;
        MarkUsed(key);
        return true;
    }

    /// <summary>
    /// A picture, for drawing <paramref name="width"/> pixels wide: from memory, else read in the background. Null
    /// when the game has no such picture, or it cannot be read.
    /// </summary>
    /// <param name="source">The picture's path in the game.</param>
    /// <param name="width">How wide it is drawn.</param>
    /// <param name="isWanted">
    /// Whether it is still wanted when its turn comes; always when null. Tuned for speed: a card scrolled past shows
    /// another unit by then, and reading some thousand pictures nobody sees kept the computer busy, and .NET cleaning
    /// up, long after the scroll. Keep it that way when tidying.
    /// </param>
    public async Task<ImageSource?> GetAsync(string source, double width, Func<bool>? isWanted = null)
    {
        var key = (source, SizeFor(width));
        if (kept.TryGetValue(key, out ImageSource? picture))
        {
            MarkUsed(key);
            return picture;
        }
        if (reading.TryGetValue(key, out Asked? asked))
        {
            // asked for again: it moves to the front of the queue
            if (waiting.Remove(key)) waiting.Add(key);
        }
        else
        {
            asked = new Asked();
            reading[key] = asked;
            waiting.Add(key);
        }
        asked.Waiting.Add(isWanted ?? (() => true));
        if (readers < MostReaders && waiting.Count > 0) ReadWaiting();
        return await asked.Answer.Task;
    }

    /// <summary>Reads the waiting pictures, newest first, until none are left; runs on the screen's thread between reads.</summary>
    private async void ReadWaiting()
    {
        readers++;
        int takenOutBefore = store.PicturesTakenOut;
        while (waiting.Count > 0)
        {
            (string Source, int Width) key = waiting[^1];
            waiting.RemoveAt(waiting.Count - 1);
            if (reading.TryGetValue(key, out Asked? asked) && !asked.IsWanted)
            {
                reading.Remove(key);
                asked.Answer.SetResult(null);
                continue;
            }
            ImageSource? picture = await Task.Run(() => Read(key.Source, key.Width));
            Keep(key, picture);
            if (reading.Remove(key, out asked)) asked.Answer.SetResult(picture);
        }
        readers--;
        // taking pictures out of the game's textures leaves large blocks of memory behind; once the last reader is
        // done, the textures are let go of and the memory given back, rather than left for .NET, which can let them
        // pile up to gigabytes
        if (readers == 0 && store.PicturesTakenOut != takenOutBefore)
        {
            store.LetGoOfGameTextures();
            Memory.GiveBackOnceIdle();
        }
    }

    /// <summary>
    /// Takes the picture out of the game when needed, and makes it as wide as it is drawn, or its own width when that is
    /// smaller. Runs in the background, so
    /// the picture is frozen, to be drawn on the screen's thread.
    /// </summary>
    private ImageSource? Read(string source, int width)
    {
        try
        {
            // a card picture of the user's own, for a unit the mod adds, is a file on this computer: where the mod's
            // folder keeps it now when it was moved there after the unit was made (the path saved is where it was kept
            // first), as a division's emblem is found. Read only at the old path, the picture showed until the move and
            // was gone from then on: a division's cards, asking at another size, drew no picture.
            string? file = Path.IsPathFullyQualified(source)
                ? (File.Exists(source) ? source : ModFolders.FindPicture(source))
                : store.FileFor(source);
            if (file is null) return null;
            byte[] bytes = File.ReadAllBytes(file);
            // never made wider than the file itself: stretched here and again on screen, it would blur twice
            int ownWidth = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            var picture = new BitmapImage();
            picture.BeginInit();
            // read now, so the file is not kept open
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(bytes);
            if (width < ownWidth) picture.DecodePixelWidth = width;
            picture.EndInit();
            // a picture read from a stream keeps the whole file as well as its pixels; a copy of the pixels alone is kept
            var pixels = new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
            int stride = pixels.PixelWidth * 4;
            // a borrowed buffer, which the picture made copies: a new one for each was a large block left behind
            byte[] copied = System.Buffers.ArrayPool<byte>.Shared.Rent(stride * pixels.PixelHeight);
            try
            {
                pixels.CopyPixels(copied, stride, 0);
                BitmapSource kept = BitmapSource.Create(pixels.PixelWidth, pixels.PixelHeight, picture.DpiX, picture.DpiY, PixelFormats.Pbgra32, null, copied, stride);
                kept.Freeze();
                return kept;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(copied);
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            // a picture that cannot be read is drawn as its outline, like one the game does not have
            return null;
        }
    }

    /// <summary>Keeps a picture, letting go of the ones used longest ago while those kept take more than <see cref="BytesKept"/>.</summary>
    private void Keep((string, int) key, ImageSource? picture)
    {
        if (kept.ContainsKey(key)) return;
        kept[key] = picture;
        lastUsed.AddLast(key);
        bytesInUse += BytesOf(picture);
        while (bytesInUse > BytesKept && lastUsed.Count > 1)
        {
            (string, int) oldest = lastUsed.First!.Value;
            lastUsed.RemoveFirst();
            bytesInUse -= BytesOf(kept[oldest]);
            kept.Remove(oldest);
        }
    }

    /// <summary>The memory a picture takes: 4 bytes a pixel; none for a picture the game does not have.</summary>
    private static long BytesOf(ImageSource? picture) => picture is BitmapSource bitmap ? 4L * bitmap.PixelWidth * bitmap.PixelHeight : 0;

    private void MarkUsed((string, int) key)
    {
        lastUsed.Remove(key);
        lastUsed.AddLast(key);
    }

    /// <summary>
    /// The width a picture is made at: the next of a few sizes up from the width it is drawn at on this screen, so a
    /// card that is a little wider or narrower uses the picture already made.
    /// </summary>
    internal static int SizeFor(double width)
    {
        double onScreen = width * ScreenScale;
        foreach (int size in new[] { 48, 96, 160, 256, 384 })
            if (onScreen <= size) return size;
        return 512;
    }

    /// <summary>How many screen pixels Windows draws for each of the app's pixels (1.5 at 150% scaling).</summary>
    private static double ScreenScale =>
        System.Windows.Application.Current?.MainWindow is { } window ? VisualTreeHelper.GetDpi(window).DpiScaleX : 1;
}
