using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Infrastructure.Content;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A deleted work item is let go of everywhere its id was written down.
///
/// <para>Three JSON collections hold a <c>WorkItemId</c>. The delete handler trimmed the showcase
/// and nothing trimmed the other two, so a skill went on claiming evidence that no longer existed
/// and a share link went on highlighting a page that answered nothing. Neither a foreign key nor
/// the reference guard could have caught it: both live inside JSON columns.</para>
/// </summary>
public static class ReferenceCleanupTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("References / a deleted work item is forgotten everywhere");

        PortfolioId portfolioId;
        WorkItemId deleted;
        WorkItemId kept;

        await using (var db = harness.NewContext())
        {
            var owner = User.Register(
                EmailAddress.Create("cleanup@example.com").Value, "Owner", UserRole.Owner, clock).Value;

            var portfolio = Portfolio.Create(
                owner.Id, Slug.Create("cleanup").Value,
                Profile.Create("Owner", "Developer").Value,
                ContactInfo.Create(EmailAddress.Create("cleanup@example.com").Value).Value).Value;

            deleted = WorkItemId.New();
            kept = WorkItemId.New();

            // One skill citing both items. The surviving id has to still be there afterwards, or
            // the cleanup would be indistinguishable from wiping the field.
            Check.Ok(portfolio.ReplaceSkillEmphases(new[]
            {
                SkillEmphasis.Create(
                    TechnologyId.New(), SkillTier.Primary, "Two pieces prove it", SkillLevel.Advanced,
                    evidence: new[] { deleted, kept }).Value,
            }, clock), "a skill cites two work items as evidence");

            // Expired on purpose. ShareLink.Update refuses an expiry in the past, so a cleanup
            // written as an edit would have skipped exactly the links most likely to be forgotten.
            var link = ShareLink.Create(
                portfolio.Id, "For a studio", clock.UtcNow.AddDays(1), clock,
                highlighted: new[] { deleted, kept }).Value;

            Check.Ok(link.Link.Revoke(clock), "and a revoked share link highlights the same two");

            db.Users.Add(owner);
            db.Portfolios.Add(portfolio);
            db.ShareLinks.Add(link.Link);
            await db.SaveChangesAsync();

            portfolioId = portfolio.Id;
        }

        await using (var db = harness.NewContext())
        {
            var handler = new WorkItemDeletedReferenceCleanup(
                db, clock, NullLogger<WorkItemDeletedReferenceCleanup>.Instance);

            await handler.Handle(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(WorkItemDeleted),
                Payload = JsonStore.WriteObject(
                    new WorkItemDeleted(deleted, portfolioId, clock.UtcNow)),
            }, CancellationToken.None);
        }

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            var evidence = portfolio.Skills.SelectMany(s => s.Evidence).ToList();

            Check.True(!evidence.Contains(deleted),
                "the skill stops citing evidence that no longer exists");
            Check.True(evidence.Contains(kept),
                "while the piece that does still exist is still cited - this is a release, not a wipe");

            var link = await db.ShareLinks.FirstAsync(l => l.PortfolioId == portfolioId);

            Check.True(!link.Highlighted.Contains(deleted),
                "the share link stops highlighting it, revoked and expired links included");
            Check.True(link.Highlighted.Contains(kept),
                "and keeps highlighting the one that remains");
        }

        // At-least-once delivery means this handler meets the same message twice. Dropping an id
        // that is already gone must change nothing rather than throw or rewrite the row.
        await using (var db = harness.NewContext())
        {
            var handler = new WorkItemDeletedReferenceCleanup(
                db, clock, NullLogger<WorkItemDeletedReferenceCleanup>.Instance);

            await handler.Handle(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(WorkItemDeleted),
                Payload = JsonStore.WriteObject(
                    new WorkItemDeleted(deleted, portfolioId, clock.UtcNow)),
            }, CancellationToken.None);

            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            Check.True(portfolio.Skills.SelectMany(s => s.Evidence).Contains(kept),
                "and running it a second time is a no-op, which at-least-once requires");
        }
    }
}
