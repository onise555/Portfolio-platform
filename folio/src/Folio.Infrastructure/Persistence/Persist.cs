using System.Globalization;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Notifications;
using Folio.Domain.Pages;
using Folio.Domain.Portfolios;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.Domain.Threads;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence;

public static class Persist
{
    public static readonly ValueConverter<Domain.Users.PasswordHash?, string?> PasswordHash =
        new ValueConverter<Domain.Users.PasswordHash?, string?>(
            v => v == null ? null : v.Value,
            v => v == null ? null : Domain.Users.PasswordHash.FromHashed(v).Value);

    /// <summary>
    /// A nullable <c>WebUrl</c> as a plain column. Needed the moment one appears outside a JSON
    /// payload: without a converter EF treats the value object as an entity and fails to find a
    /// constructor it can bind.
    /// </summary>
    public static readonly ValueConverter<WebUrl?, string?> OptionalUrl =
        new ValueConverter<WebUrl?, string?>(
            v => v == null ? null : v.Value,
            v => v == null ? null : WebUrl.Create(v).Value);

    public static readonly ValueConverter<Slug, string> Slug =
        new ValueConverter<Slug, string>(v => v.Value, v => Domain.Common.Slug.Create(v).Value);

    public static readonly ValueConverter<EmailAddress, string> Email =
        new ValueConverter<EmailAddress, string>(v => v.Value, v => EmailAddress.Create(v).Value);

    public static readonly ValueConverter<ShareToken, string> Token =
        new ValueConverter<ShareToken, string>(v => v.Hash, v => ShareToken.FromStoredHash(v).Value);

    public static readonly ValueConverter<Rating, int> Rating =
        new ValueConverter<Rating, int>(v => v.Value, v => Domain.Feedbacks.Rating.Create(v).Value);

    public static readonly ValueConverter<FeedbackBody, string> Body =
        new ValueConverter<FeedbackBody, string>(v => v.Value, v => FeedbackBody.Create(v).Value);

    public static readonly ValueConverter<Profile, string> Profile =
        new ValueConverter<Profile, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<ProfileSnap>(v)));

    public static readonly ValueConverter<ContactInfo, string> Contact =
        new ValueConverter<ContactInfo, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<ContactSnap>(v)));

    public static readonly ValueConverter<FeedbackPolicy, string> Policy =
        new ValueConverter<FeedbackPolicy, string>(
            v => JsonStore.Write(v),
            v => JsonStore.Read<FeedbackPolicy>(v));

    public static readonly ValueConverter<CvSettings, string> CvSettings =
        new ValueConverter<CvSettings, string>(
            v => JsonStore.Write(CvSettingsMap.From(v)),
            v => CvSettingsMap.To(JsonStore.Read<List<CvLensSnap>>(v)));

    public static readonly ValueConverter<Author, string> Author =
        new ValueConverter<Author, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<AuthorSnap>(v)));

    public static readonly ValueConverter<FeedbackOrigin, string> Origin =
        new ValueConverter<FeedbackOrigin, string>(
            v => JsonStore.Write(v),
            v => string.IsNullOrWhiteSpace(v) ? FeedbackOrigin.Unknown : JsonStore.Read<FeedbackOrigin>(v));

    public static readonly ValueConverter<FeedbackTarget, string> Target =
        new ValueConverter<FeedbackTarget, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<TargetSnap>(v)));

    public static readonly ValueConverter<OwnerReply?, string?> Reply =
        new ValueConverter<OwnerReply?, string?>(
            v => v == null ? null : JsonStore.Write(v),
            v => v == null ? null : JsonStore.Read<OwnerReply>(v));

    public static readonly ValueConverter<SeoMetadata, string> Seo =
        new ValueConverter<SeoMetadata, string>(
            v => JsonStore.Write(ContentMap.From(v)),
            v => ContentMap.To(JsonStore.Read<SeoSnap>(v)));

    public static readonly ValueConverter<Domain.Work.WorkFilter, string> Filter =
        new ValueConverter<Domain.Work.WorkFilter, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<WorkFilterSnap>(v)));

    public static readonly ValueConverter<Domain.Sharing.Pitch, string> Pitch =
        new ValueConverter<Domain.Sharing.Pitch, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<PitchSnap>(v)));

    public static readonly ValueConverter<DateRange, string> Period =
        new ValueConverter<DateRange, string>(
            v => JsonStore.Write(ContentMap.From(v)),
            v => ContentMap.To(JsonStore.Read<DateRangeSnap>(v)));

    public static readonly ValueConverter<LayoutSpec?, string?> Layout =
        new ValueConverter<LayoutSpec?, string?>(
            v => v == null ? null : JsonStore.Write(CompositionMap.From(v)),
            v => v == null ? null : CompositionMap.To(JsonStore.Read<LayoutSnap>(v)));

    public static readonly ValueConverter<List<ContentBlock>, string> Blocks =
        new ValueConverter<List<ContentBlock>, string>(
            v => JsonStore.Write(v.Select(b => ContentMap.From(b)).ToList()),
            v => JsonStore.Read<List<BlockSnap>>(v).Select(b => ContentMap.To(b)).ToList());

    public static readonly ValueConverter<List<WorkFacet>, string> Facets =
        new ValueConverter<List<WorkFacet>, string>(
            v => JsonStore.Write(v.Select(f => FacetMap.From(f)).ToList()),
            v => JsonStore.Read<List<FacetSnap>>(v).Select(f => FacetMap.To(f)).ToList());

    public static readonly ValueConverter<List<DisciplineId>, string> Disciplines =
        new ValueConverter<List<DisciplineId>, string>(
            v => JsonStore.Write(v.Select(d => d.Value).ToList()),
            v => JsonStore.Read<List<Guid>>(v).Select(g => new DisciplineId(g)).ToList());

    public static readonly ValueConverter<List<MediaCollectionItem>, string> CollectionItems =
        new ValueConverter<List<MediaCollectionItem>, string>(
            v => JsonStore.Write(v.Select(i => new CollectionItemSnap(i.Media.Value, i.Order)).ToList()),
            v => JsonStore.Read<List<CollectionItemSnap>>(v)
                .Select(i => new MediaCollectionItem(new MediaId(i.Media), i.Order)).ToList());

    /// <summary>
    /// The transcript, stored as one JSON column. A turn is only ever read with its conversation
    /// and never queried on its own, so a table of rows would buy a join and nothing else.
    /// </summary>
    public static readonly ValueConverter<List<ConversationTurn>, string> Turns =
        new ValueConverter<List<ConversationTurn>, string>(
            v => JsonStore.Write(v.Select(t => new TurnSnap(t.Order, t.Role.ToString(), t.Text, t.At, t.Citations == null ? null : t.Citations.ToList())).ToList()),
            v => JsonStore.Read<List<TurnSnap>>(v)
                .Select(t => new ConversationTurn(
                    t.Order, Enum.Parse<TurnRole>(t.Role), t.Text, t.At, t.Citations)).ToList());

    public static readonly ValueConverter<PendingAction?, string?> Pending =
        new ValueConverter<PendingAction?, string?>(
            v => v == null ? null : JsonStore.Write(new ActionSnap(v.Tool, v.Arguments, v.RequestedAt)),
            v => v == null ? null : Rehydrate(JsonStore.Read<ActionSnap>(v)));

    private static PendingAction Rehydrate(ActionSnap snap) =>
        new(snap.Tool, snap.Arguments, snap.RequestedAt);

    public static readonly ValueConverter<List<ProfileTranslation>, string> ProfileTranslations =
        new ValueConverter<List<ProfileTranslation>, string>(
            v => JsonStore.Write(v.Select(t => new ProfileTranslationSnap(
                t.Language, t.Headline, t.Bio, t.AvailabilityNote,
                t.SectionTitles.ToDictionary(kv => kv.Key, kv => kv.Value),
                t.Faces.ToDictionary(kv => kv.Key, kv => new FaceTranslationSnap(kv.Value.Headline, kv.Value.Bio)),
                t.ResponseTime, t.Location)).ToList()),
            v => JsonStore.Read<List<ProfileTranslationSnap>>(v)
                .Select(t => new ProfileTranslation(t.Language, t.Headline, t.Bio, t.AvailabilityNote,
                    t.SectionTitles ?? new Dictionary<string, string>())
                {
                    Faces = (t.Faces ?? new Dictionary<string, FaceTranslationSnap>())
                        .ToDictionary(kv => kv.Key, kv => new FaceTranslation(kv.Value.Headline, kv.Value.Bio), StringComparer.Ordinal),
                    ResponseTime = t.ResponseTime,
                    Location = t.Location,
                }).ToList());

    public static readonly ValueConverter<List<PageTranslation>, string> PageTranslations =
        new ValueConverter<List<PageTranslation>, string>(
            v => JsonStore.Write(v.Select(t => new PageTranslationSnap(
                t.Language, t.Title, t.Blocks.Select(b => ContentMap.From(b)).ToList())).ToList()),
            v => JsonStore.Read<List<PageTranslationSnap>>(v)
                .Select(t => new PageTranslation(t.Language, t.Title,
                    t.Blocks.Select(b => ContentMap.To(b)).ToList())).ToList());

    public static readonly ValueConverter<List<ThreadTranslation>, string> ThreadTranslations =
        new ValueConverter<List<ThreadTranslation>, string>(
            v => JsonStore.Write(v.Select(t => new ThreadTranslationSnap(t.Language, t.Title, t.Claim)).ToList()),
            v => JsonStore.Read<List<ThreadTranslationSnap>>(v)
                .Select(t => new ThreadTranslation(t.Language, t.Title, t.Claim)).ToList());

    public static readonly ValueConverter<List<BlockTranslation>, string> BlockTranslations =
        new ValueConverter<List<BlockTranslation>, string>(
            v => JsonStore.Write(v.Select(t => new PageTranslationSnap(
                t.Language, string.Empty, t.Blocks.Select(b => ContentMap.From(b)).ToList())).ToList()),
            v => JsonStore.Read<List<PageTranslationSnap>>(v)
                .Select(t => new BlockTranslation(t.Language,
                    t.Blocks.Select(b => ContentMap.To(b)).ToList())).ToList());

    public static readonly ValueConverter<List<Translation>, string> Translations =
        new ValueConverter<List<Translation>, string>(
            v => JsonStore.Write(v.Select(t => new TranslationSnap(t.Language, t.Title, t.Summary)).ToList()),
            v => JsonStore.Read<List<TranslationSnap>>(v)
                .Select(t => new Translation(t.Language, t.Title, t.Summary)).ToList());

    /// <summary>
    /// The notification settings row's one JSON column: the rules, the phone and the browsers.
    ///
    /// <para>Written through helper methods rather than inline lambdas: a value converter is
    /// compiled as an expression tree, and expression trees admit neither null-propagation nor
    /// pattern matching. Keeping the logic in ordinary methods is the only way to write it
    /// readably.</para>
    ///
    /// <para>The column held a bare list of preferences before the two addresses joined it. The
    /// reader tells the shapes apart by their first character, so every row written before
    /// still reads - with no phone and no browsers, which is what those rows meant.</para>
    /// </summary>
    public static readonly ValueConverter<NotificationDocument, string> NotificationDocument =
        new ValueConverter<NotificationDocument, string>(
            v => WriteDocument(v),
            v => ReadDocument(v));

    /// <summary>
    /// Equal when they store the same, snapshotted by a round trip through the store shape. The
    /// aggregate composes the document on every read of its property, so reference equality
    /// would report every loaded row as changed.
    /// </summary>
    public static ValueComparer<NotificationDocument> NotificationDocumentComparer =>
        new ValueComparer<NotificationDocument>(
            (a, b) => a == null ? b == null : b != null && WriteDocument(a) == WriteDocument(b),
            v => WriteDocument(v).GetHashCode(StringComparison.Ordinal),
            v => ReadDocument(WriteDocument(v)));

    private static string WriteDocument(NotificationDocument document) =>
        JsonStore.Write(new NotificationDocumentSnap(
            PreferenceSnaps(document.Preferences),
            document.PhoneNumber,
            document.PushSubscriptions
                .Select(s => new PushSubscriptionSnap(s.Id.Value, s.Endpoint, s.P256dh, s.Auth, s.AddedAt))
                .ToList()));

    private static NotificationDocument ReadDocument(string json)
    {
        if (json.TrimStart().StartsWith('['))
            return new NotificationDocument(
                Preferences(JsonStore.Read<List<PreferenceSnap>>(json)), null, Array.Empty<PushSubscription>());

        var snap = JsonStore.Read<NotificationDocumentSnap>(json);

        return new NotificationDocument(
            Preferences(snap.Preferences),
            snap.PhoneNumber,
            snap.PushSubscriptions
                .Select(s => new PushSubscription(new PushSubscriptionId(s.Id), s.Endpoint, s.P256dh, s.Auth, s.AddedAt))
                .ToList());
    }

    private static List<PreferenceSnap> PreferenceSnaps(IReadOnlyList<NotificationPreference> preferences) =>
        preferences.Select(p => new PreferenceSnap(
            p.Kind.ToString(),
            p.Channels.Select(c => c.ToString()).ToList(),
            p.QuietHours == null ? null : p.QuietHours.From.ToString("HH:mm"),
            p.QuietHours == null ? null : p.QuietHours.To.ToString("HH:mm"),
            p.MinimumUrgency.ToString())).ToList();

    private static List<NotificationPreference> Preferences(List<PreferenceSnap> snaps) =>
        snaps.Select(p => new NotificationPreference(
                Enum.Parse<NotificationKind>(p.Kind),
                p.Channels.Select(Enum.Parse<Channel>).ToList(),
                p.QuietFrom == null || p.QuietTo == null
                    ? null
                    : new QuietHours(TimeOnly.Parse(p.QuietFrom, CultureInfo.InvariantCulture),
                        TimeOnly.Parse(p.QuietTo, CultureInfo.InvariantCulture)),
                Enum.Parse<Urgency>(p.MinimumUrgency)))
            .ToList();

    public static readonly ValueConverter<List<Passkey>, string> Passkeys =
        new ValueConverter<List<Passkey>, string>(
            v => WritePasskeys(v),
            v => ReadPasskeys(v));

    private static string WritePasskeys(List<Passkey> passkeys) =>
        JsonStore.Write(passkeys.Select(p => new PasskeySnap(
            Convert.ToBase64String(p.CredentialId),
            Convert.ToBase64String(p.PublicKey),
            p.SignCount, p.AaGuid, p.Name, p.CreatedAt, p.LastUsedAt)).ToList());

    /// <summary>
    /// Rehydrated through the domain factory like every other snapshot, so a row that violates an
    /// invariant throws on load rather than entering the system quietly. The sign count and last
    /// use are then replayed, because they are history rather than construction arguments.
    /// </summary>
    private static List<Passkey> ReadPasskeys(string json) =>
        JsonStore.Read<List<PasskeySnap>>(json)
            .Select(p =>
            {
                var passkey = Passkey.Create(
                    Convert.FromBase64String(p.CredentialId),
                    Convert.FromBase64String(p.PublicKey),
                    p.SignCount, p.AaGuid, p.Name, p.CreatedAt).Value;

                if (p.LastUsedAt is { } used) passkey.RecordUse(p.SignCount, used);

                return passkey;
            })
            .ToList();

    /// <summary>
    /// The pipeline's record on an asset - status, reason, ladder - in the column that used to
    /// hold the ladder alone.
    ///
    /// <para>Reads both shapes. A row written before the status existed is a bare JSON array, and
    /// it is read as the state the old code implied: an image with no variants is still waiting,
    /// anything with a ladder is done. Nothing has to be migrated for the column to mean the new
    /// thing, and the first save after a read writes the new shape.</para>
    /// </summary>
    public static readonly ValueConverter<MediaRendition, string> MediaRendition =
        new ValueConverter<MediaRendition, string>(
            v => JsonStore.Write(new MediaRenditionSnap(
                v.Status, v.Reason,
                v.Variants.Select(x => new MediaVariantSnap(x.Format, x.Width, x.StorageKey, x.Bytes)).ToList())),
            v => ReadRendition(v));

    public static readonly ValueComparer<MediaRendition> MediaRenditionComparer =
        new ValueComparer<MediaRendition>(
            (a, b) => a == null ? b == null : b != null && SameRendition(a, b),
            v => HashCode.Combine(v.Status, v.Reason, v.Variants.Count),
            v => v);

    private static bool SameRendition(MediaRendition a, MediaRendition b) =>
        a.Status == b.Status
        && a.Reason == b.Reason
        && a.Variants.Count == b.Variants.Count
        && a.Variants.Zip(b.Variants).All(pair =>
            pair.First.Format == pair.Second.Format
            && pair.First.Width == pair.Second.Width
            && pair.First.StorageKey == pair.Second.StorageKey
            && pair.First.Bytes == pair.Second.Bytes);

    private static MediaRendition ReadRendition(string json)
    {
        // The shape written before the status existed.
        if (json.TrimStart().StartsWith('['))
        {
            var ladder = ReadLadder(JsonStore.Read<List<MediaVariantSnap>>(json));
            return ladder.Count > 0
                ? Folio.Domain.Media.MediaRendition.Served(ladder)
                : Folio.Domain.Media.MediaRendition.Pending();
        }

        var snap = JsonStore.Read<MediaRenditionSnap>(json);
        return new MediaRendition(snap.Status, snap.Reason, ReadLadder(snap.Variants));
    }

    private static List<MediaVariant> ReadLadder(List<MediaVariantSnap> snaps) =>
        snaps.Select(x => MediaVariant.Create(x.Format, x.Width, x.StorageKey, x.Bytes).Value).ToList();

    private sealed record MediaRenditionSnap(MediaStatus Status, string? Reason, List<MediaVariantSnap> Variants);

    public static readonly ValueConverter<List<TagId>, string> Tags =
        new ValueConverter<List<TagId>, string>(
            v => JsonStore.Write(v.Select(t => t.Value).ToList()),
            v => JsonStore.Read<List<Guid>>(v).Select(g => new TagId(g)).ToList());

    public static readonly ValueConverter<List<TechnologyId>, string> TechIds =
        new ValueConverter<List<TechnologyId>, string>(
            v => JsonStore.Write(v.Select(t => t.Value).ToList()),
            v => JsonStore.Read<List<Guid>>(v).Select(g => new TechnologyId(g)).ToList());

    public static readonly ValueConverter<List<ToolId>, string> ToolIds =
        new ValueConverter<List<ToolId>, string>(
            v => JsonStore.Write(v.Select(t => t.Value).ToList()),
            v => JsonStore.Read<List<Guid>>(v).Select(g => new ToolId(g)).ToList());

    public static readonly ValueConverter<List<MediaId>, string> MediaIds =
        new ValueConverter<List<MediaId>, string>(
            v => JsonStore.Write(v.Select(t => t.Value).ToList()),
            v => JsonStore.Read<List<Guid>>(v).Select(g => new MediaId(g)).ToList());

    public static readonly ValueConverter<List<WorkItemId>, string> WorkIds =
        new ValueConverter<List<WorkItemId>, string>(
            v => JsonStore.Write(v.Select(t => t.Value).ToList()),
            v => JsonStore.Read<List<Guid>>(v).Select(g => new WorkItemId(g)).ToList());

    public static readonly ValueConverter<List<PortfolioSection>, string> Sections =
        new ValueConverter<List<PortfolioSection>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<SectionSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<ExperienceEntry>, string> Experience =
        new ValueConverter<List<ExperienceEntry>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<ExperienceSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<EducationEntry>, string> Education =
        new ValueConverter<List<EducationEntry>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<EducationSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<Domain.Threads.ThreadEvidence>, string> ThreadEvidence =
        new ValueConverter<List<Domain.Threads.ThreadEvidence>, string>(
            v => JsonStore.Write(ThreadMap.From(v)),
            v => ThreadMap.To(JsonStore.Read<List<ThreadEvidenceSnap>>(v)));

    public static readonly ValueConverter<List<int>, string> Ints =
        new ValueConverter<List<int>, string>(
            v => JsonStore.Write(v),
            v => JsonStore.Read<List<int>>(v));

    public static readonly ValueConverter<List<CaptionTrack>, string> Captions =
        new ValueConverter<List<CaptionTrack>, string>(
            v => JsonStore.Write(v.Select(x => new CaptionSnap(x.Language, x.Label, x.StorageKey)).ToList()),
            v => JsonStore.Read<List<CaptionSnap>>(v).Select(x => CaptionTrack.Create(x.Language, x.Label, x.StorageKey).Value).ToList());

    private sealed record CaptionSnap(string Language, string Label, string StorageKey);

    /// <summary>Who helps on a portfolio; the account and when the owner added them.</summary>
    public static readonly ValueConverter<List<Collaborator>, string> Collaborators =
        new ValueConverter<List<Collaborator>, string>(
            v => JsonStore.Write(v.Select(c => new CollaboratorSnap(c.User.Value, c.AddedAt)).ToList()),
            v => JsonStore.Read<List<CollaboratorSnap>>(v).Select(c => new Collaborator(new UserId(c.User), c.AddedAt)).ToList());

    public static readonly ValueConverter<List<AwardEntry>, string> Awards =
        new ValueConverter<List<AwardEntry>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<AwardSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<CertificateEntry>, string> Certificates =
        new ValueConverter<List<CertificateEntry>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<CertificateSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<LanguageSkill>, string> Languages =
        new ValueConverter<List<LanguageSkill>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<LanguageSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<Profession>, string> Professions =
        new ValueConverter<List<Profession>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<ProfessionSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<List<SkillEmphasis>, string> Skills =
        new ValueConverter<List<SkillEmphasis>, string>(
            v => JsonStore.Write(v.Select(x => PortfolioMap.From(x)).ToList()),
            v => JsonStore.Read<List<SkillSnap>>(v).Select(x => PortfolioMap.To(x)).ToList());

    public static readonly ValueConverter<ThemePalette, string> Palette =
        new ValueConverter<ThemePalette, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<PaletteSnap>(v)));

    public static readonly ValueConverter<ThemePalette?, string?> PaletteOptional =
        new ValueConverter<ThemePalette?, string?>(
            v => v == null ? null : JsonStore.Write(PortfolioMap.From(v)),
            v => v == null ? null : PortfolioMap.To(JsonStore.Read<PaletteSnap>(v)));

    public static readonly ValueConverter<FontFamily, string> Font =
        new ValueConverter<FontFamily, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<FontSnap>(v)));

    public static readonly ValueConverter<TypeScale, string> TypeScaleConv =
        new ValueConverter<TypeScale, string>(
            v => JsonStore.Write(v.SizesPx),
            v => TypeScale.Create(JsonStore.Read<List<int>>(v)).Value);

    public static readonly ValueConverter<SpacingScale, string> SpacingConv =
        new ValueConverter<SpacingScale, string>(
            v => JsonStore.Write(v.StepsPx),
            v => SpacingScale.Create(JsonStore.Read<List<int>>(v)).Value);

    public static readonly ValueConverter<RadiusScale, string> RadiusConv =
        new ValueConverter<RadiusScale, string>(
            v => JsonStore.Write(v.StepsPx),
            v => RadiusScale.Create(JsonStore.Read<List<int>>(v)).Value);

    public static readonly ValueConverter<MotionTokens, string> Motion =
        new ValueConverter<MotionTokens, string>(
            v => JsonStore.Write(PortfolioMap.From(v)),
            v => PortfolioMap.To(JsonStore.Read<MotionTokensSnap>(v)));

    public static ValueComparer<List<T>> ListComparer<T>() =>
        new ValueComparer<List<T>>(
            (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
            v => v.Count,
            v => v.ToList());
}
