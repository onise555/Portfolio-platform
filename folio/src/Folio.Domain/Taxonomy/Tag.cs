using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

/// <summary>
/// A topical label ("performance", "chrome-extension"). Shared reference data like
/// Technology: work items store ids, so renaming a tag fixes it everywhere at once.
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
