using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Portfolios;
using Folio.Domain.Presentation;

namespace Folio.Infrastructure.Persistence.Json;

public sealed record ProfileSnap(string FullName, string? Headline, string? Bio, Guid? Avatar,
    string? Location, AvailabilityStatus Availability, string? AvailabilityNote, string? ResponseTime = null);
public sealed record SocialSnap(SocialKind Kind, string Label, string Url);
public sealed record ContactSnap(string Email, string? Phone, string? BookingUrl, IReadOnlyList<SocialSnap> Links);
/// <summary>A stored filter: three lists of terms, each narrowing the others.</summary>
public sealed record WorkFilterSnap(
    IReadOnlyList<Domain.Work.Facets.FacetKind> Facets,
    IReadOnlyList<Guid> Disciplines,
    IReadOnlyList<Guid> Tags);

/// <summary>A stored pitch: the headline and bio one link presents, either or both absent.</summary>
public sealed record PitchSnap(string? Headline, string? Bio);

/// <param name="Faces">The faces (profession slugs) a band is shown on; absent in a document written
/// before it existed, which reads back as every face - what it was.</param>
public sealed record SectionSnap(SectionKind Kind, string Key, int Order, bool IsVisible,
    string? CustomTitle, WorkFilterSnap Filter,
    LayoutSnap? Layout, MotionSnap? Motion, StyleSnap? Style, LensSnap? Lens = null, CardSnap? Card = null,
    IReadOnlyList<string>? Faces = null);
/// <summary>
/// <paramref name="Disciplines"/> is optional on all three of these records for the reason
/// <c>SeoSnap</c> states: a document written before the property existed simply has no such
/// field, deserialises to null, and reads back as unattributed - which is exactly what it was.
/// No migration, because these live inside the portfolio's own JSON columns.
/// </summary>
public sealed record ExperienceSnap(string Role, string Company, DateRangeSnap Period, string? Summary,
    EmploymentType Type, IReadOnlyList<string> Highlights, string? CompanyUrl,
    IReadOnlyList<Guid>? Disciplines = null, Guid? Logo = null, string? Location = null,
    IReadOnlyList<Guid>? Technologies = null);
public sealed record EducationSnap(string Institution, string Program, DateRangeSnap Period, string? Description,
    IReadOnlyList<Guid>? Disciplines = null, Guid? Logo = null);
public sealed record CertificateSnap(string Title, string Issuer, DateOnly IssuedOn, string? CredentialUrl,
    Guid? Image, IReadOnlyList<Guid>? Disciplines = null, string? CredentialId = null);
public sealed record LanguageSnap(string Name, LanguageProficiency Proficiency);
public sealed record CollaboratorSnap(Guid User, DateTimeOffset AddedAt);
public sealed record ProfessionSnap(string Slug, string Title, string? Headline, List<Guid> Disciplines, bool IsDefault,
    string? ShortLabel = null, string? Lens = null, string? Bio = null);
public sealed record ThreadEvidenceSnap(Guid Work, Guid Discipline, string Note, Guid? Anchor);

/// <summary>
/// Kept as methods rather than inline in the converter: a value converter's body is an expression
/// tree, which admits neither null propagation nor pattern matching, and discovering that inside
/// a lambda is a worse place to learn it than here.
/// </summary>
public static class ThreadMap
{
    public static List<ThreadEvidenceSnap> From(List<Domain.Threads.ThreadEvidence> evidence) =>
        evidence
            .Select(e => new ThreadEvidenceSnap(
                e.Work.Value, e.Discipline.Value, e.Note,
                e.Anchor.HasValue ? e.Anchor.Value.Value : null))
            .ToList();

    public static List<Domain.Threads.ThreadEvidence> To(List<ThreadEvidenceSnap> snaps) =>
        snaps
            .Select(e => Domain.Threads.ThreadEvidence.Create(
                new WorkItemId(e.Work), new DisciplineId(e.Discipline), e.Note,
                e.Anchor.HasValue ? new BlockId(e.Anchor.Value) : null).Value)
            .ToList();
}

public sealed record AwardSnap(string Title, string Issuer, DateOnly ReceivedOn, string? Note, string? Url);

/// <summary>
/// Disciplines and evidence default to empty rather than being required, so a row written before
/// they existed still reads: an unattributed skill is the old behaviour, not a corrupt one.
/// </summary>
public sealed record SkillSnap(
    Guid Technology, SkillTier Tier, string? Note, SkillLevel? Level,
    IReadOnlyList<Guid>? Disciplines = null, IReadOnlyList<Guid>? Evidence = null);
public sealed record AuthorSnap(string DisplayName, string? Email, Guid? UserId, string? Context);
public sealed record TargetSnap(TargetKind Kind, Guid? WorkItemId, string? Face = null);
public sealed record PaletteSnap(string Background, string Surface, string Text, string MutedText, string Accent, string Border);
public sealed record FontSnap(string Name, FontFallback Fallback);
public sealed record MotionTokensSnap(int SmallMs, int MediumMs, int LargeMs, EasingSnap Easing, MotionIntensity Intensity);

public static class PortfolioMap
{
    public static ProfileSnap From(Profile p) =>
        new(p.FullName, p.Headline, p.Bio, p.Avatar?.Value, p.Location, p.Availability, p.AvailabilityNote, p.ResponseTime);

    public static Profile To(ProfileSnap s) =>
        Profile.Create(s.FullName, s.Headline, s.Bio,
            s.Avatar is null ? null : new MediaId(s.Avatar.Value),
            s.Location, s.Availability, s.AvailabilityNote, s.ResponseTime).Value;

    public static ContactSnap From(ContactInfo c) =>
        new(c.Email.Value, c.Phone?.Value, c.BookingUrl?.Value,
            c.Links.Select(l => new SocialSnap(l.Kind, l.Label, l.Url.Value)).ToList());

    public static ContactInfo To(ContactSnap s) =>
        ContactInfo.Create(
            EmailAddress.Create(s.Email).Value,
            s.Links.Select(l => SocialLink.Create(l.Kind, WebUrl.Create(l.Url).Value, l.Label).Value).ToList(),
            s.Phone is null ? null : PhoneNumber.Create(s.Phone).Value,
            s.BookingUrl is null ? null : WebUrl.Create(s.BookingUrl).Value).Value;

    /// <summary>
    /// A filter on its own, for the one place that holds a filter outside a section: a share link.
    /// The snapshot type is shared rather than duplicated, so a filter written by a section and a
    /// filter written by a link are the same document.
    /// </summary>
    public static WorkFilterSnap From(Domain.Work.WorkFilter f) =>
        new(f.Facets.ToList(),
            f.Disciplines.Select(d => d.Value).ToList(),
            f.Tags.Select(t => t.Value).ToList());

    public static Domain.Work.WorkFilter To(WorkFilterSnap f) =>
        Domain.Work.WorkFilter.Create(
            f.Facets,
            f.Disciplines.Select(d => new Domain.Common.DisciplineId(d)).ToList(),
            f.Tags.Select(t => new Domain.Common.TagId(t)).ToList()).Value;

    public static PitchSnap From(Domain.Sharing.Pitch p) => new(p.Headline, p.Bio);

    public static Domain.Sharing.Pitch To(PitchSnap p) =>
        Domain.Sharing.Pitch.Create(p.Headline, p.Bio).Value;

    public static SectionSnap From(PortfolioSection s) =>
        new(s.Kind, s.Key.Value, s.Order, s.IsVisible, s.CustomTitle,
            new WorkFilterSnap(
                s.Filter.Facets.ToList(),
                s.Filter.Disciplines.Select(d => d.Value).ToList(),
                s.Filter.Tags.Select(t => t.Value).ToList()),
            CompositionMap.From(s.Layout), CompositionMap.From(s.Motion), CompositionMap.From(s.Style),
            CompositionMap.From(s.Lens), CompositionMap.From(s.Card),
            s.Faces is { Count: > 0 } faces ? faces.Select(f => f.Value).ToList() : null);

    public static PortfolioSection To(SectionSnap s) =>
        new(s.Kind, Domain.Common.Slug.Create(s.Key).Value, s.Order, s.IsVisible, s.CustomTitle,
            Domain.Work.WorkFilter.Create(
                s.Filter.Facets,
                s.Filter.Disciplines.Select(d => new Domain.Common.DisciplineId(d)).ToList(),
                s.Filter.Tags.Select(t => new Domain.Common.TagId(t)).ToList()).Value,
            CompositionMap.To(s.Layout), CompositionMap.To(s.Motion), CompositionMap.To(s.Style),
            CompositionMap.To(s.Lens), CompositionMap.To(s.Card),
            s.Faces?.Select(f => Domain.Common.Slug.Create(f).Value).ToList());

    public static ExperienceSnap From(ExperienceEntry e) =>
        new(e.Role, e.Company, ContentMap.From(e.Period), e.Summary, e.Type, e.Highlights, e.CompanyUrl?.Value,
            e.Disciplines.Select(d => d.Value).ToList(), e.Logo?.Value, e.Location,
            e.Technologies.Select(t => t.Value).ToList());

    public static ExperienceEntry To(ExperienceSnap s) =>
        ExperienceEntry.Create(s.Role, s.Company, ContentMap.To(s.Period), s.Summary, s.Type, s.Highlights,
            s.CompanyUrl is null ? null : WebUrl.Create(s.CompanyUrl).Value,
            Fields(s.Disciplines), s.Logo is null ? null : new MediaId(s.Logo.Value), s.Location,
            (s.Technologies ?? Array.Empty<Guid>()).Select(t => new Domain.Common.TechnologyId(t)).ToList()).Value;

    public static EducationSnap From(EducationEntry e) =>
        new(e.Institution, e.Program, ContentMap.From(e.Period), e.Description,
            e.Disciplines.Select(d => d.Value).ToList(), e.Logo?.Value);

    public static EducationEntry To(EducationSnap s) =>
        EducationEntry.Create(s.Institution, s.Program, ContentMap.To(s.Period), s.Description,
            Fields(s.Disciplines), s.Logo is null ? null : new MediaId(s.Logo.Value)).Value;

    public static CertificateSnap From(CertificateEntry c) =>
        new(c.Title, c.Issuer, c.IssuedOn, c.CredentialUrl?.Value, c.Image?.Value,
            c.Disciplines.Select(d => d.Value).ToList(), c.CredentialId);

    public static CertificateEntry To(CertificateSnap s) =>
        CertificateEntry.Create(s.Title, s.Issuer, s.IssuedOn,
            s.CredentialUrl is null ? null : WebUrl.Create(s.CredentialUrl).Value,
            s.Image is null ? null : new MediaId(s.Image.Value),
            Fields(s.Disciplines), s.CredentialId).Value;

    /// <summary>A stored discipline list, absent on every document written before the field
    /// existed.</summary>
    private static IReadOnlyList<Domain.Common.DisciplineId> Fields(IReadOnlyList<Guid>? ids) =>
        (ids ?? Array.Empty<Guid>()).Select(d => new Domain.Common.DisciplineId(d)).ToList();

    public static LanguageSnap From(LanguageSkill l) => new(l.Name, l.Proficiency);
    public static LanguageSkill To(LanguageSnap s) => LanguageSkill.Create(s.Name, s.Proficiency).Value;

    public static ProfessionSnap From(Profession p) =>
        new(p.Slug.Value, p.Title, p.Headline, p.Disciplines.Select(d => d.Value).ToList(), p.IsDefault,
            p.ShortLabel, p.Lens?.ToString(), p.Bio);
    public static Profession To(ProfessionSnap s) =>
        Profession.Create(Slug.Create(s.Slug).Value, s.Title, s.Headline,
            s.Disciplines.Select(d => new DisciplineId(d)).ToList(), s.IsDefault, s.ShortLabel,
            Enum.TryParse<Folio.Domain.Sharing.AudienceLens>(s.Lens, out var lens) ? lens : null, s.Bio).Value;

    public static AwardSnap From(AwardEntry a) =>
        new(a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value);

    public static AwardEntry To(AwardSnap s) =>
        AwardEntry.Create(s.Title, s.Issuer, s.ReceivedOn, s.Note,
            s.Url is null ? null : WebUrl.Create(s.Url).Value).Value;

    public static SkillSnap From(SkillEmphasis s) =>
        new(s.Technology.Value, s.Tier, s.Note, s.Level,
            s.Disciplines.Select(d => d.Value).ToList(),
            s.Evidence.Select(e => e.Value).ToList());
    public static SkillEmphasis To(SkillSnap s) =>
        SkillEmphasis.Create(new TechnologyId(s.Technology), s.Tier, s.Note, s.Level,
            (s.Disciplines ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList(),
            (s.Evidence ?? Array.Empty<Guid>()).Select(e => new WorkItemId(e)).ToList()).Value;

    public static AuthorSnap From(Author a) => new(a.DisplayName, a.Email?.Value, a.UserId?.Value, a.Context);
    public static Author To(AuthorSnap s) =>
        Author.Create(s.DisplayName,
            s.Email is null ? null : EmailAddress.Create(s.Email).Value,
            s.UserId is null ? null : new UserId(s.UserId.Value),
            s.Context).Value;

    public static TargetSnap From(FeedbackTarget t) => new(t.Kind, t.WorkItemId?.Value, t.Face);
    public static FeedbackTarget To(TargetSnap s) =>
        s.Kind == TargetKind.WorkItem
            ? FeedbackTarget.ForWorkItem(new WorkItemId(s.WorkItemId!.Value))
            : FeedbackTarget.ForPortfolio(s.Face);

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static PaletteSnap From(ThemePalette p) =>
        new(Hex(p.Background), Hex(p.Surface), Hex(p.Text), Hex(p.MutedText), Hex(p.Accent), Hex(p.Border));

    public static ThemePalette To(PaletteSnap s) =>
        ThemePalette.Create(
            Color.FromHex(s.Background).Value, Color.FromHex(s.Surface).Value, Color.FromHex(s.Text).Value,
            Color.FromHex(s.MutedText).Value, Color.FromHex(s.Accent).Value, Color.FromHex(s.Border).Value).Value;

    public static FontSnap From(FontFamily f) => new(f.Name, f.Fallback);
    public static FontFamily To(FontSnap s) => FontFamily.Create(s.Name, s.Fallback).Value;

    public static MotionTokensSnap From(MotionTokens m) =>
        new(m.Small.Milliseconds, m.Medium.Milliseconds, m.Large.Milliseconds, CompositionMap.From(m.Easing), m.Intensity);

    public static MotionTokens To(MotionTokensSnap s) =>
        MotionTokens.Create(
            Domain.Composition.Duration.Create(s.SmallMs).Value,
            Domain.Composition.Duration.Create(s.MediumMs).Value,
            Domain.Composition.Duration.Create(s.LargeMs).Value,
            CompositionMap.To(s.Easing), s.Intensity).Value;
}
