using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

/// <summary>
/// A topical label ("performance", "chrome-extension"). Shared reference data like
/// Technology: work items store ids, so renaming a tag fixes it everywhere at once.
///
/// <para><see cref="Slug"/> is what a filter link is built from. An id in a URL is unreadable
/// and unstable to share, while /work?tag=performance is one a person can type from memory and
/// a search engine can index, and it is what lets the public API ask for a tag by name instead
/// of by guid. It falls back to the name when none is given, so the label a person writes and
/// the URL it produces stay the same thing unless someone parts them deliberately.</para>
/// </summary>
public sealed class Tag : AggregateRoot<TagId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Tag() { }
#pragma warning restore CS8618

    private Tag(TagId id, string name, Slug slug) : base(id)
    {
        Name = name;
        Slug = slug;
    }

    public string Name { get; private set; }
    public Slug Slug { get; private set; }

    /// <summary>
    /// The owner's order for the list, as a discipline has: 0 first. New entries start at 0 and
    /// sort by name among themselves until the owner orders the whole list, so adding one never
    /// scrambles what was arranged.
    /// </summary>
    public int Order { get; private set; }

    public Result Reorder(int order)
    {
        if (order < 0) return Result.Fail(new Error("taxonomy.order", "Order cannot be negative."));
        Order = order;
        return Result.Ok();
    }

    public static Result<Tag> Create(string name, string? slug = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 40)
            return Result<Tag>.Fail(new Error("tag.name", "Tag name is required (max 40 chars)."));

        var parsed = Domain.Common.Slug.Create(string.IsNullOrWhiteSpace(slug) ? name : slug);
        if (parsed.IsFailure) return Result<Tag>.Fail(parsed.Error);

        return Result<Tag>.Ok(new Tag(TagId.New(), name.Trim(), parsed.Value));
    }

    public Result Rename(string name, string? slug = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 40)
            return Result.Fail(new Error("tag.name", "Tag name is required (max 40 chars)."));

        var parsed = Domain.Common.Slug.Create(string.IsNullOrWhiteSpace(slug) ? name : slug);
        if (parsed.IsFailure) return Result.Fail(parsed.Error);

        Name = name.Trim();
        Slug = parsed.Value;
        return Result.Ok();
    }
}
