using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// Audits the assembled EF model. This is the layer that has produced the most expensive bugs
/// in this project — an id without a converter, a concurrency token duplicated across a TPH
/// hierarchy — because none of them are visible in the code that declares them.
/// </summary>
public static class EfModelRules
{
    public static void Run(FolioAppFactory app)
    {
        Check.Section("EF model / mapping completeness");

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var model = db.Model;

        var entities = model.GetEntityTypes().ToList();
        Check.True(entities.Count >= 14, $"{entities.Count} entity types in the model");

        var keyless = entities.Where(e => e.FindPrimaryKey() is null).Select(e => e.ClrType.Name).ToList();
        Check.True(keyless.Count == 0,
            "every entity has a primary key" + (keyless.Count == 0 ? "" : $" — missing on {string.Join(", ", keyless)}"));

        // Reaching this line is itself the assertion: resolving FolioDbContext builds and
        // validates the model, which is exactly what failed on the first real run when TagId
        // had no converter. The checks below then verify the parts validation does not cover.
        Check.True(true, "the EF model builds and validates — every property has a store mapping");

        var idProperties = entities
            .SelectMany(e => e.GetProperties())
            .Where(p => p.ClrType.Name.EndsWith("Id", StringComparison.Ordinal) && p.ClrType.IsValueType && !p.ClrType.IsPrimitive)
            .ToList();
        var withoutConverter = idProperties
            .Where(p => p.GetValueConverter() is null)
            .Select(p => $"{p.DeclaringType.ClrType.Name}.{p.Name}")
            .ToList();
        Check.True(withoutConverter.Count == 0,
            $"all {idProperties.Count} strongly-typed id properties convert to a store type"
            + (withoutConverter.Count == 0 ? "" : $" — missing: {string.Join(", ", withoutConverter)}"));

        Check.Section("EF model / invariants of the mapping itself");

        var roots = entities.Where(e => e.BaseType is null
                                        && typeof(IHasDomainEvents).IsAssignableFrom(e.ClrType)).ToList();
        var withoutToken = roots
            .Where(e => e.FindProperty(ConcurrencyStampInterceptor.PropertyName) is null)
            .Select(e => e.ClrType.Name)
            .ToList();
        Check.True(withoutToken.Count == 0,
            $"all {roots.Count} aggregate roots carry a concurrency token"
            + (withoutToken.Count == 0 ? "" : $" — missing on {string.Join(", ", withoutToken)}"));

        var derived = entities.Where(e => e.BaseType is not null).ToList();
        var duplicated = derived
            .Where(e => e.GetDeclaredProperties().Any(p => p.Name == ConcurrencyStampInterceptor.PropertyName))
            .Select(e => e.ClrType.Name)
            .ToList();
        Check.True(duplicated.Count == 0,
            "no derived TPH type redeclares the token"
            + (duplicated.Count == 0 ? "" : $" — duplicated on {string.Join(", ", duplicated)}"));

        Check.Section("EF model / indexes on the hot paths");

        var work = model.FindEntityType(typeof(Folio.Domain.Work.WorkItem))!;
        var workIndexes = work.GetIndexes()
            .Select(i => string.Join("+", i.Properties.Select(p => p.Name)))
            .ToList();
        Check.True(workIndexes.Any(i => i.Contains("PortfolioId") && i.Contains("State") && i.Contains("PublishedAt")),
            $"the public work list is covered by an index (found: {string.Join(" | ", workIndexes)})");

        var feedback = model.FindEntityType(typeof(Folio.Domain.Feedbacks.Feedback))!;
        Check.True(feedback.GetIndexes().Any(i => i.Properties.Any(p => p.Name == "Status")),
            "the moderation queue is covered by an index");

        var portfolio = model.FindEntityType(typeof(Folio.Domain.Portfolios.Portfolio))!;
        Check.True(portfolio.GetIndexes().Any(i => i.IsUnique && i.Properties.Any(p => p.Name == "Slug")),
            "portfolio slugs are unique at the database level, not just in a handler");

        Check.Section("EF model / aggregates know each other only by id");

        // ARCHITECTURE 05 makes this a decision and states its price: no referential integrity in
        // the database, so deletion is protected entirely by ReferenceGuard in application code.
        // The decision is defensible; what is not defensible is losing it by accident. A single
        // HasOne written for convenience turns two aggregates into one transactional boundary, and
        // nothing about that shows up until a delete somewhere else starts cascading.
        //
        // The five projection tables are the stated exception, and a real exception rather than a
        // grudging one: they are a persistence detail of the item they index, not a relationship
        // between aggregates, so they carry a genuine foreign key with ON DELETE CASCADE. A
        // projection cannot be allowed to outlive the row it describes.
        var projectionOwners = new[]
        {
            "WorkItemFacetRow", "WorkItemDisciplineRow", "WorkItemTagRow",
            "WorkItemTechnologyRow", "WorkItemToolRow", "WorkItemBlockRow",
        };

        var keys = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys().Select(fk => (Owner: e.ClrType.Name, Key: fk)))
            .ToList();

        var betweenAggregates = keys
            .Where(k => !projectionOwners.Contains(k.Owner, StringComparer.Ordinal))
            .Select(k => $"{k.Owner} -> {k.Key.PrincipalEntityType.ClrType.Name}")
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Check.True(betweenAggregates.Count == 0,
            betweenAggregates.Count == 0
                ? $"no foreign key crosses an aggregate boundary ({keys.Count} exist, all from projections)"
                : "these foreign keys make two aggregates one transactional boundary - "
                  + string.Join(", ", betweenAggregates));

        var projectionKeys = keys.Where(k => projectionOwners.Contains(k.Owner, StringComparer.Ordinal)).ToList();

        Check.True(projectionKeys.Count == projectionOwners.Length,
            $"each of the {projectionOwners.Length} projection tables has its foreign key "
            + $"(found {projectionKeys.Count})");

        var notCascading = projectionKeys
            .Where(k => k.Key.DeleteBehavior != Microsoft.EntityFrameworkCore.DeleteBehavior.Cascade)
            .Select(k => $"{k.Owner} ({k.Key.DeleteBehavior})")
            .ToList();

        Check.True(notCascading.Count == 0,
            notCascading.Count == 0
                ? "and deletes cascade, so an index cannot survive what it describes"
                : "these projections would outlive their work item - " + string.Join(", ", notCascading));
    }
}
