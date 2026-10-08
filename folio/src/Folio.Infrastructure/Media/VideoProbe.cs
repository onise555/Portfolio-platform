using System.Buffers.Binary;
using System.Text;

namespace Folio.Infrastructure.Media;

/// <summary>What a video file says about itself: how long it runs, and its frame size.</summary>
public sealed record VideoFacts(int? DurationMs, int? Width, int? Height);

/// <summary>
/// Reads a video's running time and frame size from the file's own structure - no ffmpeg, no
/// decoder, nothing but the bytes already in memory for the magic-number check.
///
/// <para>Two containers. MP4 and MOV are ISO base media files: a tree of boxes, each a 32-bit
/// size and a four-letter type. The running time is in <c>moov/mvhd</c> as a duration over a
/// timescale; the frame size is in the first <c>moov/trak/tkhd</c> with a non-zero width, as
/// 16.16 fixed point (an audio track's is zero). WebM is EBML: variable-length ids and sizes, the
/// duration in <c>Segment/Info/Duration</c> as a float counted in <c>TimecodeScale</c>
/// nanoseconds (a million by default), the size in <c>Segment/Tracks/TrackEntry/Video</c>.</para>
///
/// <para>Defensive throughout: a malformed box answers null rather than throwing, every size is
/// checked against what is left, and a walk stops at the end of its parent. A file that says
/// nothing readable returns no duration, and the upload says so in its own words.</para>
/// </summary>
public static class VideoProbe
{
    public static VideoFacts? Read(byte[] bytes, string extension) => extension switch
    {
        ".mp4" or ".mov" => ReadIso(bytes),
        ".webm" => ReadWebM(bytes),
        _ => null,
    };

    // ---- ISO base media (MP4, MOV) ----

    private static VideoFacts? ReadIso(byte[] bytes)
    {
        var moov = Find(bytes, 0, bytes.Length, "moov");
        if (moov is not { } movie) return null;

        int? duration = null;
        if (Find(bytes, movie.Start, movie.End, "mvhd") is { } header)
            duration = MovieDuration(bytes, header.Start, header.End);

        int? width = null, height = null;
        foreach (var track in Boxes(bytes, movie.Start, movie.End).Where(b => b.Type == "trak"))
        {
            if (Find(bytes, track.Start, track.End, "tkhd") is not { } tkhd) continue;
            if (TrackSize(bytes, tkhd.Start, tkhd.End) is { } size && size.Width > 0 && size.Height > 0)
            {
                (width, height) = (size.Width, size.Height);
                break;
            }
        }

        return new VideoFacts(duration, width, height);
    }

    private readonly record struct Box(string Type, int Start, int End);

    /// <summary>The boxes directly inside [start, end): start is where a box's payload begins.</summary>
    private static IEnumerable<Box> Boxes(byte[] bytes, int start, int end)
    {
        var at = start;
        while (at + 8 <= end)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at, 4));
            var type = Encoding.ASCII.GetString(bytes, at + 4, 4);
            var header = 8;

            if (size == 1)
            {
                if (at + 16 > end) yield break;
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(at + 8, 8));
                header = 16;
            }
            else if (size == 0)
            {
                size = end - at;
            }

            if (size < header || at + size > end) yield break;

            yield return new Box(type, at + header, (int)(at + size));
            at += (int)size;
        }
    }

    private static Box? Find(byte[] bytes, int start, int end, string type)
    {
        foreach (var box in Boxes(bytes, start, end))
            if (box.Type == type) return box;
        return null;
    }

    private static int? MovieDuration(byte[] bytes, int start, int end)
    {
        if (start + 4 > end) return null;
        var version = bytes[start];

        // version 0: creation(4) modification(4) timescale(4) duration(4)
        // version 1: creation(8) modification(8) timescale(4) duration(8)
        var timescaleAt = start + 4 + (version == 1 ? 16 : 8);
        var durationAt = timescaleAt + 4;
        var durationSize = version == 1 ? 8 : 4;
        if (durationAt + durationSize > end) return null;

        var timescale = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(timescaleAt, 4));
        var units = version == 1
            ? BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(durationAt, 8))
            : BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(durationAt, 4));

        // All ones means "unknown", which is what a fragmented file writes before its fragments.
        if (timescale == 0 || units == 0 || units == uint.MaxValue || units == ulong.MaxValue) return null;

        var ms = (double)units * 1000 / timescale;
        return ms is > 0 and < int.MaxValue ? (int)Math.Round(ms) : null;
    }

    private static (int Width, int Height)? TrackSize(byte[] bytes, int start, int end)
    {
        if (start + 4 > end) return null;
        var version = bytes[start];

        // After version and flags: v0 creation(4) modification(4) track(4) reserved(4) duration(4),
        // v1 the same with 8-byte times and duration; then reserved(8) layer(2) group(2) volume(2)
        // reserved(2) matrix(36), and width and height as 16.16 fixed point.
        var widthAt = start + 4 + (version == 1 ? 32 : 20) + 8 + 2 + 2 + 2 + 2 + 36;
        if (widthAt + 8 > end) return null;

        var width = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(widthAt, 4)) >> 16);
        var height = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(widthAt + 4, 4)) >> 16);
        return (width, height);
    }

    // ---- WebM (EBML) ----

    private const uint EbmlHeader = 0x1A45DFA3;
    private const uint DocType = 0x4282;
    private const uint Segment = 0x18538067;
    private const uint Info = 0x1549A966;
    private const uint TimecodeScale = 0x2AD7B1;
    private const uint Duration = 0x4489;
    private const uint Tracks = 0x1654AE6B;
    private const uint TrackEntry = 0xAE;
    private const uint Video = 0xE0;
    private const uint PixelWidth = 0xB0;
    private const uint PixelHeight = 0xBA;

    private readonly record struct Element(uint Id, int Start, int End);

    private static VideoFacts? ReadWebM(byte[] bytes)
    {
        var top = Elements(bytes, 0, bytes.Length).ToList();

        // Matroska shares the magic number; only a file whose DocType says webm is one.
        var header = top.FirstOrDefault(e => e.Id == EbmlHeader);
        if (header.End == 0) return null;
        var docType = Elements(bytes, header.Start, header.End).FirstOrDefault(e => e.Id == DocType);
        if (docType.End == 0 || Encoding.ASCII.GetString(bytes, docType.Start, docType.End - docType.Start).TrimEnd('\0') != "webm")
            return null;

        var segment = top.FirstOrDefault(e => e.Id == Segment);
        if (segment.End == 0) return null;

        int? duration = null;
        int? width = null, height = null;

        foreach (var child in Elements(bytes, segment.Start, segment.End))
        {
            if (child.Id == Info)
            {
                double scale = 1_000_000;
                double? units = null;

                foreach (var field in Elements(bytes, child.Start, child.End))
                {
                    if (field.Id == TimecodeScale) scale = Unsigned(bytes, field);
                    else if (field.Id == Duration) units = Float(bytes, field);
                }

                if (units is { } u && u > 0 && scale > 0)
                {
                    var ms = u * scale / 1_000_000;
                    if (ms is > 0 and < int.MaxValue) duration = (int)Math.Round(ms);
                }
            }
            else if (child.Id == Tracks && width is null)
            {
                foreach (var entry in Elements(bytes, child.Start, child.End).Where(e => e.Id == TrackEntry))
                {
                    var video = Elements(bytes, entry.Start, entry.End).FirstOrDefault(e => e.Id == Video);
                    if (video.End == 0) continue;

                    foreach (var field in Elements(bytes, video.Start, video.End))
                    {
                        if (field.Id == PixelWidth) width = (int)Unsigned(bytes, field);
                        else if (field.Id == PixelHeight) height = (int)Unsigned(bytes, field);
                    }

                    if (width > 0 && height > 0) break;
                }
            }
        }

        return new VideoFacts(duration, width > 0 ? width : null, height > 0 ? height : null);
    }

    private static IEnumerable<Element> Elements(byte[] bytes, int start, int end)
    {
        var at = start;
        while (at < end)
        {
            if (!VarInt(bytes, at, end, keepMarker: true, out var id, out var idLength)) yield break;
            if (!VarInt(bytes, at + idLength, end, keepMarker: false, out var size, out var sizeLength, out var unknown))
                yield break;

            var payload = at + idLength + sizeLength;
            var stop = unknown ? end : payload + (long)size;
            if (stop > end) stop = end;
            if (payload > end) yield break;

            yield return new Element((uint)id, payload, (int)stop);
            at = (int)stop;
        }
    }

    private static bool VarInt(byte[] bytes, int at, int end, bool keepMarker, out ulong value, out int length) =>
        VarInt(bytes, at, end, keepMarker, out value, out length, out _);

    /// <summary>An EBML variable-length integer: the count of leading zero bits is its extra length.</summary>
    private static bool VarInt(byte[] bytes, int at, int end, bool keepMarker, out ulong value, out int length, out bool unknown)
    {
        value = 0;
        length = 0;
        unknown = false;
        if (at >= end) return false;

        var first = bytes[at];
        if (first == 0) return false;

        length = System.Numerics.BitOperations.LeadingZeroCount((uint)first) - 24 + 1;
        if (length > 8 || at + length > end) return false;

        var allOnes = true;
        value = keepMarker ? first : (ulong)(first & (0xFF >> length));
        if (!keepMarker && value != (ulong)(0xFF >> length)) allOnes = false;

        for (var i = 1; i < length; i++)
        {
            value = (value << 8) | bytes[at + i];
            if (bytes[at + i] != 0xFF) allOnes = false;
        }

        unknown = !keepMarker && allOnes;
        return true;
    }

    private static double Unsigned(byte[] bytes, Element e)
    {
        ulong value = 0;
        for (var i = e.Start; i < e.End && i < e.Start + 8; i++) value = (value << 8) | bytes[i];
        return value;
    }

    private static double? Float(byte[] bytes, Element e) => (e.End - e.Start) switch
    {
        4 => BinaryPrimitives.ReadSingleBigEndian(bytes.AsSpan(e.Start, 4)),
        8 => BinaryPrimitives.ReadDoubleBigEndian(bytes.AsSpan(e.Start, 8)),
        _ => null,
    };
}
