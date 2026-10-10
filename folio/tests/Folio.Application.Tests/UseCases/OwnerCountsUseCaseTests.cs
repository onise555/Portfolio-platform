using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Portfolios;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Pages;
using Folio.Domain.Sharing;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The admin sidebar's numbers: one read that counts what the six list screens would, says null
/// for parked deliveries to anybody who is not an administrator, and tells a stranger nothing.
/// </summary>
public static class OwnerCountsUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var admin = Some.User().WithEmail("counts-admin@example.com").AsRole(UserRole.Administrator).Build();
        var owner = Some.User().WithEmail("counts-owner@example.com").Build();
        var stranger = Some.User().WithEmail("counts-stranger@example.com").Build();
        foreach (var u in new[] { admin, owner, stranger }) w.Users.Items[u.Id] = u;

        var mine = Some.Portfolio().OwnedBy(admin.Id).At("counts").Published(w.Clock).Build();
        var theirs = Some.Portfolio().OwnedBy(owner.Id).At("counts-other").Build();
        w.Portfolios.Items[mine.Id] = mine;
        w.Portfolios.Items[theirs.Id] = theirs;

        Check.Section("Counts / what the sidebar shows beside its entries");
        Seed(w, admin.Id, mine.Id, theirs.Id, owner.Id);

        var outbox = new TwoParked();
        var binned = Some.WorkItem().In(mine.Id).Titled("An old idea").At("old-idea").Build();
        Check.Ok(binned.Bin(w.Clock), "a fourth piece goes to the bin");
        w.Work.Items[binned.Id] = binned;

        var erased = Some.User().WithEmail("counts-erased@example.com").Build();
        erased.Erase();
        w.Users.Items[erased.Id] = erased;

        var counts = new GetOwnerCountsHandler(w.Portfolios, w.Work, w.Binned, w.Media, w.Pages, w.Feedback, w.Links,
            w.Users, outbox, w.Clock);

        var asAdmin = await counts.Handle(new GetOwnerCountsQuery(admin.Id.Value, mine.Id.Value), default);
        Check.Ok(asAdmin, "the owner reads the counts");
        Check.True(asAdmin.Value is { Work: 3, Media: 4, Pages: 2 },
            $"three pieces, four files and two pages - nobody else's ({asAdmin.Value.Work}, {asAdmin.Value.Media}, {asAdmin.Value.Pages})");
        Check.True(asAdmin.Value.Binned == 1, $"and the piece in the bin is counted there, not among the work ({asAdmin.Value.Binned})");
        Check.True(asAdmin.Value.InboxWaiting == 1, "the inbox counts what waits for a decision, not what was decided");
        Check.True(asAdmin.Value.ShareLinksActive == 1, "a revoked link and an expired one are not live");
        Check.True(asAdmin.Value.DeliveriesParked == 2 && outbox.Asked == OutboxView.Parked,
            "and an administrator sees the parked deliveries, counted from the parked view");
        Check.True(asAdmin.Value.Users == 3,
            $"and the accounts that can sign in, a deleted one left out - the number beside Users ({asAdmin.Value.Users})");

        var asOwner = await counts.Handle(new GetOwnerCountsQuery(owner.Id.Value, theirs.Id.Value), default);
        Check.True(asOwner.IsSuccess && asOwner.Value is { Work: 1, DeliveriesParked: null, Users: null },
            "an owner who is not an administrator gets their own counts and null for the deliveries and the accounts");

        Check.Fails(await counts.Handle(new GetOwnerCountsQuery(stranger.Id.Value, mine.Id.Value), default),
            "portfolio.forbidden", "a stranger is refused, as every owner read refuses one");
    }

    /// Three pieces, four files, two pages, a waiting note and a decided one, three links of which one is live.
    private static void Seed(TestWorld w, UserId admin, PortfolioId mine, PortfolioId theirs, UserId owner)
    {

        foreach (var (title, slug) in new[] { ("Signal Loss", "signal-loss"), ("Relay", "relay"), ("Ledger", "ledger") })
        {
            var piece = Some.WorkItem().In(mine).Titled(title).At(slug).Build();
            w.Work.Items[piece.Id] = piece;
        }
        var elsewhere = Some.WorkItem().In(theirs).Titled("Not mine").At("not-mine").Build();
        w.Work.Items[elsewhere.Id] = elsewhere;

        for (var i = 0; i < 4; i++)
        {
            var asset = MediaAsset.Create(admin, MediaKind.Image, $"counts/{i}.png", "A still").Value;
            w.Media.Items[asset.Id] = asset;
        }
        var notMyFile = MediaAsset.Create(owner, MediaKind.Image, "counts/other.png", "Theirs").Value;
        w.Media.Items[notMyFile.Id] = notMyFile;

        var privacy = Page.Create(mine, PageKind.Privacy, Slug.Create("privacy").Value, "Privacy").Value;
        var uses = Page.Create(mine, PageKind.Uses, Slug.Create("uses").Value, "Uses").Value;
        w.Pages.Items[privacy.Id] = privacy;
        w.Pages.Items[uses.Id] = uses;

        Feedback Note(string body) => Feedback.Submit(mine, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(),
            FeedbackKind.Testimonial, Author.Create("Nino", EmailAddress.Create("nino@example.com").Value).Value,
            Rating.Create(5).Value, FeedbackBody.Create(body).Value, w.Clock).Value;
        var waiting = Note("Delivered the pipeline on time, and explained every decision.");
        var decided = Note("The storyboards for Signal Loss were the clearest I have seen.");
        Check.Ok(decided.Reject("Not for the site."), "one testimonial is declined, so it no longer waits");
        w.Feedback.Items[waiting.Id] = waiting;
        w.Feedback.Items[decided.Id] = decided;

        var live = ShareLink.Create(mine, "For Lumen Studio", w.Clock.UtcNow.AddDays(14), w.Clock).Value.Link;
        var revoked = ShareLink.Create(mine, "Withdrawn", w.Clock.UtcNow.AddDays(14), w.Clock).Value.Link;
        var expiring = ShareLink.Create(mine, "One day only", w.Clock.UtcNow.AddDays(1), w.Clock).Value.Link;
        Check.Ok(revoked.Revoke(w.Clock), "one link is revoked");
        foreach (var l in new[] { live, revoked, expiring }) w.Links.Items[l.Id] = l;
        w.Clock.Advance(TimeSpan.FromDays(2));
    }

    private sealed class TwoParked : IOutboxReader
    {
        public OutboxView? Asked { get; private set; }

        public Task<Page<OutboxMessageDto>> List(OutboxView view, PageRequest page, CancellationToken ct)
        {
            Asked = view;
            return Task.FromResult(new Page<OutboxMessageDto>(Array.Empty<OutboxMessageDto>(), 2, page.Number, page.Size));
        }
    }
}
