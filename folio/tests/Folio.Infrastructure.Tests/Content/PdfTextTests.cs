using System.Text;
using Folio.Infrastructure.Cv;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>SPEC §3.5's first step: the words come out of the PDF, line by line, in reading order.</summary>
public static class PdfTextTests
{
    public static async Task Run()
    {
        Check.Section("CV import / the words come out of the PDF in reading order");

        var extractor = new PdfTextExtractor();

        var text = await extractor.ExtractText(new MemoryStream(MinimalPdf.Build(MinimalPdf.SampleCv)), default);
        Check.True(text is not null, "a PDF is read");
        var lines = text!.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToList();
        Check.True(lines.Count >= 18, $"with every line of the document ({lines.Count})");
        Check.True(lines[0] == "Nino Beridze" && lines[1] == "Backend Engineer and Technical Writer",
            $"top of the page first ({lines[0]} / {lines[1]})");
        Check.True(lines.IndexOf("Experience") < lines.IndexOf("Education") && lines.IndexOf("Education") < lines.IndexOf("Skills"),
            "and the sections in the order they were written");
        Check.True(lines.Contains("C#, Go, PostgreSQL, Docker, Kubernetes, Terraform"),
            "with the words of a line kept together");

        Check.True(await extractor.ExtractText(new MemoryStream(Encoding.UTF8.GetBytes("Not a PDF at all.")), default) is null,
            "a file that is not a PDF is null, not an exception");
        Check.True(await extractor.ExtractText(new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.4 but then nothing")), default) is null,
            "and so is a PDF header with no document behind it");
        Check.True(await extractor.ExtractText(new MemoryStream(MinimalPdf.Build(Array.Empty<string>())), default) is "" or { Length: < 4 },
            "a page with no words is an empty string, which is a different answer");
    }
}
