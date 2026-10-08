using Folio.Domain.Common;

namespace Folio.Domain.Media;

/// <summary>
/// A file arriving in parts. One request carries at most 25 MB, and a film's master is ten times
/// that: the owner's browser begins an upload, sends the parts in any order, and asks for the
/// whole to be assembled - which then goes through the same door a single upload does, so the
/// type is read from the bytes and a video knows how long it runs.
///
/// <para>The record is the receipt: which parts have arrived, so a connection that dropped at
/// part forty resumes at part forty rather than at zero. A part sent twice is counted once. An
/// upload nobody completes is discarded by the sweeper after a day.</para>
/// </summary>
public sealed class MediaUpload : AggregateRoot<MediaUploadId>
{
#pragma warning disable CS8618 // EF Core materialization
    private MediaUpload() { }
#pragma warning restore CS8618

    public const long MaxBytes = 200L * 1024 * 1024;
    public const int MinPartBytes = 256 * 1024;
    public const int MaxPartBytes = 8 * 1024 * 1024;
    public const int MaxFileName = 260;

    private readonly List<int> _received = new();

    private MediaUpload(MediaUploadId id, UserId ownerId, string fileName, long totalBytes, int partBytes, DateTimeOffset startedAt)
        : base(id)
    {
        OwnerId = ownerId;
        FileName = fileName;
        TotalBytes = totalBytes;
        PartBytes = partBytes;
        PartCount = (int)((totalBytes + partBytes - 1) / partBytes);
        StartedAt = startedAt;
    }

    public UserId OwnerId { get; private set; }

    /// <summary>The name the file arrived under; storage names the stored file itself.</summary>
    public string FileName { get; private set; }

    public long TotalBytes { get; private set; }

    /// <summary>Every part but the last is exactly this long; the last is what remains.</summary>
    public int PartBytes { get; private set; }

    public int PartCount { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>The parts that have arrived, by index, in no particular order.</summary>
    public IReadOnlyList<int> Received => _received;

    public bool IsComplete => _received.Count == PartCount;

    public static Result<MediaUpload> Begin(UserId ownerId, string? fileName, long totalBytes, int? partBytes, DateTimeOffset now)
    {
        var name = fileName?.Trim() ?? string.Empty;
        if (name.Length == 0 || name.Length > MaxFileName)
            return Result<MediaUpload>.Fail(new Error("upload.file_name", $"A file name is required (max {MaxFileName} chars)."));
        if (totalBytes <= 0)
            return Result<MediaUpload>.Fail(new Error("upload.empty", "An upload has to carry at least one byte."));
        if (totalBytes > MaxBytes)
            return Result<MediaUpload>.Fail(new Error("upload.too_large", $"A file is at most {MaxBytes / (1024 * 1024)} MB."));

        var part = partBytes ?? MaxPartBytes;
        if (part < MinPartBytes || part > MaxPartBytes)
            return Result<MediaUpload>.Fail(new Error("upload.part_size",
                $"A part is between {MinPartBytes / 1024} KB and {MaxPartBytes / (1024 * 1024)} MB."));

        return Result<MediaUpload>.Ok(new MediaUpload(MediaUploadId.New(), ownerId, name, totalBytes, part, now));
    }

    /// <summary>How long the part with this index must be: the part size, or the remainder for the last.</summary>
    public Result<long> ExpectedLength(int index)
    {
        if (index < 0 || index >= PartCount)
            return Result<long>.Fail(new Error("upload.part_index", $"Parts are numbered 0 to {PartCount - 1}."));
        var last = PartCount - 1;
        return Result<long>.Ok(index == last ? TotalBytes - (long)last * PartBytes : PartBytes);
    }

    /// <summary>Records a part that arrived whole. A part sent twice is counted once.</summary>
    public Result Receive(int index, long length)
    {
        var expected = ExpectedLength(index);
        if (expected.IsFailure) return Result.Fail(expected.Error);
        if (length != expected.Value)
            return Result.Fail(new Error("upload.part_length",
                $"Part {index} is {expected.Value} bytes long; {length} arrived."));
        if (!_received.Contains(index)) _received.Add(index);
        return Result.Ok();
    }

    public Result Complete()
    {
        if (IsComplete) return Result.Ok();
        var missing = PartCount - _received.Count;
        return Result.Fail(new Error("upload.incomplete", $"{missing} of {PartCount} parts have not arrived."));
    }
}
