using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Taxonomy;
using Folio.Domain.Common;
using Folio.Domain.Media;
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

        await CountsEveryEntry(w, admin, owner, unity, unity3d);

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

        Check.Section("Taxonomy / technologies, tools and tags in order, in one call each");

        var csharp = Technology.Create("C#", "csharp", TechCategory.Language).Value;
        var angular = Technology.Create("Angular", "angular", TechCategory.Framework).Value;
        foreach (var t in new[] { csharp, angular }) w.Technologies.Add(t);
        var techs = new ReorderTechnologiesHandler(w.Users, w.Technologies, w.Uow);
        var every = w.Technologies.Items.Keys.Select(k => k.Value).ToList();
        Check.Fails(await techs.Handle(new ReorderTechnologiesCommand(admin.Id.Value, new[] { csharp.Id.Value }), default),
            "taxonomy.order_set", "a list that leaves a technology out is refused");
        Check.Fails(await techs.Handle(new ReorderTechnologiesCommand(owner.Id.Value, every), default),
            "user.forbidden", "only an administrator orders the shared list");
        var wanted = new[] { angular.Id.Value, csharp.Id.Value }.Concat(every.Where(id => id != angular.Id.Value && id != csharp.Id.Value)).ToList();
        Check.Ok(await techs.Handle(new ReorderTechnologiesCommand(admin.Id.Value, wanted), default), "every technology once, in a new order");
        Check.True(angular.Order == 0 && csharp.Order == 1, "and the first two hold 0 and 1");

        var kling = Tool.Create("Kling AI", "kling-ai", ToolCategory.AiVideo).Value;
        var resolve = Tool.Create("DaVinci Resolve", "davinci-resolve", ToolCategory.VideoEditing).Value;
        foreach (var t in new[] { kling, resolve }) w.Tools.Add(t);
        var tools = new ReorderToolsHandler(w.Users, w.Tools, w.Uow);
        var allTools = w.Tools.Items.Keys.Select(k => k.Value).ToList();
        Check.Fails(await tools.Handle(new ReorderToolsCommand(admin.Id.Value, allTools.Concat(new[] { kling.Id.Value }).ToList()), default),
            "taxonomy.order_set", "a list that names a tool twice is refused");
        var toolsWanted = new[] { resolve.Id.Value, kling.Id.Value }.Concat(allTools.Where(id => id != resolve.Id.Value && id != kling.Id.Value)).ToList();
        Check.Ok(await tools.Handle(new ReorderToolsCommand(admin.Id.Value, toolsWanted), default), "every tool once, in a new order");
        Check.True(resolve.Order == 0 && kling.Order == 1, "and the first two hold 0 and 1");

        var perf = Tag.Create("performance").Value;
        var a11y = Tag.Create("accessibility").Value;
        foreach (var t in new[] { perf, a11y }) w.Tags.Add(t);
        var tags = new ReorderTagsHandler(w.Users, w.Tags, w.Uow);
        var allTags = w.Tags.Items.Keys.Select(k => k.Value).ToList();
        Check.Fails(await tags.Handle(new ReorderTagsCommand(admin.Id.Value, Array.Empty<Guid>()), default),
            "taxonomy.order_set", "an empty list is refused while tags exist");
        var tagsWanted = new[] { a11y.Id.Value, perf.Id.Value }.Concat(allTags.Where(id => id != a11y.Id.Value && id != perf.Id.Value)).ToList();
        Check.Ok(await tags.Handle(new ReorderTagsCommand(admin.Id.Value, tagsWanted), default), "every tag once, in a new order");
        Check.True(a11y.Order == 0 && perf.Order == 1, "and the first two hold 0 and 1");

        Check.Section("Taxonomy / a mark of the owner's own");

        var logo = MediaAsset.Create(owner.Id, MediaKind.Image, "marks/csharp.png", "C# mark").Value;
        var clip = MediaAsset.Create(owner.Id, MediaKind.Video, "marks/clip.mp4", "Not a mark", durationMs: 12_000).Value;
        w.Media.Items[logo.Id] = logo;
        w.Media.Items[clip.Id] = clip;

        var present = new SetTechnologyPresentationHandler(w.Technologies, w.Users, w.Uow, w.Media);
        Check.Fails(await present.Handle(new SetTechnologyPresentationCommand(admin.Id.Value, csharp.Id.Value, null, "csharp", Guid.NewGuid()), default),
            "media.not_found", "a mark the library does not hold is refused");
        Check.Fails(await present.Handle(new SetTechnologyPresentationCommand(admin.Id.Value, csharp.Id.Value, null, "csharp", clip.Id.Value), default),
            "taxonomy.mark_kind", "a video cannot stand for a brand");
        Check.Ok(await present.Handle(new SetTechnologyPresentationCommand(admin.Id.Value, csharp.Id.Value, null, "csharp", logo.Id.Value), default),
            "an image from the library becomes the technology's mark");

        var readBack = await new GetTechnologyHandler(w.Technologies, w.Media).Handle(new GetTechnologyQuery(csharp.Id.Value), default);
        Check.True(!readBack.IsFailure && readBack.Value.MarkId == logo.Id.Value && readBack.Value.MarkUrl == "/media/marks/csharp.png",
            "the technology reads back with its mark's id and address");
        var listed = await new ListTechnologiesHandler(w.Technologies, w.Media).Handle(new ListTechnologiesQuery(), default);
        Check.True(listed.Value.Single(t => t.Id == csharp.Id.Value).MarkUrl == "/media/marks/csharp.png", "and so does the list");
        Check.True(listed.Value.Single(t => t.Id == angular.Id.Value).MarkUrl is null, "an entry without a mark has no address to give");

        var toolMark = new SetToolPresentationHandler(w.Tools, w.Users, w.Uow, w.Media);
        Check.Ok(await toolMark.Handle(new SetToolPresentationCommand(admin.Id.Value, kling.Id.Value, null, null, logo.Id.Value), default),
            "a tool takes a mark the same way");
        Check.True((await new GetToolHandler(w.Tools, w.Media).Handle(new GetToolQuery(kling.Id.Value), default)).Value.MarkUrl == "/media/marks/csharp.png",
            "and reads it back");
        Check.Ok(await present.Handle(new SetTechnologyPresentationCommand(admin.Id.Value, csharp.Id.Value, null, "csharp", null), default),
            "presentation without a mark takes it off again");
    }

    /// <summary>The number beside every row: each entry of the kind counted once, for an administrator only.</summary>
    private static async Task CountsEveryEntry(TestWorld w, User admin, User owner, Technology unity, Technology unity3d)
    {
        Check.Section("Taxonomy / how many places hold each entry");

        var counter = new Counter();
        var counts = new CountTaxonomyUsagesHandler(w.Users, w.Technologies, w.Tools, w.Tags, w.Disciplines, counter);

        Check.Fails(await counts.Handle(new CountTaxonomyUsagesQuery(owner.Id.Value, ReferencedResource.Technology), default),
            "user.forbidden", "the counts span every portfolio, so they are an administrator's view too");

        var all = await counts.Handle(new CountTaxonomyUsagesQuery(admin.Id.Value, ReferencedResource.Technology), default);
        Check.Ok(all, "an administrator reads every technology's count");
        Check.True(counter.Asked is { Resource: ReferencedResource.Technology } asked
                   && asked.Ids.Count == 2 && asked.Ids.Contains(unity.Id.Value) && asked.Ids.Contains(unity3d.Id.Value),
            "every technology is counted, and only the technologies");
        Check.True(all.Value.Count == 2 && all.Value.All(c => c.Places == 0),
            "and each comes back with its own number - none here, so all of them may be deleted");

        await counts.Handle(new CountTaxonomyUsagesQuery(admin.Id.Value, ReferencedResource.Tag), default);
        Check.True(counter.Asked is { Resource: ReferencedResource.Tag } tags && tags.Ids.Count == w.Tags.Items.Count,
            "a kind's route counts that kind's entries");
    }

    private sealed class Counter : IUsageCounter
    {
        public (ReferencedResource Resource, IReadOnlyCollection<Guid> Ids)? Asked { get; private set; }

        public Task<IReadOnlyList<UsageCountDto>> Count(ReferencedResource resource, IReadOnlyCollection<Guid> ids, CancellationToken ct)
        {
            Asked = (resource, ids);
            return Task.FromResult<IReadOnlyList<UsageCountDto>>(ids.Select(id => new UsageCountDto(id, 0)).ToList());
        }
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
