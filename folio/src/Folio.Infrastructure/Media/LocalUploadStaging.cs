using Folio.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Media;

/// <summary>
/// The parts of a chunked upload on local disk, under the media root in a folder the file server
/// never reads: <c>_uploads/{id}/00000.part</c>. Assembling writes one temporary file and hands
/// back a stream that deletes it on close, so a 200 MB master is never held in memory twice.
/// </summary>
public sealed class LocalUploadStaging : IUploadStaging
{
    private readonly MediaStorageOptions _options;

    public LocalUploadStaging(IOptions<MediaStorageOptions> options) => _options = options.Value;

    public async Task SavePart(Guid uploadId, int index, Stream content, CancellationToken ct)
    {
        var folder = Folder(uploadId);
        Directory.CreateDirectory(folder);
        await using var file = File.Create(Path.Combine(folder, $"{index:D5}.part"));
        await content.CopyToAsync(file, ct);
    }

    public async Task<Stream> Assemble(Guid uploadId, int partCount, CancellationToken ct)
    {
        var folder = Folder(uploadId);
        var whole = Path.Combine(folder, "assembled.bin");
        await using (var output = File.Create(whole))
        {
            for (var i = 0; i < partCount; i++)
            {
                await using var part = File.OpenRead(Path.Combine(folder, $"{i:D5}.part"));
                await part.CopyToAsync(output, ct);
            }
        }

        return new FileStream(whole, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose);
    }

    public Task Discard(Guid uploadId, CancellationToken ct)
    {
        var folder = Folder(uploadId);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        return Task.CompletedTask;
    }

    private string Folder(Guid uploadId) =>
        Path.Combine(Path.GetFullPath(_options.Root), "_uploads", uploadId.ToString("N"));
}
