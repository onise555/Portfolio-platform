using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Media;

public sealed class MediaStorageOptions
{
    public string Root { get; set; } = "media";
    /// <summary>
    /// What one stored file may weigh. A single request carries 25 MB at most, so anything
    /// above that arrives in parts through the chunked upload and is assembled before it
    /// reaches this limit.
    /// </summary>
    public long MaxBytes { get; set; } = 200L * 1024 * 1024;

    /// <summary>
    /// What one library may hold, in megabytes; unset, a library is limited by the disk alone.
    /// The library's summary shows it and every upload is held to it.
    /// </summary>
    public long? LibraryLimitMegabytes { get; set; }

    /// <summary>How long an unfinished chunked upload keeps its parts before the sweeper discards them.</summary>
    public TimeSpan UploadRetention { get; set; } = TimeSpan.FromHours(24);

    public TimeSpan UploadSweepInterval { get; set; } = TimeSpan.FromHours(1);
}

/// <summary>
/// Files on disk, named by the server. Two rules do the security work here: the extension is
/// derived from the file's own magic bytes rather than from its name, and the stored name is a
/// generated GUID. Together they make it impossible for an upload to choose where it lands or
/// what the server thinks it is.
/// </summary>
public sealed class LocalMediaStorage : IMediaStorage
{
    private static readonly Dictionary<string, (byte[] Signature, string ContentType)> Signatures = new()
    {
        [".png"] = (new byte[] { 0x89, 0x50, 0x4E, 0x47 }, "image/png"),
        [".jpg"] = (new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg"),
        [".gif"] = (new byte[] { 0x47, 0x49, 0x46, 0x38 }, "image/gif"),
        [".webp"] = (new byte[] { 0x52, 0x49, 0x46, 0x46 }, "image/webp"),
        [".mp4"] = (new byte[] { 0x66, 0x74, 0x79, 0x70 }, "video/mp4"),
        // EBML's magic. Matroska shares it; the probe reads the DocType and only a "webm" one
        // yields a running time, so a .mkv is refused for that rather than stored half-understood.
        [".webm"] = (new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }, "video/webm"),
        // "glTF" in ASCII: the magic of a binary glTF container. The JSON form (.gltf) is not
        // accepted - it references its buffers by relative path, and a single-file upload cannot
        // carry them, so a .gltf on its own would be a model with no geometry.
        [".glb"] = (new byte[] { 0x67, 0x6C, 0x54, 0x46 }, "model/gltf-binary"),
        // "WEBVTT": a subtitle track. Text, so there is no metadata to strip and no size to read.
        [".vtt"] = (new byte[] { 0x57, 0x45, 0x42, 0x56, 0x54, 0x54 }, "text/vtt")
    };

    private readonly MediaStorageOptions _options;

    private readonly IDateTimeProvider _clock;

    public LocalMediaStorage(IOptions<MediaStorageOptions> options, IDateTimeProvider? clock = null)
    {
        _options = options.Value;
        // The storage key is dated by the system's clock, like everything else: ARCHITECTURE 18's
        // defect 31 named this as the last place that read the wall clock directly.
        _clock = clock ?? new SystemDateTimeProvider();
    }

    public async Task<Result<StoredFile>> Save(Stream content, string fileName, CancellationToken ct)
    {
        using var buffered = new MemoryStream();
        await content.CopyToAsync(buffered, ct);

        if (buffered.Length == 0)
            return Result<StoredFile>.Fail(new Error("media.empty", "The uploaded file is empty."));

        if (buffered.Length > _options.MaxBytes)
            return Result<StoredFile>.Fail(new Error("media.too_large",
                $"The file exceeds {_options.MaxBytes / (1024 * 1024)} MB."));

        var bytes = buffered.ToArray();
        var detected = Detect(bytes);

        if (detected is null)
            return Result<StoredFile>.Fail(new Error("media.unsupported_type",
                "Only PNG, JPEG, GIF, WebP, MP4, MOV, WebM and WebVTT files are accepted."));

        var (extension, contentType) = detected.Value;

        // MOV is the same box structure as MP4 behind the same "ftyp" marker; its major brand is
        // what says QuickTime. Told apart so the file is served with the type a browser expects.
        if (extension == ".mp4" && bytes.Length >= 12
            && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "qt  ")
            (extension, contentType) = (".mov", "video/quicktime");

        // Before anything is written. A phone photograph carries GPS coordinates, and a
        // storyboard panel shot at home would otherwise publish a home address that nothing in
        // the visible image reveals. Stripped at the boundary rather than on the way out, so a
        // stored file is never the dangerous one.
        bytes = MetadataStripper.Strip(bytes, extension);

        // Invariant: "/" in a .NET date format is the culture's date separator, so on a server set
        // to Georgian the folder came out "2026.09" instead of "2026/09". Stored keys keep working;
        // new ones are the same on every machine.
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{_clock.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{extension}");
        var path = ResolvePath(key);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes, ct);

        var (width, height) = extension == ".png" ? ReadPngSize(bytes) : (null, null);

        // A video says how long it runs and how big its frame is in its own container, and the
        // domain will not keep a video that does not know its running time - so the upload used
        // to refuse every video it was given. Read here, from the bytes already in memory.
        int? duration = null;
        if (contentType.StartsWith("video/", StringComparison.Ordinal) && VideoProbe.Read(bytes, extension) is { } facts)
            (duration, width, height) = (facts.DurationMs, facts.Width ?? width, facts.Height ?? height);

        return Result<StoredFile>.Ok(new StoredFile(key, contentType, bytes.Length, width, height, duration));
    }

    public Task<Stream?> Open(string storageKey, CancellationToken ct)
    {
        var path = ResolvePath(storageKey);
        return Task.FromResult<Stream?>(File.Exists(path) ? File.OpenRead(path) : null);
    }

    public Task Delete(string storageKey, CancellationToken ct)
    {
        var path = ResolvePath(storageKey);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    /// <summary>Refuses any key that tries to escape the media root.</summary>
    private string ResolvePath(string storageKey)
    {
        var root = Path.GetFullPath(_options.Root);
        var full = Path.GetFullPath(Path.Combine(root, storageKey.Replace('\\', '/')));

        if (!full.StartsWith(root, StringComparison.Ordinal))
            throw new InvalidOperationException("The storage key resolves outside the media root.");

        return full;
    }

    private static (string Extension, string ContentType)? Detect(byte[] bytes)
    {
        foreach (var (extension, (signature, contentType)) in Signatures)
        {
            // MP4 carries its marker at offset 4, every other format at the very start.
            var offset = extension == ".mp4" ? 4 : 0;
            if (bytes.Length < offset + signature.Length) continue;

            var matches = !signature.Where((b, i) => bytes[offset + i] != b).Any();
            if (matches) return (extension, contentType);
        }

        return null;
    }

    /// <summary>PNG stores its dimensions in the IHDR chunk, at a fixed offset.</summary>
    private static (int? Width, int? Height) ReadPngSize(byte[] bytes)
    {
        if (bytes.Length < 24) return (null, null);

        var width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
        var height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];

        return width > 0 && height > 0 ? (width, height) : (null, null);
    }
}
