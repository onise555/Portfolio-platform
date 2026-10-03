using System.Globalization;
using System.Text;

namespace Folio.TestKit;

/// <summary>
/// A one-page PDF with the given lines in Helvetica, written by hand with a correct cross
/// reference table, so a test that needs "a PDF with these words" needs no library to make one.
/// Non-Latin text is not representable in a standard font; use Latin lines.
/// </summary>
public static class MinimalPdf
{
    public static byte[] Build(IEnumerable<string> lines)
    {
        var content = new StringBuilder("BT\n/F1 11 Tf\n14 TL\n50 780 Td\n");
        foreach (var line in lines)
        {
            var escaped = line.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("(", "\\(", StringComparison.Ordinal)
                .Replace(")", "\\)", StringComparison.Ordinal);
            content.Append('(').Append(escaped).Append(") Tj T*\n");
        }
        content.Append("ET\n");
        var stream = content.ToString();

        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            $"<< /Length {Encoding.Latin1.GetByteCount(stream)} >>\nstream\n{stream}endstream",
        };

        var pdf = new StringBuilder("%PDF-1.4\n%âãÏÓ\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(pdf.ToString()));
            pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }

        var xref = Encoding.Latin1.GetByteCount(pdf.ToString());
        pdf.Append("xref\n0 ").Append(objects.Length + 1).Append('\n');
        pdf.Append("0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(xref).Append("\n%%EOF\n");

        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    /// <summary>A plausible two-section CV, the one every CV test reads.</summary>
    public static readonly string[] SampleCv =
    {
        "Nino Beridze",
        "Backend Engineer and Technical Writer",
        "Tbilisi, Georgia",
        "",
        "Summary",
        "Eight years building services in C# and Go, with a habit of writing the docs.",
        "",
        "Experience",
        "Senior Backend Engineer - Harbour Systems",
        "Mar 2021 - Present",
        "- Led the move from a monolith to four services.",
        "- Cut p95 latency by 40%.",
        "Backend Engineer at Ledger Co",
        "2018 - 2021",
        "Built the reconciliation pipeline.",
        "",
        "Education",
        "BSc Computer Science - Tbilisi State University",
        "2013 - 2017",
        "",
        "Skills",
        "C#, Go, PostgreSQL, Docker, Kubernetes, Terraform",
        "Writing, Mentoring",
    };
}
