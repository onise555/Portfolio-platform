using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Site;
using Folio.Domain.Work;

namespace Folio.Application.Site;

// Site settings, redirects and presets: the management layer. All owner-only, all scoped to a
// portfolio, and all things that previously required a deploy to change.

public sealed record GetSiteSettingsQuery(Guid ActorId, Guid PortfolioId) : IQuery<SiteSettingsDto>;

public sealed record UpdateSiteSettingsCommand(
    Guid ActorId, Guid PortfolioId, string SiteName,
    string? DefaultMetaTitle, string? DefaultMetaDescription,
    Guid? DefaultOgImageId, Guid? FaviconId,
    string Robots, bool IndexingEnabled, string? CanonicalHost, string TimeZone,
    // Null leaves the switch as it is, so a client that predates it cannot turn the assistant off
    // by omission.
    bool? AssistantEnabled = null) : ICommand<bool>;

public sealed record ListRedirectsQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<RedirectDto>>;

public sealed record CreateRedirectCommand(
    Guid ActorId, Guid PortfolioId, string FromPath, string ToPath, int StatusCode) : ICommand<Guid>;

public sealed record UpdateRedirectCommand(
    Guid ActorId, Guid RedirectId, string ToPath, int StatusCode) : ICommand<bool>;

public sealed record DeleteRedirectCommand(Guid ActorId, Guid RedirectId) : ICommand<bool>;

/// <summary>
/// Public. Asked on a miss, and the only thing that counts a hit - which is what makes the count
/// mean "somebody actually followed this" rather than "somebody once opened the admin".
/// </summary>
public sealed record ResolveRedirectQuery(string PortfolioSlug, string FromPath) : IQuery<RedirectDto>;

public sealed record ListSpecPresetsQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<SpecPresetDto>>;

public sealed record CreateSpecPresetCommand(
    Guid ActorId, Guid PortfolioId, string Name, string Kind, string Spec) : ICommand<Guid>;

public sealed record UpdateSpecPresetCommand(
    Guid ActorId, Guid PresetId, string Name, string Spec) : ICommand<bool>;

public sealed record DeleteSpecPresetCommand(Guid ActorId, Guid PresetId) : ICommand<bool>;

public sealed class GetSiteSettingsHandler : IQueryHandler<GetSiteSettingsQuery, SiteSettingsDto>
{
    private readonly ISiteSettingsRepository _settings;
    private readonly IPortfolioRepository _portfolios;

    public GetSiteSettingsHandler(ISiteSettingsRepository settings, IPortfolioRepository portfolios)
    {
        _settings = settings;
        _portfolios = portfolios;
    }

    public async Task<Result<SiteSettingsDto>> Handle(GetSiteSettingsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<SiteSettingsDto>.Fail(portfolio.Error);

        var settings = await _settings.ForPortfolio(portfolio.Value.Id, ct);

        // A portfolio with no settings row yet answers with its defaults rather than a 404. The
        // row is created on the first save; asking what the site is called before anybody has
        // said should give the honest answer, not an error.
        return Result<SiteSettingsDto>.Ok(settings is null
            ? new SiteSettingsDto(portfolio.Value.Profile.FullName, null, null, null, null,
                nameof(RobotsPolicy.Allow), true, null, "UTC", AssistantEnabled: true)
            : SiteMapper.FromDomain(settings));
    }
}

public sealed class UpdateSiteSettingsHandler : ICommandHandler<UpdateSiteSettingsCommand, bool>
{
    private readonly ISiteSettingsRepository _settings;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UpdateSiteSettingsHandler(
        ISiteSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _settings = settings;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateSiteSettingsCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<bool>.Fail(portfolio.Error);

        var robots = Mapping.ToEnum<RobotsPolicy>(c.Robots, "site.robots");
        if (robots.IsFailure) return Result<bool>.Fail(robots.Error);

        // Created on first write rather than alongside the portfolio: a settings row that existed
        // before anybody wanted one would be a row full of guesses.
        var settings = await _settings.ForPortfolio(portfolio.Value.Id, ct);
        if (settings is null)
        {
            var created = SiteSettings.Create(portfolio.Value.Id, c.SiteName);
            if (created.IsFailure) return Result<bool>.Fail(created.Error);

            settings = created.Value;
            _settings.Add(settings);
        }
        else
        {
            var renamed = settings.Rename(c.SiteName);
            if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);
        }

        var defaults = settings.UpdateDefaults(
            c.DefaultMetaTitle, c.DefaultMetaDescription,
            c.DefaultOgImageId is null ? null : new MediaId(c.DefaultOgImageId.Value),
            c.FaviconId is null ? null : new MediaId(c.FaviconId.Value));
        if (defaults.IsFailure) return Result<bool>.Fail(defaults.Error);

        var indexing = settings.UpdateIndexing(robots.Value, c.IndexingEnabled, c.CanonicalHost);
        if (indexing.IsFailure) return Result<bool>.Fail(indexing.Error);

        var zone = settings.SetTimeZone(c.TimeZone);
        if (zone.IsFailure) return Result<bool>.Fail(zone.Error);

        if (c.AssistantEnabled is { } assistant) settings.SetAssistant(assistant);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class ListRedirectsHandler : IQueryHandler<ListRedirectsQuery, IReadOnlyList<RedirectDto>>
{
    private readonly IRedirectRepository _redirects;
    private readonly IPortfolioRepository _portfolios;

    public ListRedirectsHandler(IRedirectRepository redirects, IPortfolioRepository portfolios)
    {
        _redirects = redirects;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<RedirectDto>>> Handle(ListRedirectsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<RedirectDto>>.Fail(portfolio.Error);

        var all = await _redirects.ListByPortfolio(portfolio.Value.Id, ct);

        // Least used first: the list exists to be pruned, and the rows nobody has followed are
        // the ones worth looking at.
        return Result<IReadOnlyList<RedirectDto>>.Ok(all
            .OrderBy(r => r.HitCount)
            .ThenBy(r => r.FromPath, StringComparer.Ordinal)
            .Select(SiteMapper.FromDomain)
            .ToList());
    }
}

/// <summary>
/// The redirects the system wrote when a slug changed - the portfolio's and its pieces' - which
/// the owner's list never showed, so an owner could not see why an old address still worked.
/// Separate from <see cref="ListRedirectsQuery"/> rather than mixed into it with a flag: those
/// rows are edited and deleted from that list, and these may be neither.
/// </summary>
public sealed record ListSystemRedirectsQuery(Guid ActorId, Guid PortfolioId)
    : IQuery<IReadOnlyList<SystemRedirectDto>>;

public sealed class ListSystemRedirectsHandler
    : IQueryHandler<ListSystemRedirectsQuery, IReadOnlyList<SystemRedirectDto>>
{
    private readonly ISlugRedirectStore _store;
    private readonly IPortfolioRepository _portfolios;

    public ListSystemRedirectsHandler(ISlugRedirectStore store, IPortfolioRepository portfolios)
    {
        _store = store;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<SystemRedirectDto>>> Handle(ListSystemRedirectsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<SystemRedirectDto>>.Fail(portfolio.Error);

        return Result<IReadOnlyList<SystemRedirectDto>>.Ok(await _store.List(portfolio.Value.Slug.Value, ct));
    }
}

public sealed class CreateRedirectHandler : ICommandHandler<CreateRedirectCommand, Guid>
{
    private readonly IRedirectRepository _redirects;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CreateRedirectHandler(
        IRedirectRepository redirects, IPortfolioRepository portfolios,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _redirects = redirects;
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(CreateRedirectCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var redirect = Redirect.Create(portfolio.Value.Id, c.FromPath, c.ToPath, c.StatusCode, _clock);
        if (redirect.IsFailure) return Result<Guid>.Fail(redirect.Error);

        // Checked here for a readable conflict; the unique index is what holds it against two
        // requests arriving together.
        if (await _redirects.ForPath(portfolio.Value.Id, redirect.Value.FromPath, ct) is not null)
            return Result<Guid>.Fail(new Error("redirect.taken", "That path already redirects somewhere."));

        _redirects.Add(redirect.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(redirect.Value.Id.Value);
    }
}

public sealed class UpdateRedirectHandler : ICommandHandler<UpdateRedirectCommand, bool>
{
    private readonly IRedirectRepository _redirects;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UpdateRedirectHandler(
        IRedirectRepository redirects, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _redirects = redirects;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateRedirectCommand c, CancellationToken ct)
    {
        var redirect = await SiteAccess.RedirectForOwner(_redirects, _portfolios, c.RedirectId, c.ActorId, ct);
        if (redirect.IsFailure) return Result<bool>.Fail(redirect.Error);

        var retargeted = redirect.Value.Retarget(c.ToPath, c.StatusCode);
        if (retargeted.IsFailure) return Result<bool>.Fail(retargeted.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteRedirectHandler : ICommandHandler<DeleteRedirectCommand, bool>
{
    private readonly IRedirectRepository _redirects;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public DeleteRedirectHandler(
        IRedirectRepository redirects, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _redirects = redirects;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteRedirectCommand c, CancellationToken ct)
    {
        var redirect = await SiteAccess.RedirectForOwner(_redirects, _portfolios, c.RedirectId, c.ActorId, ct);
        if (redirect.IsFailure) return Result<bool>.Fail(redirect.Error);

        _redirects.Remove(redirect.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class ResolveRedirectHandler : IQueryHandler<ResolveRedirectQuery, RedirectDto>
{
    private readonly IRedirectRepository _redirects;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public ResolveRedirectHandler(
        IRedirectRepository redirects, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _redirects = redirects;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<RedirectDto>> Handle(ResolveRedirectQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null) return Result<RedirectDto>.Fail(ApplicationErrors.PortfolioNotFound);

        // The aggregate's own normaliser, not a copy of it: the lookup has to spell the path
        // exactly as the write did. Null means no stored row could ever carry this path.
        var path = Redirect.NormalisePath(q.FromPath);
        var redirect = path is null ? null : await _redirects.ForPath(portfolio.Id, path, ct);

        if (redirect is null) return Result<RedirectDto>.Fail(ApplicationErrors.RedirectNotFound);

        var hit = redirect.RecordHit();
        if (hit.IsFailure) return Result<RedirectDto>.Fail(hit.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<RedirectDto>.Ok(SiteMapper.FromDomain(redirect));
    }
}

public sealed class ListSpecPresetsHandler : IQueryHandler<ListSpecPresetsQuery, IReadOnlyList<SpecPresetDto>>
{
    private readonly ISpecPresetRepository _presets;
    private readonly IPortfolioRepository _portfolios;

    public ListSpecPresetsHandler(ISpecPresetRepository presets, IPortfolioRepository portfolios)
    {
        _presets = presets;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<SpecPresetDto>>> Handle(ListSpecPresetsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<SpecPresetDto>>.Fail(portfolio.Error);

        var all = await _presets.ListByPortfolio(portfolio.Value.Id, ct);

        return Result<IReadOnlyList<SpecPresetDto>>.Ok(all
            .OrderBy(p => p.Kind)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(SiteMapper.FromDomain)
            .ToList());
    }
}

public sealed class CreateSpecPresetHandler : ICommandHandler<CreateSpecPresetCommand, Guid>
{
    private readonly ISpecPresetRepository _presets;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CreateSpecPresetHandler(
        ISpecPresetRepository presets, IPortfolioRepository portfolios,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _presets = presets;
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(CreateSpecPresetCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var kind = Mapping.ToEnum<SpecPresetKind>(c.Kind, "preset.kind");
        if (kind.IsFailure) return Result<Guid>.Fail(kind.Error);

        var preset = SpecPreset.Create(portfolio.Value.Id, c.Name, kind.Value, c.Spec, _clock);
        if (preset.IsFailure) return Result<Guid>.Fail(preset.Error);

        _presets.Add(preset.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(preset.Value.Id.Value);
    }
}

public sealed class UpdateSpecPresetHandler : ICommandHandler<UpdateSpecPresetCommand, bool>
{
    private readonly ISpecPresetRepository _presets;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UpdateSpecPresetHandler(
        ISpecPresetRepository presets, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _presets = presets;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateSpecPresetCommand c, CancellationToken ct)
    {
        var preset = await SiteAccess.PresetForOwner(_presets, _portfolios, c.PresetId, c.ActorId, ct);
        if (preset.IsFailure) return Result<bool>.Fail(preset.Error);

        var updated = preset.Value.Update(c.Name, c.Spec);
        if (updated.IsFailure) return Result<bool>.Fail(updated.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteSpecPresetHandler : ICommandHandler<DeleteSpecPresetCommand, bool>
{
    private readonly ISpecPresetRepository _presets;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public DeleteSpecPresetHandler(
        ISpecPresetRepository presets, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _presets = presets;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteSpecPresetCommand c, CancellationToken ct)
    {
        var preset = await SiteAccess.PresetForOwner(_presets, _portfolios, c.PresetId, c.ActorId, ct);
        if (preset.IsFailure) return Result<bool>.Fail(preset.Error);

        // Nothing references a preset. Applying one copies its values, so deleting it cannot
        // break a section that used it - which is the whole reason it copies rather than links.
        _presets.Remove(preset.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

internal static class SiteAccess
{
    public static async Task<Result<Redirect>> RedirectForOwner(
        IRedirectRepository redirects, IPortfolioRepository portfolios,
        Guid redirectId, Guid actorId, CancellationToken ct)
    {
        var redirect = await redirects.GetById(new RedirectId(redirectId), ct);
        if (redirect is null) return Result<Redirect>.Fail(ApplicationErrors.RedirectNotFound);

        var portfolio = await portfolios.GetById(redirect.PortfolioId, ct);
        if (portfolio is null) return Result<Redirect>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != actorId) return Result<Redirect>.Fail(ApplicationErrors.PortfolioForbidden);

        return Result<Redirect>.Ok(redirect);
    }

    public static async Task<Result<SpecPreset>> PresetForOwner(
        ISpecPresetRepository presets, IPortfolioRepository portfolios,
        Guid presetId, Guid actorId, CancellationToken ct)
    {
        var preset = await presets.GetById(new SpecPresetId(presetId), ct);
        if (preset is null) return Result<SpecPreset>.Fail(ApplicationErrors.PresetNotFound);

        var portfolio = await portfolios.GetById(preset.PortfolioId, ct);
        if (portfolio is null) return Result<SpecPreset>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != actorId) return Result<SpecPreset>.Fail(ApplicationErrors.PortfolioForbidden);

        return Result<SpecPreset>.Ok(preset);
    }
}

public static class SiteMapper
{
    public static SiteSettingsDto FromDomain(SiteSettings s) =>
        new(s.SiteName, s.DefaultMetaTitle, s.DefaultMetaDescription,
            s.DefaultOgImage?.Value, s.Favicon?.Value,
            s.Robots.ToString(), s.IndexingEnabled, s.CanonicalHost, s.TimeZone, s.AssistantEnabled);

    public static RedirectDto FromDomain(Redirect r) =>
        new(r.Id.Value, r.FromPath, r.ToPath, r.StatusCode, r.CreatedAt, r.HitCount);

    public static SpecPresetDto FromDomain(SpecPreset p) =>
        new(p.Id.Value, p.Name, p.Kind.ToString(), p.Spec, p.CreatedAt);
}

/// <summary>The site settings a visitor's page honours, for a published portfolio.</summary>
public sealed record GetPublicSiteQuery(string PortfolioSlug) : IQuery<PublicSiteDto>;

public sealed class GetPublicSiteHandler : IQueryHandler<GetPublicSiteQuery, PublicSiteDto>
{
    private readonly ISiteSettingsRepository _settings;
    private readonly IPortfolioRepository _portfolios;
    private readonly IMediaAssetRepository _media;
    private readonly ITurnstileVerifier _turnstile;
    private readonly IIntegrationStatus _integrations;

    public GetPublicSiteHandler(ISiteSettingsRepository settings, IPortfolioRepository portfolios, IMediaAssetRepository media,
        ITurnstileVerifier turnstile, IIntegrationStatus integrations)
    {
        _settings = settings;
        _portfolios = portfolios;
        _media = media;
        _turnstile = turnstile;
        _integrations = integrations;
    }

    public async Task<Result<PublicSiteDto>> Handle(GetPublicSiteQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<PublicSiteDto>.Fail(ApplicationErrors.PortfolioNotFound);

        // The same test the CV request itself applies, so the form and the route cannot disagree.
        var cvByEmail = Notifications.ChannelAvailability
            .Require(_integrations, Domain.Notifications.Channel.Email).IsSuccess;

        var s = await _settings.ForPortfolio(portfolio.Id, ct);
        if (s is null)
            return Result<PublicSiteDto>.Ok(new PublicSiteDto(portfolio.Profile.FullName, null, null,
                nameof(RobotsPolicy.Allow), true, null, true, null, null, _turnstile.SiteKey, cvByEmail));

        var wanted = new[] { s.Favicon, s.DefaultOgImage }.OfType<MediaId>().ToHashSet();
        var media = (await MediaRefs.Resolve(_media, wanted, ct)).ToDictionary(m => m.Id);

        return Result<PublicSiteDto>.Ok(new PublicSiteDto(
            s.SiteName, s.DefaultMetaTitle, s.DefaultMetaDescription,
            s.Robots.ToString(), s.IndexingEnabled, s.CanonicalHost, s.AssistantEnabled,
            s.Favicon is { } f ? media.GetValueOrDefault(f.Value) : null,
            s.DefaultOgImage is { } o ? media.GetValueOrDefault(o.Value) : null,
            _turnstile.SiteKey, cvByEmail, s.TimeZone));
    }
}
