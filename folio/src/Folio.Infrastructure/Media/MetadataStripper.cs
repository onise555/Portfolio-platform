namespace Folio.Infrastructure.Media;

/// <summary>
/// Removes the metadata an image carries about where and how it was taken, before it is stored.
///
/// <para>A phone photograph carries GPS coordinates, a device serial number and a timestamp in
/// its EXIF block. A storyboard panel shot at home and published on a portfolio therefore
/// publishes a home address, and nothing in the visible image says so. The specification lists
/// EXIF stripping as outstanding work; this is it.</para>
///
/// <para>Written by hand rather than pulled from an imaging library because the job is to delete
/// bytes, not to decode pictures: re-encoding through a decoder would change every pixel of a
/// lossy image to solve a problem that is entirely in the headers. Anything unrecognised is
/// returned untouched - a stripper that mangles a file it half-understands is worse than one
/// that admits it does not handle that format.</para>
/// </summary>
public static class MetadataStripper
{
    /// <summary>
    /// The file with its metadata removed, or the same bytes when the format carries none this
    /// understands. Never throws: a malformed file is passed through and rejected later by the
    /// checks that already exist for that.
    /// </summary>
    public static byte[] Strip(byte[] bytes, string extension) => extension switch
    {
        ".jpg" or ".jpeg" => TryStrip(bytes, StripJpeg),
        ".png" => TryStrip(bytes, StripPng),
        ".webp" => TryStrip(bytes, StripWebp),
        _ => bytes,
    };

    private static byte[] TryStrip(byte[] bytes, Func<byte[], byte[]> strip)
    {
        try
        {
            return strip(bytes);
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        {
            // A truncated or lying header. Returning the original is the safe direction: the
            // upload is about to be validated anyway, and a half-rewritten file would be worse
            // than one that kept its metadata.
            return bytes;
        }
    }

    /// <summary>
    /// JPEG is a sequence of marker segments. EXIF lives in APP1, XMP in another APP1, and IPTC
    /// in APP13 - all three are dropped, along with free-text comments.
    ///
    /// <para>APP0 (JFIF) and APP2 (ICC colour profile) are kept: they describe how to display the
    /// image, not who took it, and dropping the profile visibly shifts the colours.</para>
    /// </summary>
    private static byte[] StripJpeg(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8) return bytes;

        var output = new List<byte>(bytes.Length) { 0xFF, 0xD8 };
        var i = 2;

        while (i + 1 < bytes.Length)
        {
            if (bytes[i] != 0xFF) break;

            var marker = bytes[i + 1];

            // Padding between segments is legal and carries nothing.
            if (marker == 0xFF) { i++; continue; }

            // Start of scan: everything after it is compressed image data, copied verbatim.
            if (marker == 0xDA)
            {
                output.AddRange(bytes.AsSpan(i, bytes.Length - i).ToArray());
                return output.ToArray();
            }

            // End of image, or a standalone marker that carries no length.
            if (marker == 0xD9) { output.Add(0xFF); output.Add(0xD9); break; }
            if (marker is 0x01 or >= 0xD0 and <= 0xD7)
            {
                output.Add(0xFF);
                output.Add(marker);
                i += 2;
                continue;
            }

            if (i + 3 >= bytes.Length) break;

            var length = (bytes[i + 2] << 8) | bytes[i + 3];
            if (length < 2 || i + 2 + length > bytes.Length) break;

            var carriesIdentity = marker is 0xE1  // APP1 - EXIF and XMP
                                          or 0xED  // APP13 - Photoshop/IPTC
                                          or 0xEF  // APP15 - assorted vendor blocks
                                          or 0xFE; // COM - free text

            if (!carriesIdentity)
                output.AddRange(bytes.AsSpan(i, 2 + length).ToArray());

            i += 2 + length;
        }

        return output.ToArray();
    }

    /// <summary>
    /// PNG is a chunk stream. The chunks that carry identity are dropped; the ones that describe
    /// colour are kept, for the same reason the JPEG profile is.
    /// </summary>
    private static byte[] StripPng(byte[] bytes)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        if (bytes.Length < 8 || !bytes.AsSpan(0, 8).SequenceEqual(signature)) return bytes;

        string[] drop = ["eXIf", "tEXt", "zTXt", "iTXt", "tIME"];

        var output = new List<byte>(bytes.Length);
        output.AddRange(signature.ToArray());

        var i = 8;

        while (i + 8 <= bytes.Length)
        {
            var length = (bytes[i] << 24) | (bytes[i + 1] << 16) | (bytes[i + 2] << 8) | bytes[i + 3];
            if (length < 0) break;

            var type = System.Text.Encoding.ASCII.GetString(bytes, i + 4, 4);
            var total = 12 + length;   // length + type + data + crc

            if (i + total > bytes.Length) break;

            if (!drop.Contains(type, StringComparer.Ordinal))
                output.AddRange(bytes.AsSpan(i, total).ToArray());

            i += total;

            if (type == "IEND") break;
        }

        return output.ToArray();
    }

    /// <summary>
    /// WebP is a RIFF container. The EXIF and XMP chunks are dropped, the container's own length
    /// is rewritten to match, and the VP8X feature flags that announce those chunks are cleared -
    /// a reader that trusts the flags and then cannot find the chunk is a reader that may reject
    /// the file.
    /// </summary>
    private static byte[] StripWebp(byte[] bytes)
    {
        if (bytes.Length < 12) return bytes;
        if (System.Text.Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF") return bytes;
        if (System.Text.Encoding.ASCII.GetString(bytes, 8, 4) != "WEBP") return bytes;

        var body = new List<byte>(bytes.Length);
        var i = 12;

        while (i + 8 <= bytes.Length)
        {
            var fourcc = System.Text.Encoding.ASCII.GetString(bytes, i, 4);
            var size = BitConverter.ToInt32(bytes, i + 4);
            if (size < 0) break;

            var padded = size + (size & 1);          // chunks are padded to an even length
            var total = 8 + padded;

            if (i + total > bytes.Length) break;

            if (fourcc is "EXIF" or "XMP ")
            {
                i += total;
                continue;
            }

            var chunk = bytes.AsSpan(i, total).ToArray();

            // VP8X byte 8 is the feature flags: bit 3 is EXIF, bit 2 is XMP.
            if (fourcc == "VP8X" && chunk.Length > 8)
                chunk[8] &= unchecked((byte)~0b0000_1100);

            body.AddRange(chunk);
            i += total;
        }

        var output = new List<byte>(body.Count + 12);
        output.AddRange("RIFF"u8.ToArray());
        output.AddRange(BitConverter.GetBytes(body.Count + 4));   // "WEBP" plus the chunks
        output.AddRange("WEBP"u8.ToArray());
        output.AddRange(body);

        return output.ToArray();
    }
}
