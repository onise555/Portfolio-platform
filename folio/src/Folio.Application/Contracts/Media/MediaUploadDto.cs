namespace Folio.Application.Contracts;

/// <summary>
/// A chunked upload's receipt: the part size to cut the file at, how many parts there are, and
/// which have arrived - so a browser resumes where it stopped.
/// </summary>
public sealed record MediaUploadDto(
    Guid Id, string FileName, long TotalBytes, int PartBytes, int PartCount,
    IReadOnlyList<int> Received, DateTimeOffset StartedAt);
