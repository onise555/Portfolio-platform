using System.Text;
using Folio.Application.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Folio.Infrastructure.Cv;

/// <summary>
/// The words of a PDF, page by page, line by line, through PdfPig. Not a PDF - a Word file, an
/// image, nothing - is null; a PDF of pictures is an empty string; both are the use case's to
/// explain. Bounded by pages, because a CV is two of them and a four-hundred-page upload is not.
/// </summary>
public sealed class PdfTextExtractor : IDocumentTextExtractor
{
    public const int MaxPages = 12;
    public const int MaxBytes = 10 * 1024 * 1024;

    public async Task<string?> ExtractText(Stream document, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await document.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();

        if (bytes.Length < 5 || bytes.Length > MaxBytes) return null;
        if (!(bytes[0] == (byte)'%' && bytes[1] == (byte)'P' && bytes[2] == (byte)'D' && bytes[3] == (byte)'F')) return null;

        try
        {
            using var pdf = PdfDocument.Open(bytes);
            var text = new StringBuilder();
            foreach (var page in pdf.GetPages().Take(MaxPages))
            {
                foreach (var line in Lines(page)) text.AppendLine(line);
                text.AppendLine();
            }
            return text.ToString();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>Words grouped into lines by their baseline, top of the page first, left to right.</summary>
    private static IEnumerable<string> Lines(Page page)
    {
        var words = page.GetWords().ToList();
        if (words.Count == 0) yield break;

        var lines = new List<(double Baseline, List<Word> Words)>();
        foreach (var word in words.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left))
        {
            var baseline = word.BoundingBox.Bottom;
            var line = lines.LastOrDefault(l => Math.Abs(l.Baseline - baseline) < 3);
            if (line.Words is null) lines.Add((baseline, new List<Word> { word }));
            else line.Words.Add(word);
        }

        foreach (var (_, lineWords) in lines)
            yield return string.Join(' ', lineWords.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text));
    }
}
