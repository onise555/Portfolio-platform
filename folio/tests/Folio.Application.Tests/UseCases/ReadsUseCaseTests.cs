using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Media;
using Folio.Application.Site;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Reads the screens needed and did not have: where an asset is used, the redirects the system
/// wrote, each piece's SEO in the owner's list, and whether the CV form can work at all.
/// </summary>
public static class ReadsUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("reads-owner@example.com").Build();
        var stranger = Some.User().WithEmail("reads-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("reads").Published(w.Clock).Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        Check.Section("Media / where an asset is used");

        var asset = MediaAsset.Create(owner.Id, MediaKind.Image, "reads/cover.png", "A cover").Value;
        w.Media.Items[asset.Id] = asset;

        var places = new Places
        {
            Rows = { new UsageDto("WorkItem", Guid.NewGuid(), "Signal Loss", "coverImage") },
        };
        var usages = new ListMediaUsagesHandler(w.Media, places);

        Check.Fails(await usages.Handle(new ListMediaUsagesQuery(stranger.Id.Value, asset.Id.Value), default),
            "media.not_found", "somebody else's asset answers not-found, as every media read does");
        var listed = await usages.Handle(new ListMediaUsagesQuery(owner.Id.Value, asset.Id.Value), default);
        Check.True(listed.IsSuccess && listed.Value.Single() is { Kind: "WorkItem", Title: "Signal Loss", Field: "coverImage" }
                   && places.Asked == (ReferencedResource.Media, asset.Id.Value),
            "the owner sees the places behind the count: kind, title and field");

        Check.Section("Site / the redirects the system wrote");

        w.Redirects.Portfolios["old-reads"] = "reads";
        w.Redirects.WorkItems[("reads", "old-piece")] = "new-piece";
        var system = new ListSystemRedirectsHandler(w.Redirects, w.Portfolios);
        Check.Fails(await system.Handle(new ListSystemRedirectsQuery(stranger.Id.Value, portfolio.Id.Value), default),
            "portfolio.forbidden", "only the owner reads them");
        var written = (await system.Handle(new ListSystemRedirectsQuery(owner.Id.Value, portfolio.Id.Value), default)).Value;
        Check.True(written.Any(r => r is { Kind: "Portfolio", FromPath: "old-reads", ToPath: "reads" })
                   && written.Any(r => r is { Kind: "WorkItem", FromPath: "/work/old-piece", ToPath: "/work/new-piece" }),
            "the portfolio's own move and its piece's, as the store keeps them");

        Check.Section("Work / the owner's list carries each piece's SEO");

        var piece = Some.WorkItem().In(portfolio.Id).Titled("SEO probe").At("seo-probe").Build();
        piece.UpdateSeo(SeoMetadata.Create("A title for search", "A line for search.").Value);
        w.Work.Items[piece.Id] = piece;

        var owned = await new ListWorkItemsHandler(w.Portfolios, w.Work).Handle(
            new ListWorkItemsQuery(owner.Id.Value, portfolio.Id.Value, null, null, null, null, null), default);
        Check.True(owned.IsSuccess
                   && owned.Value.Items.Single(i => i.Id == piece.Id.Value).Seo is { MetaTitle: "A title for search" },
            "the SEO screen reads every piece's record from the list, not the portfolio export");

        Check.Section("Work / the owner's copy names its files");

        piece.SetCover(asset.Id);
        var opened = await new GetWorkItemByIdHandler(w.Work, w.Portfolios, w.Media).Handle(
            new GetWorkItemByIdQuery(owner.Id.Value, piece.Id.Value), default);
        Check.True(opened.IsSuccess && opened.Value.CoverImageId == asset.Id.Value
                   && opened.Value.Media.Any(m => m.Id == asset.Id.Value),
            "the editor's read carries the cover among its media, so it can draw it");

        Check.Section("Site / whether the CV form can work");

        var integrations = new Integrations();
        var site = new GetPublicSiteHandler(w.Settings, w.Portfolios, w.Media, new NoCheck(), integrations);
        Check.True((await site.Handle(new GetPublicSiteQuery("reads"), default)).Value.CvByEmail == false,
            "with no email configured the public site says the CV form cannot work");
        integrations.Email = true;
        Check.True((await site.Handle(new GetPublicSiteQuery("reads"), default)).Value.CvByEmail,
            "and says it can once email is configured");
    }

    private sealed class Places : IUsageReader
    {
        public List<UsageDto> Rows { get; } = new();
        public (ReferencedResource, Guid)? Asked { get; private set; }

        public Task<IReadOnlyList<UsageDto>> Find(ReferencedResource resource, Guid id, CancellationToken ct)
        {
            Asked = (resource, id);
            return Task.FromResult<IReadOnlyList<UsageDto>>(Rows);
        }
    }

    private sealed class Integrations : IIntegrationStatus
    {
        public bool Email { get; set; }

        public IntegrationsDto Read() =>
            new(new[] { new ChannelStatusDto("Email", Email) }, false, false, null);
    }

    private sealed class NoCheck : ITurnstileVerifier
    {
        public bool IsEnabled => false;
        public string? SiteKey => null;
        public Task<bool> Verify(string? token, CancellationToken ct) => Task.FromResult(true);
    }
}
