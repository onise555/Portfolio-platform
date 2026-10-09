using Folio.Domain.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence.Configurations;

/// <summary>
/// The raw table. Read the column list as the privacy statement it is: a session id the browser
/// made up, two letters of country, three buckets, a host, and JSON of paths and counts. The
/// guardrail suite asserts there is no column here that could hold an address, and a column
/// added to this table is the one place that promise could be broken.
/// </summary>
public sealed class VisitSessionConfiguration : IEntityTypeConfiguration<VisitSession>
{
    public void Configure(EntityTypeBuilder<VisitSession> b)
    {
        b.ToTable("VisitSessions");
        b.HasKey(x => x.Id);

        b.Property(x => x.SessionId).HasMaxLength(VisitSession.MaxSessionIdLength).IsRequired();
        b.Property(x => x.Country).HasMaxLength(CountryCode.Length).IsFixedLength();
        b.Property(x => x.Device).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Viewport).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Connection).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ReferrerHost).HasMaxLength(ReferrerHost.MaxLength);
        b.Property(x => x.Utm).HasConversion(VisitPersist.Utm).HasColumnName("UtmJson");

        // Stored as JSON on the row rather than as child tables, the way blocks, turns and
        // preferences are: ARCHITECTURE 05 keeps foreign keys out of the schema and
        // EfModelRules holds it to that, and a page visit is never read without its session.
        b.Property<List<PageVisit>>("_path")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("PathJson")
            .HasConversion(VisitPersist.Pages, Persist.ListComparer<PageVisit>());

        b.Property<List<InteractionEvent>>("_events")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnName("EventsJson")
            .HasConversion(VisitPersist.Events, Persist.ListComparer<InteractionEvent>());

        // The upsert key: one row per browser tab per portfolio, enforced by the database.
        // 16 bytes plus nvarchar(64) is 144, well inside SQL Server's limit.
        b.HasIndex(x => new { x.PortfolioId, x.SessionId }).IsUnique();

        // The dashboard's recent list, the rollup's "touched since" scan and the retention
        // sweep all read by last activity.
        b.HasIndex(x => new { x.PortfolioId, x.LastSeenAt });
        b.HasIndex(x => x.LastSeenAt);

        b.Ignore(x => x.Path);
        b.Ignore(x => x.Events);
        b.Ignore(x => x.CaseStudiesRead);
        b.Ignore(x => x.CvDownloaded);
        b.Ignore(x => x.ChatEngaged);
        b.Ignore(x => x.CurrentPath);
        b.Ignore(x => x.DomainEvents);
    }
}

/// <summary>
/// The aggregate table SPEC 23 says outlives the raw one. One row per portfolio per UTC day.
/// </summary>
public sealed class VisitDailyRollupConfiguration : IEntityTypeConfiguration<VisitDailyRollup>
{
    public void Configure(EntityTypeBuilder<VisitDailyRollup> b)
    {
        b.ToTable("VisitDailyRollups");
        b.HasKey(x => x.Id);

        b.HasIndex(x => new { x.PortfolioId, x.Date }).IsUnique();

        b.Property(x => x.TopPages).HasConversion(VisitPersist.Entries, VisitPersist.EntriesComparer).HasColumnName("TopPagesJson");
        b.Property(x => x.TopReferrers).HasConversion(VisitPersist.Entries, VisitPersist.EntriesComparer).HasColumnName("TopReferrersJson");
        b.Property(x => x.Countries).HasConversion(VisitPersist.Entries, VisitPersist.EntriesComparer).HasColumnName("CountriesJson");
    }
}

/// <summary>
/// The JSON shapes for the two tables above. Snapshots rather than the domain records themselves,
/// so a renamed property in the domain is a compile error here rather than a column that quietly
/// stops reading.
/// </summary>
public static class VisitPersist
{
    private sealed record PageSnap(string Path, int DwellMs, int MaxScroll, DateTimeOffset At);

    private sealed record EventSnap(string Kind, string? Subject, int? Value, DateTimeOffset At);

    private sealed record UtmSnap(string? Source, string? Medium, string? Campaign);

    private sealed record EntrySnap(string Key, int Count);

    public static readonly ValueConverter<List<PageVisit>, string> Pages =
        new ValueConverter<List<PageVisit>, string>(
            v => JsonStore.Write(v.Select(p => new PageSnap(p.Path, p.DwellMs, p.MaxScroll, p.At)).ToList()),
            // A row written before a shared link's token was dropped reads without it.
            v => JsonStore.Read<List<PageSnap>>(v)
                .Select(p => new PageVisit(PageVisit.Scrub(p.Path), p.DwellMs, p.MaxScroll, p.At)).ToList());

    public static readonly ValueConverter<List<InteractionEvent>, string> Events =
        new ValueConverter<List<InteractionEvent>, string>(
            v => JsonStore.Write(v.Select(e => new EventSnap(e.Kind.ToString(), e.Subject, e.Value, e.At)).ToList()),
            v => JsonStore.Read<List<EventSnap>>(v)
                .Select(e => new InteractionEvent(Enum.Parse<InteractionKind>(e.Kind), e.Subject, e.Value, e.At)).ToList());

    public static readonly ValueConverter<UtmParams?, string?> Utm =
        new ValueConverter<UtmParams?, string?>(
            v => v == null ? null : JsonStore.Write(new UtmSnap(v.Source, v.Medium, v.Campaign)),
            v => v == null ? null : Rehydrate(JsonStore.Read<UtmSnap>(v)));

    private static UtmParams Rehydrate(UtmSnap snap) => new(snap.Source, snap.Medium, snap.Campaign);

    public static readonly ValueConverter<IReadOnlyList<RollupEntry>, string> Entries =
        new ValueConverter<IReadOnlyList<RollupEntry>, string>(
            v => JsonStore.Write(v.Select(e => new EntrySnap(e.Key, e.Count)).ToList()),
            v => Merge(JsonStore.Read<List<EntrySnap>>(v)));

    /// <summary>
    /// The entries as stored, with an old day's shared-link pages - one per token - read as the
    /// one <c>/s</c> they are now, their counts added, most first as a top list is kept.
    /// </summary>
    private static List<RollupEntry> Merge(List<EntrySnap> stored)
    {
        if (stored.TrueForAll(e => string.Equals(e.Key, PageVisit.Scrub(e.Key), StringComparison.Ordinal)))
            return stored.Select(e => new RollupEntry(e.Key, e.Count)).ToList();

        return stored
            .GroupBy(e => PageVisit.Scrub(e.Key), StringComparer.Ordinal)
            .Select(g => new RollupEntry(g.Key, g.Sum(e => e.Count)))
            .OrderByDescending(e => e.Count)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .ToList();
    }

    public static readonly ValueComparer<IReadOnlyList<RollupEntry>> EntriesComparer =
        new ValueComparer<IReadOnlyList<RollupEntry>>(
            (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
            v => v.Count,
            v => v.ToList());
}
