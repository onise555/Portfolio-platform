using System.Globalization;
using System.Text.RegularExpressions;
using Folio.Application.Contracts;

namespace Folio.Application.Cv;

/// <summary>
/// Reads a CV by its headings and its dates, with no model. Every CV has a name at the top, a
/// handful of headed sections, and under Experience and Education a line per entry that carries
/// a date range; that is enough to produce a draft the owner corrects rather than a form they
/// fill from scratch. What cannot be placed is said in the warnings, not dropped silently.
/// </summary>
public static class CvTextReader
{
    private static readonly Regex Range = new(
        @"(?<start>(?:(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+)?(?:19|20)\d{2})\s*(?:[-–—]|to|until)\s*(?<end>(?:(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+)?(?:19|20)\d{2}|present|now|current|today|ongoing|დღემდე)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Bullet = new(@"^[\s•·\-\*–—▪●o]+", RegexOptions.Compiled);

    private static readonly (string Section, string[] Headings)[] Sections =
    {
        ("experience", new[] { "experience", "work experience", "professional experience", "employment", "employment history", "work history", "career", "გამოცდილება", "სამუშაო გამოცდილება" }),
        ("education", new[] { "education", "academic background", "studies", "განათლება" }),
        ("skills", new[] { "skills", "technical skills", "technologies", "tech stack", "core skills", "tools", "stack", "უნარები", "ტექნოლოგიები" }),
        ("summary", new[] { "summary", "profile", "about", "about me", "objective", "professional summary", "პროფილი", "შესახებ" }),
    };

    public static CvImportDraftDto Read(string text)
    {
        var lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n')
            .Select(l => l.Trim())
            .ToList();

        var warnings = new List<string>();
        string? fullName = null, headline = null, location = null;
        var summary = new List<string>();
        var experience = new List<ExperienceDto>();
        var education = new List<EducationDto>();
        var skills = new List<string>();

        var section = "head";
        var block = new List<string>();

        void Flush()
        {
            switch (section)
            {
                case "experience": experience.AddRange(Entries(block, warnings, Experience)); break;
                case "education": education.AddRange(Entries(block, warnings, Education)); break;
                case "skills": skills.AddRange(Skills(block)); break;
                case "summary": summary.AddRange(block.Where(l => l.Length > 0)); break;
            }
            block.Clear();
        }

        foreach (var line in lines)
        {
            if (HeadingOf(line) is { } heading)
            {
                Flush();
                section = heading;
                continue;
            }

            if (section == "head")
            {
                if (line.Length == 0) continue;
                if (fullName is null && line.Length <= 60 && !line.Any(char.IsDigit) && !line.Contains('@'))
                {
                    fullName = line;
                    continue;
                }
                if (fullName is not null && headline is null && line.Length <= 120 && !line.Contains('@') && !line.Any(char.IsDigit))
                {
                    headline = line;
                    continue;
                }
                if (location is null && Regex.IsMatch(line, @"^[A-Z\p{Lu}][\p{L}\s.-]{1,40},\s*[\p{L}\s.-]{2,40}$"))
                    location = line;
                continue;
            }

            block.Add(line);
        }
        Flush();

        if (fullName is null) warnings.Add("No name was found at the top of the document.");
        if (experience.Count == 0) warnings.Add("No experience entries with a date range were found.");
        if (skills.Count == 0) warnings.Add("No skills section was found.");

        var distinctSkills = skills
            .Where(s => s.Length is >= 1 and <= 60)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(40)
            .Select((s, i) => new CvSkillDraftDto(s, i < 8 ? "Primary" : "Secondary"))
            .ToList();

        return new CvImportDraftDto(
            fullName, headline,
            summary.Count == 0 ? null : Cap(string.Join(" ", summary), 2000),
            location, experience, education, distinctSkills, "text", warnings);
    }

    private static string? HeadingOf(string line)
    {
        if (line.Length is 0 or > 40) return null;
        var bare = line.Trim(':', '-', '–', '—', ' ', '|', '#', '*').ToLowerInvariant();
        foreach (var (section, headings) in Sections)
            if (headings.Contains(bare, StringComparer.Ordinal)) return section;
        return null;
    }

    private static IEnumerable<T> Entries<T>(List<string> block, List<string> warnings,
        Func<string, string, DateOnly, DateOnly?, List<string>, List<string>, T?> make) where T : class
    {
        var entries = new List<T>();
        string? pending = null;
        (string Title, DateOnly Start, DateOnly? End)? current = null;
        var body = new List<string>();

        void Close()
        {
            if (current is not { } c) return;
            var (first, second) = Split(c.Title, pending);
            if (first.Length == 0)
            {
                warnings.Add($"An entry dated {c.Start:yyyy} could not be read: no title before or beside the dates.");
            }
            else
            {
                var entry = make(first, second, c.Start, c.End, body.ToList(), warnings);
                if (entry is not null) entries.Add(entry);
            }
            current = null;
            pending = null;
            body.Clear();
        }

        foreach (var line in block)
        {
            if (line.Length == 0) continue;
            var match = Range.Match(line);
            if (match.Success)
            {
                var title = (line[..match.Index] + " " + line[(match.Index + match.Length)..]).Trim(' ', '|', ',', '-', '–', '—', '(', ')');

                // "Backend Engineer at Ledger Co" on the line above "2018 - 2021": while the
                // previous entry was open that line went into its body, and it is this entry's
                // title. A bullet stays where it is; a plain last line moves.
                string? carried = null;
                if (title.Length == 0 && current is not null && body.Count > 0 && !Bullet.IsMatch(body[^1]))
                {
                    carried = body[^1];
                    body.RemoveAt(body.Count - 1);
                }

                Close();
                if (carried is not null) pending = carried;

                var start = Date(match.Groups["start"].Value);
                var end = Date(match.Groups["end"].Value);
                if (start is null) { warnings.Add($"A date range could not be read: \"{line}\"."); continue; }
                current = (title, start.Value, end);
                continue;
            }

            if (current is null)
                pending = Bullet.Replace(line, string.Empty).Trim();
            else
                body.Add(line);
        }
        Close();
        return entries;
    }

    /// <summary>"Role — Company", "Role at Company", "Role, Company", or the previous line as the other half.</summary>
    private static (string First, string Second) Split(string title, string? previous)
    {
        foreach (var separator in new[] { " — ", " – ", " - ", " | ", " at ", " @ ", ", " })
        {
            var at = title.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (at > 0)
                return (title[..at].Trim(), title[(at + separator.Length)..].Trim());
        }

        if (title.Length > 0 && previous is { Length: > 0 }) return (previous, title);
        if (title.Length > 0) return (title, string.Empty);
        if (previous is { Length: > 0 })
        {
            var halves = Split(previous, null);
            return halves.Second.Length > 0 ? halves : (previous, string.Empty);
        }
        return (string.Empty, string.Empty);
    }

    private static ExperienceDto? Experience(string role, string company, DateOnly start, DateOnly? end, List<string> body, List<string> warnings)
    {
        var highlights = body.Where(l => Bullet.IsMatch(l) && Bullet.Replace(l, string.Empty).Trim().Length > 0)
            .Select(l => Cap(Bullet.Replace(l, string.Empty).Trim(), 300)).Take(8).ToList();
        var prose = body.Where(l => !Bullet.IsMatch(l)).ToList();
        if (company.Length == 0)
        {
            warnings.Add($"\"{role}\" has no company; the role and the company share one line or the company is the line above.");
            company = "—";
        }
        return new ExperienceDto(Cap(role, 120), Cap(company, 120), start, end, "FullTime",
            prose.Count == 0 ? null : Cap(string.Join(" ", prose), 1000), highlights, null);
    }

    private static EducationDto? Education(string first, string second, DateOnly start, DateOnly? end, List<string> body, List<string> warnings)
    {
        // "BSc Computer Science — Tbilisi State University": the programme usually comes first on
        // a CV and the institution second, the opposite of an experience line.
        var (institution, program) = LooksLikeInstitution(first) ? (first, second) : (second, first);
        if (institution.Length == 0) institution = program;
        if (program.Length == 0) program = "—";
        return new EducationDto(Cap(institution, 120), Cap(program, 120), start, end,
            body.Count == 0 ? null : Cap(string.Join(" ", body.Select(l => Bullet.Replace(l, string.Empty).Trim())), 1000));
    }

    private static bool LooksLikeInstitution(string text) =>
        Regex.IsMatch(text, @"universit|college|school|institute|academy|უნივერსიტეტ|სკოლა|აკადემი", RegexOptions.IgnoreCase);

    private static IEnumerable<string> Skills(List<string> block) =>
        block.SelectMany(l => l.Split(new[] { ',', '•', '|', ';', '·', '/', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            .Select(s => Bullet.Replace(s, string.Empty).Trim().TrimEnd('.'))
            .Select(s => Regex.Replace(s, @"^(languages?|frameworks?|tools?|databases?|other)\s*:\s*", string.Empty, RegexOptions.IgnoreCase))
            .Where(s => s.Length > 0 && s.Length <= 60 && !s.Contains(' ') || (s.Length > 0 && s.Length <= 60 && s.Split(' ').Length <= 3));

    private static DateOnly? Date(string raw)
    {
        var text = raw.Trim().ToLowerInvariant();
        if (text is "present" or "now" or "current" or "today" or "ongoing" or "დღემდე") return null;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var year = int.Parse(parts[^1], CultureInfo.InvariantCulture);
        var month = 1;
        if (parts.Length == 2)
        {
            var name = parts[0].TrimEnd('.');
            for (var m = 1; m <= 12; m++)
                if (CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(m).ToLowerInvariant().StartsWith(name[..Math.Min(3, name.Length)], StringComparison.Ordinal))
                    month = m;
        }
        return new DateOnly(year, month, 1);
    }

    private static string Cap(string text, int max) => text.Length <= max ? text : text[..max];
}
