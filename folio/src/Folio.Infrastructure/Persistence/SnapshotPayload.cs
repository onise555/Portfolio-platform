using System.IO.Compression;
using System.Text;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// How a content snapshot's payload is stored.
///
/// <para>ARCHITECTURE 07 specifies a compressed payload, and the arithmetic it uses to wave the
/// cost away — "one case study ≈ 40 KB, twenty revisions ≈ 800 KB, that is nothing" — is the
/// arithmetic for a typical item, not the one the domain permits. <c>MaxPayloadLength</c> is two
/// megabytes; twenty of those is forty megabytes for a single work item, and a portfolio has
/// many. JSON of this shape compresses roughly ten to one, so the stated design is what makes
/// the stated retention affordable.</para>
///
/// <para>Applied as a value conversion rather than in the domain. <c>ContentSnapshot</c> hashes
/// and length-checks the real JSON — that is what dedupes an identical publish and what the
/// two-megabyte rule means — so compression has to be invisible above this line, and it is:
/// everything that reads <c>Payload</c> gets the JSON back.</para>
///
/// <para>Rows written before this existed are plain JSON, so reads detect the format instead of
/// assuming it. A one-off migration would have been the alternative, and it would have had to
/// rewrite every snapshot in the table to gain nothing a prefix does not.</para>
/// </summary>
public static class SnapshotPayload
{
    /// <summary>
    /// Marks a compressed value. Chosen because it cannot begin a JSON document — every payload
    /// this stores is an object or an array — so the two formats can never be confused.
    /// </summary>
    private const string Marker = "gz:";

    /// <summary>
    /// Below this, compression costs more than it saves: the gzip header alone is eighteen bytes
    /// and base64 adds a third on top, so a short payload comes out larger than it went in.
    /// </summary>
    private const int WorthCompressing = 512;

    public static string Pack(string json)
    {
        if (json.Length < WorthCompressing) return json;

        var bytes = Encoding.UTF8.GetBytes(json);

        using var output = new MemoryStream();

        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(bytes, 0, bytes.Length);

        var packed = Marker + Convert.ToBase64String(output.ToArray());

        // A payload that grew is stored as it was. It happens with content that is already dense,
        // and storing the larger of the two would be a compression scheme that sometimes costs.
        return packed.Length < json.Length ? packed : json;
    }

    public static string Unpack(string stored)
    {
        if (!stored.StartsWith(Marker, StringComparison.Ordinal)) return stored;

        var bytes = Convert.FromBase64String(stored[Marker.Length..]);

        using var input = new MemoryStream(bytes);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);

        return reader.ReadToEnd();
    }
}
