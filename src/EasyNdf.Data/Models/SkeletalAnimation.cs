using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace EasyNdf.Data.Models;

/// <summary>
/// One of WARNO's soldier animations (a .baf file in the archives, such as
/// AllPlatforms/Animation/Assets/3D/Units/Common/Animations/Anims_Soldats/Rifleman_Idle.baf): each bone of the soldiers'
/// skeleton moved over the animation's time, by its name, as the models name their bones ("bip01 l forearm").
/// </summary>
/// <remarks>
/// The layout, worked out by reading the files (nothing about it is published): a header (4 bytes, then the frame
/// count and the bone count, 2 bytes each, then where the skeleton starts, the tracks' size and where each bone's track
/// starts, counted from byte 24); a track per bone: its counts of place, scale and turn keys, then the keys, each its
/// time (0 to 1 over the animation) and three numbers (a turn's x, y and z, its w made up to a unit quaternion); then the
/// skeleton: its bone count, the length of each name, the bones' matrices and parents, and the names one after the other.
/// The model's units, played at 30 frames a second.
/// </remarks>
public sealed class SkeletalAnimation
{
    /// <summary>A bone's keys: where it is, how it is scaled and turned, in its parent's space, over the animation's time.</summary>
    private sealed record Track(Key[] Places, Key[] Scales, Key[] Turns);

    private readonly record struct Key(float Time, Vector3 Value);

    private readonly Dictionary<string, Track> tracks;

    /// <summary>How long it plays once, in seconds.</summary>
    public double Seconds { get; }

    private SkeletalAnimation(Dictionary<string, Track> tracks, double seconds)
    {
        this.tracks = tracks;
        Seconds = seconds;
    }

    /// <summary>The frames a second the game plays its animations at.</summary>
    public const double FramesASecond = 30;

    /// <summary>Whether it moves a bone of that name.</summary>
    public bool Moves(string bone) => tracks.ContainsKey(bone);

    /// <summary>
    /// Where a bone is, in its parent's space, at a time into the animation (round again past its end); null for a bone
    /// it does not move. Places and scales between keys are blended, turns turned between.
    /// </summary>
    public Matrix4x4? LocalAt(string bone, double seconds)
    {
        if (!tracks.TryGetValue(bone, out Track? track)) return null;
        float time = Seconds > 0 ? (float)(seconds / Seconds % 1) : 0;
        if (time < 0) time += 1;
        Vector3 place = Blend(track.Places, time, Vector3.Zero), scale = Blend(track.Scales, time, Vector3.One);
        Quaternion turn = Turn(track.Turns, time);
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(place);
    }

    private static (int Before, float Share) Between(Key[] keys, float time)
    {
        int after = 0;
        while (after < keys.Length && keys[after].Time < time) after++;
        if (after == 0) return (0, 0);
        if (after >= keys.Length) return (keys.Length - 1, 0);
        float span = keys[after].Time - keys[after - 1].Time;
        return (after - 1, span > 0 ? (time - keys[after - 1].Time) / span : 0);
    }

    private static Vector3 Blend(Key[] keys, float time, Vector3 none)
    {
        if (keys.Length == 0) return none;
        (int before, float share) = Between(keys, time);
        return share == 0 || before + 1 >= keys.Length ? keys[before].Value : Vector3.Lerp(keys[before].Value, keys[before + 1].Value, share);
    }

    private static Quaternion Turn(Key[] keys, float time)
    {
        if (keys.Length == 0) return Quaternion.Identity;
        (int before, float share) = Between(keys, time);
        Quaternion first = QuaternionOf(keys[before].Value);
        return share == 0 || before + 1 >= keys.Length ? first : Quaternion.Slerp(first, QuaternionOf(keys[before + 1].Value), share);
    }

    /// <summary>A turn kept as its x, y and z, its w the rest of a unit quaternion.</summary>
    private static Quaternion QuaternionOf(Vector3 xyz) => new(xyz, MathF.Sqrt(MathF.Max(0, 1 - xyz.LengthSquared())));

    /// <summary>Reads an animation file; null when it is not one this reads.</summary>
    public static SkeletalAnimation? Read(byte[] data)
    {
        if (data.Length < 24) return null;
        // Steel Division 2's (version 15): the time it plays first, then the counts, and where its tracks and skeleton are
        if (BinaryPrimitives.ReadUInt32LittleEndian(data) == SteelDivisionVersion)
        {
            if (data.Length < 28) return null;
            float seconds = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(4));
            int framesGiven = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
            return Read(data, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10)), (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)),
                (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16)), seconds > 0 ? seconds : Math.Max(1, framesGiven) / FramesASecond, steelDivision: true);
        }
        int frames = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        return Read(data, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6)), 24, (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)), Math.Max(1, frames) / FramesASecond);
    }

    /// <summary>Steel Division 2's animations' version, their first four bytes.</summary>
    private const uint SteelDivisionVersion = 15;

    /// <summary>A Steel Division 2 key's time at the animation's end.</summary>
    private const uint SteelDivisionEnd = 0x7FFFFF;

    /// <summary>The tracks and skeleton of an animation, once its header is read.</summary>
    /// <param name="bones">How many bones it moves.</param>
    /// <param name="table">Where the list of where each bone's track starts is, which those places count from.</param>
    /// <param name="skeleton">Where the skeleton starts.</param>
    /// <param name="seconds">How long it plays once.</param>
    /// <param name="steelDivision">
    /// Whether it is Steel Division 2's: each key's time is a whole number, 0x7FFFFF the end; its turns take 12 bytes,
    /// the time then the turn's x, y and z packed into 16, 11 and 11 bits (0 is -1, the most +1); its tracks' bones are
    /// in a map in the skeleton, where the skeleton's fifth number says.
    /// </param>
    private static SkeletalAnimation? Read(byte[] data, int bones, int table, int skeleton, double seconds, bool steelDivision = false)
    {
        try
        {
            ReadOnlySpan<byte> bytes = data;
            if (bones <= 0 || skeleton <= 0 || skeleton + 36 + bones * 2 > bytes.Length) return null;
            // the skeleton's names: their lengths after its head, the names together at the file's end (Steel Division
            // 2's padded with zeros after them)
            int[] lengths = new int[bones];
            for (int i = 0; i < bones; i++) lengths[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(skeleton + 36 + i * 2)..]);
            int end = bytes.Length;
            while (end > skeleton && bytes[end - 1] == 0) end--;
            int namesAt = end - lengths.Sum();
            if (namesAt < skeleton) return null;
            var names = new string[bones];
            for (int i = 0, at = namesAt; i < bones; at += lengths[i], i++) names[i] = Encoding.ASCII.GetString(bytes.Slice(at, lengths[i]));
            var tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
            for (int i = 0; i < bones; i++)
            {
                int at = table + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(table + i * 4)..]);
                int places = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]), scales = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]),
                    turns = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 8)..]);
                at += 12;
                int turnSize = steelDivision ? 12 : 16;
                if (places < 0 || scales < 0 || turns < 0 || at + (places + scales) * 16 + turns * turnSize > skeleton) return null;
                float Time(int where) => steelDivision ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(where)) / (float)SteelDivisionEnd : Float(data, where);
                Key[] Keys(int count)
                {
                    var keys = new Key[count];
                    for (int k = 0; k < count; k++, at += 16)
                        keys[k] = new Key(Time(at), new Vector3(Float(data, at + 4), Float(data, at + 8), Float(data, at + 12)));
                    return keys;
                }
                Key[] placeKeys = Keys(places), scaleKeys = Keys(scales);
                Key[] turnKeys;
                if (steelDivision)
                {
                    turnKeys = new Key[turns];
                    for (int k = 0; k < turns; k++, at += 12)
                    {
                        ulong packed = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 4));
                        var turn = new Vector3((packed & 0xFFFF) / 65535f * 2 - 1, ((packed >> 16) & 0x7FF) / 2047f * 2 - 1, ((packed >> 27) & 0x7FF) / 2047f * 2 - 1);
                        // a turn the packing left a little over a whole one is brought back to it
                        if (turn.LengthSquared() > 1) turn = Vector3.Normalize(turn);
                        turnKeys[k] = new Key(Time(at), turn);
                    }
                }
                else turnKeys = Keys(turns);
                // Steel Division 2's tracks are not in its bones' order: the skeleton's map gives each track's bone
                int bone = i;
                if (steelDivision)
                {
                    bone = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(skeleton + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(skeleton + 16)..]) + i * 4)..]);
                    if (bone < 0 || bone >= bones) return null;
                }
                tracks.TryAdd(names[bone], new Track(placeKeys, scaleKeys, turnKeys));
            }
            return new SkeletalAnimation(tracks, seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static float Float(byte[] data, int at) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at, 4));
}
