using System.Globalization;
using System.Text.RegularExpressions;
using Folio.Application.Contracts;
using Folio.Domain.Feedbacks;
using Folio.Domain.Visits;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Copilot;

/// <summary>
/// SPEC 16.3, the parts that are arithmetic over what the system already keeps. Pure, so every
/// sentence here is proved from numbers rather than from a database, and the handler, the
/// query and the Telegram digest all say the same thing.
/// </summary>
public static class Digests
{
    /// <summary>The Monday on or before the day.</summary>
    public static DateOnly WeekStartOf(DateOnly day) =>
        day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static DigestDto Build(
        DateOnly weekStart, IReadOnlyList<VisitDailyRollup> thisWeek, IReadOnlyList<VisitDailyRollup> lastWeek,
        int pendingFeedback)
    {
        var visits = thisWeek.Sum(r => r.Visits);
        var before = lastWeek.Sum(r => r.Visits);
        int? change = before == 0 ? null : (int)Math.Round((visits - before) * 100.0 / before);
        var topReferrer = Top(thisWeek.SelectMany(r => r.TopReferrers));
        var topPage = Top(thisWeek.SelectMany(r => r.TopPages));
        var cv = thisWeek.Sum(r => r.CvDownloads);

        var parts = new List<string> { $"{visits} visits" };
        if (change is { } c) parts[0] += $", {(c >= 0 ? "+" : string.Empty)}{c}% on the week before";
        else if (visits > 0) parts[0] += ", none the week before";
        if (topReferrer is not null) parts.Add($"top source {topReferrer}");
        if (topPage is not null) parts.Add($"top page {topPage}");
        if (cv > 0) parts.Add(cv == 1 ? "1 CV download" : $"{cv} CV downloads");
        if (pendingFeedback > 0) parts.Add(pendingFeedback == 1 ? "1 feedback item waiting" : $"{pendingFeedback} feedback items waiting");

        return new DigestDto(weekStart, weekStart.AddDays(6), visits, before, change, topReferrer, topPage, cv, pendingFeedback,
            string.Join("; ", parts) + ".");
    }

    /// <summary>The same digest in Georgian, for the channel that speaks it.</summary>
    public static string Georgian(DigestDto d)
    {
        var parts = new List<string> { $"{d.Visits} ვიზიტი" };
        if (d.ChangePercent is { } c) parts[0] += $", {(c >= 0 ? "+" : string.Empty)}{c}% წინა კვირასთან";
        if (d.TopReferrer is not null) parts.Add($"ტოპ წყარო {d.TopReferrer}");
        if (d.TopPage is not null) parts.Add($"ტოპ გვერდი {d.TopPage}");
        if (d.CvDownloads > 0) parts.Add($"CV ჩამოტვირთვა: {d.CvDownloads}");
        if (d.PendingFeedback > 0) parts.Add($"ფიდბექი რიგში: {d.PendingFeedback}");
        return string.Join("; ", parts) + ".";
    }

    private static string? Top(IEnumerable<RollupEntry> entries) =>
        entries.GroupBy(e => e.Key, StringComparer.Ordinal)
            .Select(g => (Key: g.Key, Count: g.Sum(e => e.Count)))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key)
            .FirstOrDefault();
}

/// <summary>SPEC 16.3's second and third rows: a jump nobody expected, and a page that draws and does not convert.</summary>
public static class Insights
{
    public const int AnomalyMinimumVisits = 10;
    public const double AnomalyFactor = 2.0;
    public const int ConversionMinimumVisits = 30;

    public static IReadOnlyList<InsightDto> From(IReadOnlyList<VisitDailyRollup> window, int pendingFeedback, int days)
    {
        var insights = new List<InsightDto>();

        var total = window.Sum(r => r.Visits);
        if (window.Count == 0 || total == 0)
        {
            insights.Add(new InsightDto("quiet", $"No visits in the last {days} days. Share a link somewhere, or send one to somebody.", "/admin/share-links"));
        }
        else
        {
            // A day that is twice the mean of the others, and not merely two visits against one.
            foreach (var day in window.OrderBy(r => r.Date))
            {
                // Against at least three other days: one day on its own is not a jump from anything.
                var others = window.Where(r => r.Date != day.Date).ToList();
                if (others.Count < 3) break;
                var mean = others.Average(r => r.Visits);
                if (day.Visits >= AnomalyMinimumVisits && day.Visits > AnomalyFactor * Math.Max(mean, 1))
                {
                    var source = day.TopReferrers.OrderByDescending(e => e.Count).Select(e => e.Key).FirstOrDefault();
                    var when = day.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
                    insights.Add(new InsightDto("anomaly",
                        source is null
                            ? $"Traffic jumped on {when}: {day.Visits} visits against a usual {Math.Round(mean)}. Want to see which pages?"
                            : $"Traffic jumped on {when}: {day.Visits} visits against a usual {Math.Round(mean)}, mostly from {source}. Want to see which pages?",
                        $"/admin/visits?day={day.Date:yyyy-MM-dd}"));
                }
            }

            // Drawing without converting: the busiest page of a window in which nobody took the CV.
            var cv = window.Sum(r => r.CvDownloads);
            var busiest = window.SelectMany(r => r.TopPages)
                .GroupBy(e => e.Key, StringComparer.Ordinal)
                .Select(g => (Page: g.Key, Visits: g.Sum(e => e.Count)))
                .OrderByDescending(x => x.Visits)
                .FirstOrDefault();
            if (cv == 0 && busiest.Visits >= ConversionMinimumVisits)
                insights.Add(new InsightDto("conversion",
                    $"{busiest.Page} drew {busiest.Visits} visits in {days} days and nobody downloaded the CV. Add a call to action under it?",
                    busiest.Page));
        }

        if (pendingFeedback > 0)
            insights.Add(new InsightDto("queue",
                pendingFeedback == 1 ? "1 feedback item is waiting in the queue." : $"{pendingFeedback} feedback items are waiting in the queue.",
                "/admin/feedback"));

        return insights;
    }
}

/// <summary>SPEC 16.3's fourth row, without a model: a reply in the owner's voice to edit, not to send.</summary>
public static class ReplyDrafts
{
    public static string Template(Feedback feedback, string ownerName)
    {
        var name = feedback.Author.IsAnonymous ? null : feedback.Author.DisplayName;
        var greeting = name is null ? "Hello," : $"Hello {name},";
        var signature = string.IsNullOrWhiteSpace(ownerName) ? string.Empty : $"\n\n{ownerName}";

        return feedback.Kind switch
        {
            FeedbackKind.Testimonial => $"{greeting}\n\nThank you for taking the time to write this"
                                        + (feedback.Rating is { } r && r.Value >= 4 ? ", and for the kind words" : string.Empty)
                                        + ". It was a pleasure to work with you, and I would gladly do it again."
                                        + signature,
            FeedbackKind.Question => $"{greeting}\n\nThanks for asking. [Answer the question here.] If it helps, the case study goes into more detail, and I am happy to talk it through."
                                     + signature,
            _ => $"{greeting}\n\nThank you for the note. I have read it and [say what you will do about it]."
                 + signature,
        };
    }
}

/// <summary>
/// SPEC 12.3: the job text against the work. Term overlap, weighted by where the term appears:
/// a title is worth three, a technology two, the summary and the writing one. No model: a
/// vacancy names technologies and nouns, and the pieces that carry them are the answer.
/// </summary>
public static class InterviewMatcher
{
    public const int MaxMatches = 5;

    private static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "you", "our", "your", "are", "will", "have", "has", "this", "that", "from",
        "who", "can", "all", "any", "but", "not", "role", "team", "work", "working", "experience", "years",
        "year", "we", "us", "job", "position", "candidate", "ideal", "strong", "good", "great", "skills",
        "ability", "about", "into", "over", "more", "than", "also", "such", "they", "them", "their", "what",
        "when", "where", "which", "while", "should", "would", "could", "must", "need", "needs", "looking",
        "join", "across", "within", "well", "both", "each", "other", "including", "like", "per", "plus",
    };

    public static IReadOnlyList<string> Terms(string jobText)
    {
        var words = Regex.Matches(jobText ?? string.Empty, @"[\p{L}\p{N}][\p{L}\p{N}+#.]{1,}")
            .Select(m => m.Value.TrimEnd('.').ToLowerInvariant())
            // "C#" and "C++" are two and three characters and the whole point of a stack.
            .Where(w => (w.Length >= 3 || w.Contains('#') || w.Contains('+')) && !Noise.Contains(w) && !w.All(char.IsDigit));
        return words.Distinct(StringComparer.Ordinal).Take(80).ToList();
    }

    public static IReadOnlyList<MatchedWorkDto> Match(
        IReadOnlyList<string> terms, IReadOnlyList<WorkItem> work, Func<WorkItem, IReadOnlyList<string>> technologiesOf)
    {
        var matches = new List<MatchedWorkDto>();
        foreach (var item in work)
        {
            var title = item.Title.ToLowerInvariant();
            var technologies = technologiesOf(item).Select(t => t.ToLowerInvariant()).ToList();
            var prose = (item.Summary + " " + string.Join(" ", item.Blocks.Select(TextOf))).ToLowerInvariant();

            var score = 0;
            var hit = new List<string>();
            foreach (var term in terms)
            {
                var weight = 0;
                if (Contains(title, term)) weight = 3;
                else if (technologies.Any(t => t == term || Contains(t, term))) weight = 2;
                else if (Contains(prose, term)) weight = 1;
                if (weight == 0) continue;
                score += weight;
                hit.Add(term);
            }

            if (score > 0) matches.Add(new MatchedWorkDto(item.Id.Value, item.Title, item.Slug.Value, score, hit));
        }

        return matches.OrderByDescending(m => m.Score).ThenBy(m => m.Title, StringComparer.Ordinal).Take(MaxMatches).ToList();
    }

    /// <summary>The term as a word, with the plural or the participle the writing may have used: "shader" finds "shaders".</summary>
    private static bool Contains(string text, string term) =>
        Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(term)}(?:s|es|ing|ed)?(?![\p{{L}}\p{{N}}])");

    private static string TextOf(ContentBlock block) => block switch
    {
        RichTextBlock r => r.Body.Value,
        CodeBlock c => c.Language,
        DecisionBlock d => $"{d.Title} {d.Context} {d.Choice} {d.Tradeoff}",
        MetricsBlock m => string.Join(' ', m.Metrics.Select(x => x.Label)),
        DiagramBlock g => string.Join(' ', g.Steps),
        MediaBlock media => media.Caption ?? string.Empty,
        _ => string.Empty,
    };
}
