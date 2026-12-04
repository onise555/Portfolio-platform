using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;

namespace Folio.Application.Contracts;

public static class EngagementProjection
{
    public static FeedbackPublicDto ToPublic(Feedback f) =>
        new(f.Id.Value, f.Kind.ToString(), f.Author.DisplayName, f.Author.Context,
            f.Rating?.Value, f.Body.Value, f.SubmittedAt, f.Target.WorkItemId?.Value,
            f.Reply is null ? null : new OwnerReplyDto(f.Reply.Text, f.Reply.At));

    public static FeedbackAdminDto ToAdmin(Feedback f) => ToAdmin(f, null);

    /// <summary>With the title of the piece the feedback is about, which only a list resolves in one read.</summary>
    public static FeedbackAdminDto ToAdmin(Feedback f, string? workTitle, string? faceTitle = null) =>
        new(ToPublic(f), f.Status.ToString(), f.Source.ToString(), f.Author.Email?.Value, f.RejectionReason,
            f.ConsentedAt, f.ConsentText, f.Screening?.ToString(), f.ScreeningNote, f.ScreenedAt,
            f.Origin.Country, f.Origin.ReferrerHost, f.Origin.Page,
            f.PublishedAt, f.ModeratedAt, f.ModeratedBy?.Value,
            // Withdrawn is rejected after having been published: the status is the same, the
            // history is not, and the owner answering "why did my testimonial disappear" needs it.
            f.Status == ModerationStatus.Rejected && f.PublishedAt is not null,
            workTitle, f.ConversationId?.Value, f.HandledAt, f.Answer, f.AnsweredAt, f.Target.Face, faceTitle);

    /// <summary>
    /// The title of the face a note is about, as the owner named it, from the portfolio the caller
    /// has already read; the slug when the face has since been removed, null when it names none.
    /// </summary>
    public static string? FaceTitle(Domain.Portfolios.Portfolio portfolio, Feedback f) =>
        f.Target.Face is { } slug
            ? portfolio.Professions.FirstOrDefault(p => string.Equals(p.Slug.Value, slug, StringComparison.Ordinal))?.Title ?? slug
            : null;

    public static ShareLinkDto ToDto(ShareLink l, bool isActive) =>
        new(l.Id.Value, l.Label, l.Lens.ToString(), l.IntroMessage,
            l.Highlighted.Select(h => h.Value).ToList(), l.CreatedAt, l.ExpiresAt,
            l.RevokedAt, l.ViewCount, l.LastViewedAt, isActive,
            l.IncludesDrafts, l.ScopedTo?.Value,
            l.Focus?.Value, l.CreatedBy?.Value, l.PrivateNote,
            l.Pitch.Headline, l.Pitch.Bio, WorkFilterMapper.FromDomain(l.Filter));

    public static MediaAssetDto ToDto(MediaAsset m) => ToDto(m, null);

    /// <summary>With the usage count, which only the single read pays for.</summary>
    public static MediaAssetDto ToDto(MediaAsset m, int? usages) =>
        new(m.Id.Value, m.Kind.ToString(), m.StorageKey, m.AltText, m.Width, m.Height,
            m.FocalX, m.FocalY, m.DurationMs, m.Placeholder, m.Bytes, m.ContentType,
            m.Variants.Select(v => new MediaVariantDto(
                v.Format.ToString(), v.Width, v.StorageKey, v.Bytes)).ToList(),
            m.Status.ToString(), m.StatusReason,
            m.Title, m.OriginalFileName, m.Checksum, m.License, m.Attribution,
            usages,
            m.Poster?.Value,
            m.Captions.Select(c => new CaptionTrackDto(c.Language, c.Label, $"/media/{c.StorageKey}")).ToList());

    public static TechnologyDto ToDto(Technology t) =>
        new(t.Id.Value, t.Name, t.Category.ToString(), t.Icon, t.WebsiteUrl?.Value, t.Slug.Value, t.Order, t.Mark?.Value);

    public static ToolDto ToDto(Tool t) =>
        new(t.Id.Value, t.Name, t.Category.ToString(), t.Slug.Value, t.Icon, t.WebsiteUrl?.Value, t.Order, t.Mark?.Value);

    public static UserDto ToDto(User u) =>
        new(u.Id.Value, u.Email.Value, u.DisplayName, u.Role.ToString(), u.Status.ToString(),
            u.RegisteredAt, u.SuspensionReason, u.LastSignInAt, u.LockedUntil);

    public static AccountDto ToAccount(User u) =>
        new(u.Id.Value, u.Email.Value, u.DisplayName, u.Role.ToString(), u.Status.ToString(),
            u.TwoFactorEnabled, u.PasswordHash is not null, u.TimeZone, u.Locale, u.Avatar?.Value,
            u.RegisteredAt, u.LastSignInAt, u.RecoveryCodesLeft, u.PasswordChangedAt, u.TwoFactorEnabledAt,
            u.EmailConfirmedAt, u.PendingEmail?.Value);

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static PaletteDto ToDto(ThemePalette p) =>
        new(Hex(p.Background), Hex(p.Surface), Hex(p.Text), Hex(p.MutedText), Hex(p.Accent), Hex(p.Border));

    public static ThemeDto ToDto(PresentationProfile t) =>
        new(t.Id.Value, t.PortfolioId.Value, t.Name,
            ToDto(t.Light), t.Dark is null ? null : ToDto(t.Dark),
            new FontDto(t.Heading.Name, t.Heading.Fallback.ToString()),
            new FontDto(t.Body.Name, t.Body.Fallback.ToString()),
            t.TypeScale.SizesPx, t.Spacing.StepsPx, t.Radius.StepsPx,
            new MotionTokensDto(t.Motion.Small.Milliseconds, t.Motion.Medium.Milliseconds,
                t.Motion.Large.Milliseconds, t.Motion.Easing.Kind.ToString(), t.Motion.Intensity.ToString()),
            t.DefaultScheme.ToString(), t.PrimaryFill.ToString());
}
