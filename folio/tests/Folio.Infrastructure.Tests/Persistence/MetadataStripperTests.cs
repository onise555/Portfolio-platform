using System.Text;
using Folio.Infrastructure.Media;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The EXIF stripper, tested on files this code builds byte by byte.
///
/// <para>Constructed rather than checked in as fixtures so the test says out loud what a file
/// with GPS in it actually looks like - and so the assertion "the coordinates are gone" can
/// point at the exact bytes that used to hold them.</para>
///
/// <para>Both directions matter. Removing the metadata is easy; removing it and leaving a file
/// that still decodes is the part that breaks, and a test that only searched for the absence of
/// a string would pass just as happily on a file the stripper had destroyed.</para>
/// </summary>
public static class MetadataStripperTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static void Run()
    {
        Check.Section("EXIF / JPEG");

        var jpeg = BuildJpegWithExif();
        var cleanedJpeg = MetadataStripper.Strip(jpeg, ".jpg");

        Check.True(Contains(jpeg, "GPSLatitude"), "the fixture really carries GPS data to begin with");
        Check.True(!Contains(cleanedJpeg, "GPSLatitude"),
            "the GPS block is gone after stripping");
        Check.True(!Contains(cleanedJpeg, "Secret comment"),
            "and so is the free-text comment");

        // The parts that make it a picture, and the parts that make it look right.
        Check.True(cleanedJpeg.Length >= 4 && cleanedJpeg[0] == 0xFF && cleanedJpeg[1] == 0xD8,
            "the result is still a JPEG");
        Check.True(Contains(cleanedJpeg, "JFIF"),
            "the JFIF header is kept - it describes the format, not the photographer");
        Check.True(Contains(cleanedJpeg, "ICC_PROFILE"),
            "and so is the colour profile, because dropping it visibly shifts the colours");
        Check.True(cleanedJpeg[^2] == 0xFF && cleanedJpeg[^1] == 0xD9,
            "the end-of-image marker survives, so a decoder sees a complete file");
        Check.True(Contains(cleanedJpeg, "IMAGEDATA"),
            "the scan data after SOS is copied through untouched");
        Check.True(cleanedJpeg.Length < jpeg.Length, "and the file got smaller, not larger");

        Check.Section("EXIF / PNG");

        var png = BuildPngWithText();
        var cleanedPng = MetadataStripper.Strip(png, ".png");

        Check.True(Contains(png, "Camera serial"), "the PNG fixture carries a text chunk");
        Check.True(!Contains(cleanedPng, "Camera serial"), "which is gone after stripping");
        Check.True(!Contains(cleanedPng, "eXIf"), "along with the eXIf chunk");

        Check.True(cleanedPng.Length >= 8 && cleanedPng.AsSpan(0, 8).SequenceEqual(PngSignature),
            "the PNG signature survives");
        Check.True(Contains(cleanedPng, "IHDR") && Contains(cleanedPng, "IDAT") && Contains(cleanedPng, "IEND"),
            "and the header, data and end chunks are all still there");
        Check.True(Contains(cleanedPng, "sRGB"),
            "the colour chunk is kept, for the same reason as the JPEG profile");

        Check.Section("EXIF / WebP");

        var webp = BuildWebpWithExif();
        var cleanedWebp = MetadataStripper.Strip(webp, ".webp");

        Check.True(Contains(webp, "GPS here"), "the WebP fixture carries an EXIF chunk");
        Check.True(!Contains(cleanedWebp, "GPS here"), "which is gone after stripping");

        Check.True(Encoding.ASCII.GetString(cleanedWebp, 0, 4) == "RIFF"
                   && Encoding.ASCII.GetString(cleanedWebp, 8, 4) == "WEBP",
            "the container is still a WebP");

        // The RIFF length is a real field a reader trusts. Leaving it stale would describe a
        // file longer than the one that exists.
        var declared = BitConverter.ToInt32(cleanedWebp, 4);
        Check.True(declared == cleanedWebp.Length - 8,
            $"and its declared length matches the bytes that follow ({declared} vs {cleanedWebp.Length - 8})");

        var flags = FindVp8xFlags(cleanedWebp);
        Check.True(flags is not null && (flags.Value & 0b0000_1100) == 0,
            "the VP8X flags no longer announce metadata that is no longer there");

        Check.Section("EXIF / what it must not touch");

        // An MP4 is passed through: this code does not understand the atom layout, and a
        // half-understood rewrite is worse than an untouched file.
        var mp4 = Encoding.ASCII.GetBytes("....ftypisom....moovdata");
        Check.True(MetadataStripper.Strip(mp4, ".mp4").SequenceEqual(mp4),
            "an unhandled format is returned byte for byte");

        // Malformed input must not throw: the upload path validates afterwards either way.
        var truncated = new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0x00 };
        Check.True(MetadataStripper.Strip(truncated, ".jpg") is not null,
            "a truncated JPEG is handled without throwing");

        var notAnImage = Encoding.ASCII.GetBytes("this is not an image at all");
        Check.True(MetadataStripper.Strip(notAnImage, ".png").SequenceEqual(notAnImage),
            "and something that is not a PNG at all is left alone");

        Check.True(MetadataStripper.Strip([], ".jpg").Length == 0, "an empty file is handled");
    }

    private static bool Contains(byte[] haystack, string needle)
    {
        var probe = Encoding.ASCII.GetBytes(needle);

        for (var i = 0; i + probe.Length <= haystack.Length; i++)
            if (haystack.AsSpan(i, probe.Length).SequenceEqual(probe))
                return true;

        return false;
    }

    private static byte? FindVp8xFlags(byte[] webp)
    {
        for (var i = 12; i + 8 <= webp.Length; i++)
            if (Encoding.ASCII.GetString(webp, i, 4) == "VP8X" && i + 8 < webp.Length)
                return webp[i + 8];

        return null;
    }

    /// <summary>
    /// SOI, JFIF, an EXIF APP1 carrying GPS, an ICC profile, a comment, then SOS and scan data.
    /// </summary>
    private static byte[] BuildJpegWithExif()
    {
        var jpeg = new List<byte> { 0xFF, 0xD8 };

        jpeg.AddRange(Segment(0xE0, Encoding.ASCII.GetBytes("JFIF\0\u0001\u0002\0\0\u0001\0\u0001\0\0")));
        jpeg.AddRange(Segment(0xE1, Encoding.ASCII.GetBytes("Exif\0\0GPSLatitude 41.7151 GPSLongitude 44.8271")));
        jpeg.AddRange(Segment(0xE2, Encoding.ASCII.GetBytes("ICC_PROFILE\0 colour data")));
        jpeg.AddRange(Segment(0xED, Encoding.ASCII.GetBytes("Photoshop 3.0 IPTC author")));
        jpeg.AddRange(Segment(0xFE, Encoding.ASCII.GetBytes("Secret comment")));
        jpeg.AddRange(Segment(0xDB, [0x00, 0x01, 0x02]));           // quantisation table, kept

        jpeg.AddRange(Segment(0xDA, [0x01, 0x01, 0x00]));           // start of scan
        jpeg.AddRange(Encoding.ASCII.GetBytes("IMAGEDATA"));
        jpeg.AddRange([0xFF, 0xD9]);

        return jpeg.ToArray();
    }

    private static byte[] Segment(byte marker, byte[] payload)
    {
        var length = payload.Length + 2;
        var segment = new List<byte> { 0xFF, marker, (byte)(length >> 8), (byte)(length & 0xFF) };
        segment.AddRange(payload);
        return segment.ToArray();
    }

    private static byte[] BuildPngWithText()
    {
        var png = new List<byte>();
        png.AddRange(PngSignature);

        png.AddRange(Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0]));
        png.AddRange(Chunk("sRGB", [0]));
        png.AddRange(Chunk("tEXt", Encoding.ASCII.GetBytes("Model\0Camera serial 12345")));
        png.AddRange(Chunk("eXIf", Encoding.ASCII.GetBytes("II*\0 gps bytes")));
        png.AddRange(Chunk("tIME", [7, 0xEA, 9, 1, 12, 0, 0]));
        png.AddRange(Chunk("IDAT", [0x78, 0x9C, 0x63, 0x00]));
        png.AddRange(Chunk("IEND", []));

        return png.ToArray();
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new List<byte>
        {
            (byte)(data.Length >> 24), (byte)(data.Length >> 16),
            (byte)(data.Length >> 8), (byte)data.Length,
        };

        chunk.AddRange(Encoding.ASCII.GetBytes(type));
        chunk.AddRange(data);
        chunk.AddRange([0, 0, 0, 0]);   // CRC: not verified by the stripper, which never re-encodes

        return chunk.ToArray();
    }

    private static byte[] BuildWebpWithExif()
    {
        var body = new List<byte>();

        // VP8X with the EXIF and XMP feature bits set, which the stripper must clear.
        body.AddRange(RiffChunk("VP8X", [0b0000_1100, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
        body.AddRange(RiffChunk("VP8 ", [0x01, 0x02, 0x03, 0x04]));
        body.AddRange(RiffChunk("EXIF", Encoding.ASCII.GetBytes("GPS here")));
        body.AddRange(RiffChunk("XMP ", Encoding.ASCII.GetBytes("<x:xmpmeta/>")));

        var webp = new List<byte>();
        webp.AddRange("RIFF"u8.ToArray());
        webp.AddRange(BitConverter.GetBytes(body.Count + 4));
        webp.AddRange("WEBP"u8.ToArray());
        webp.AddRange(body);

        return webp.ToArray();
    }

    private static byte[] RiffChunk(string fourcc, byte[] data)
    {
        var chunk = new List<byte>();
        chunk.AddRange(Encoding.ASCII.GetBytes(fourcc));
        chunk.AddRange(BitConverter.GetBytes(data.Length));
        chunk.AddRange(data);

        if (data.Length % 2 == 1) chunk.Add(0);   // padded to an even length

        return chunk.ToArray();
    }
}
