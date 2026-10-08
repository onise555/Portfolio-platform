using System.Buffers.Binary;
using System.Text;

namespace Folio.TestKit;

/// <summary>
/// Tiny video files built byte by byte: the container structure a probe reads and nothing else -
/// no frames. A real clip would be megabytes in the repository to prove what forty bytes of
/// header prove, and a fixture made here says exactly which fields the test depends on.
/// </summary>
public static class VideoFixtures
{
    /// <summary>An MP4 (or, with <paramref name="quickTime"/>, a MOV) that runs <paramref name="durationMs"/>.</summary>
    public static byte[] Mp4(int durationMs, int width, int height, bool quickTime = false, bool version1 = false,
        bool withMoov = true)
    {
        var ftyp = Box("ftyp", Ascii(quickTime ? "qt  " : "isom"), U32(512), Ascii(quickTime ? "qt  " : "isommp41"));
        if (!withMoov) return Concat(ftyp, Box("mdat", new byte[16]));

        const uint timescale = 600;
        var units = (ulong)durationMs * timescale / 1000;

        var mvhd = version1
            ? Box("mvhd", new byte[] { 1, 0, 0, 0 }, new byte[16], U32(timescale), U64(units), new byte[80])
            : Box("mvhd", new byte[] { 0, 0, 0, 0 }, new byte[8], U32(timescale), U32((uint)units), new byte[80]);

        // An audio track first, whose width is zero, so the probe has to keep looking.
        var audio = Box("trak", Tkhd(0, 0));
        var video = Box("trak", Tkhd(width, height));

        return Concat(ftyp, Box("moov", mvhd, audio, video), Box("mdat", new byte[16]));
    }

    /// <summary>A WebM whose Info says it runs <paramref name="durationMs"/> and whose track is that big.</summary>
    public static byte[] WebM(int durationMs, int width, int height, string docType = "webm")
    {
        var header = Ebml(0x1A45DFA3, Ebml(0x4282, Ascii(docType)));
        var info = Ebml(0x1549A966,
            Ebml(0x2AD7B1, UIntBytes(1_000_000)),
            Ebml(0x4489, F64(durationMs)));
        var tracks = Ebml(0x1654AE6B,
            Ebml(0xAE, Ebml(0xE0, Ebml(0xB0, UIntBytes((ulong)width)), Ebml(0xBA, UIntBytes((ulong)height)))));
        var segment = Ebml(0x18538067, info, tracks);
        return Concat(header, segment);
    }

    private static byte[] Tkhd(int width, int height) =>
        Box("tkhd", new byte[] { 0, 0, 0, 3 }, new byte[20], new byte[8], new byte[8], new byte[36],
            U32((uint)width << 16), U32((uint)height << 16));

    private static byte[] Box(string type, params byte[][] parts)
    {
        var body = Concat(parts);
        return Concat(U32((uint)(body.Length + 8)), Ascii(type), body);
    }

    private static byte[] Ebml(uint id, params byte[][] parts)
    {
        var body = Concat(parts);
        var idBytes = id switch
        {
            <= 0xFF => new[] { (byte)id },
            <= 0xFFFF => new[] { (byte)(id >> 8), (byte)id },
            <= 0xFFFFFF => new[] { (byte)(id >> 16), (byte)(id >> 8), (byte)id },
            _ => new[] { (byte)(id >> 24), (byte)(id >> 16), (byte)(id >> 8), (byte)id },
        };

        // An 8-byte size: the marker bit in the first byte, the length in the rest.
        var size = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(size, (ulong)body.Length);
        size[0] = 0x01;
        return Concat(idBytes, size, body);
    }

    private static byte[] UIntBytes(ulong value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] F64(double value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return bytes;
    }

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] U64(ulong value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
}
