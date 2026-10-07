using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Taxonomy;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Keeping the vocabulary tidy: where an entry is used, folding a duplicate into the survivor, and
/// putting the practices in order in one call. The repointing itself is proved against SQLite in
/// the infrastructure suite; these are the use case's own refusals.
/// </summary>
public static class TaxonomyMaintenanceUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var admin = Some.User().WithEmail("tax-admin@example.com").AsRole(UserRole.Administrator).Build();
        var owner = Some.User().WithEmail("tax-owner@example.com").Build();
        w.Users.Items[admin.Id] = admin;
        w.Users.Items[owner.Id] = owner;

        var unity = Technology.Create("Unity", "unity", TechCategory.Framework).Value;
        var unity3d = Technology.Create("Unity3D", "unity3d", TechCategory.Framework).Value;
        w.Technologies.Add(unity);
        w.Technologies.Add(unity3d);

        var tag = Tag.Create("Shaders").Value;
        w.Tags.Add(tag);

        Check.Section("Taxonomy / where an entry is used");

        var places = new Places();
        var usages = new ListTaxonomyUsagesHandler(w.Users, w.Technologies, w.Tools, w.Tags, w.Disciplines, places);
        Check.Fails(await usages.Handle(new ListTaxonomyUsagesQuery(owner.Id.Value, ReferencedResource.Technology, unity.Id.Value), default),
            "user.forbidden", "the places span every portfolio, so they are an administrator's view");
        Check.Fails(await usages.Handle(new ListTaxonomyUsagesQuery(admin.Id.Value, ReferencedResource.Tool, unity.Id.Value), default),
            "tool.not_found", "a technology's id asked of the tools is not a tool");
        Check.Ok(await usages.Handle(new ListTaxonomyUsagesQuery(admin.Id.Value, ReferencedResource.Technology, unity3d.Id.Value), default),
            "an administrator reads where a technology is used");
        Check.True(places.Asked == (ReferencedResource.Technology, unity3d.Id.Value), "asked of the right kind");

        Check.Section("Taxonomy / a duplicate folded into the entry it duplicates");

        var merger = new Merger();
        var merge = new MergeTaxonomyHandler(w.Users, w.Technologies, w.Tools, w.Tags, w.Disciplines, merger, w.Uow);

        Check.Fails(await merge.Handle(new MergeTaxonomyCommand(owner.Id.Value, ReferencedResource.Technology, unity3d.Id.Value, unity.Id.Value), default),
            "user.forbidden", "only an administrator merges the shared vocabulary");
        Check.Fails(await merge.Handle(new MergeTaxonomyCommand(admin.Id.Value, ReferencedResource.Technology, unity.Id.Value, unity.Id.Value), default),
            "taxonomy.merge_self", "nothing merges into itself");
        Check.Fails(await merge.Handle(new MergeTaxonomyCommand(admin.Id.Value, ReferencedResource.Technology, Guid.NewGuid(), unity.Id.Value), default),
            "technology.not_found", "a source that does not exist is not found");
        Check.Fails(await merge.Handle(new MergeTaxonomyCommand(admin.Id.Value, ReferencedResource.Technology, unity3d.Id.Value, tag.Id.Value), default),
            "taxonomy.merge_target_not_found", "and a tag is not a technology to merge into");
        Check.True(merger.Calls == 0 && w.Technologies.Items.ContainsKey(unity3d.Id), "none of which touched anything");

        merger.Next = Result<int>.Fail(new Error("portfolio.skills_limit", "At most 15 curated skills."));
        Check.Fails(await merge.Handle(new MergeTaxonomyCommand(admin.Id.Value, ReferencedResource.Technology, unity3d.Id.Value, unity.Id.Value), default),
            "portfolio.skills_limit", "a merged list the rules refuse fails the merge with the rule's own words");
        Check.True(w.Technologies.Items.ContainsKey(unity3d.Id), "and the duplicate is still there");

        merger.Next = Result<int>.Ok(4);
        var done = await merge.Handle(new MergeTaxonomyCommand(admin.Id.Value, ReferencedResource.Technology, unity3d.Id.Value, unity.Id.Value), default);
        Check.True(done.IsSuccess && done.Value == new TaxonomyMergeDto(unity.Id.Value, 4),
            "the merge says which entry survived and how many holders now name it");
        Check.True(!w.Technologies.Items.ContainsKey(unity3d.Id) && w.Technologies.Items.ContainsKey(unity.Id),
            "the duplicate is gone and the survivor stays");

        Check.Section("Taxonomy / the practices in order, in one call");

        var film = Discipline.Create("Film", Slug.Create("film").Value, 0).Value;
        var games = Discipline.Create("Games", Slug.Create("games").Value, 1).Value;
        var code = Discipline.Create("Code", Slug.Create("code").Value, 2).Value;
        foreach (var d in new[] { film, games, code }) w.Disciplines.Add(d);

        var reorder = new ReorderDisciplinesHandler(w.Users, w.Disciplines, w.Uow);
        Check.Fails(await reorder.Handle(new ReorderDisciplinesCommand(admin.Id.Value, new[] { code.Id.Value, film.Id.Value }), default),
            "taxonomy.order_set", "a list that leaves a practice out is refused");
        Check.Fails(await reorder.Handle(new ReorderDisciplinesCommand(admin.Id.Value, new[] { code.Id.Value, code.Id.Value, film.Id.Value }), default),
            "taxonomy.order_set", "and so is one that names a practice twice");
        Check.Fails(await reorder.Handle(new ReorderDisciplinesCommand(owner.Id.Value, new[] { code.Id.Value, film.Id.Value, games.Id.Value }), default),
            "user.forbidden", "only an administrator orders the shared list");
        Check.Ok(await reorder.Handle(new ReorderDisciplinesCommand(admin.Id.Value, new[] { code.Id.Value, film.Id.Value, games.Id.Value }), default),
            "every practice once, in a new order");
        Check.True(code.Order == 0 && film.Order == 1 && games.Order == 2, "and the orders are 0, 1, 2 in that order");
    }

    private sealed class Places : IUsageReader
    {
        public (ReferencedResource, Guid)? Asked { get; private set; }

        public Task<IReadOnlyList<UsageDto>> Find(ReferencedResource resource, Guid id, CancellationToken ct)
        {
            Asked = (resource, id);
            return Task.FromResult<IReadOnlyList<UsageDto>>(Array.Empty<UsageDto>());
        }
    }

    private sealed class Merger : ITaxonomyMerger
    {
        public int Calls { get; private set; }
        public Result<int> Next { get; set; } = Result<int>.Ok(0);

        public Task<Result<int>> Repoint(ReferencedResource resource, Guid from, Guid into, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(Next);
        }
    }
}
