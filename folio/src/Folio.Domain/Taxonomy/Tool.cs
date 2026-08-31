using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

/// <summary>
/// A tool the work was made with rather than built on: "Blender", "Photoshop", "Kling AI".
/// Shared reference data like <see cref="Technology"/>, so work items hold ids and one edit
/// corrects the name everywhere it appears.
///
/// <para><see cref="Slug"/> is what makes a tool addressable by name. An id in a URL is
/// unreadable and unstable to share, while a filter link like /work?tool=blender is one a person
/// can type from memory and a search engine can index, and it is what lets the public API ask
/// for a tool by name instead of by guid. The slug is normalised by <see cref="Common.Slug"/>
/// on the way in, so "Kling AI" and "kling-ai" cannot become two filters over the same rows.
/// </para>
/// </summary>
public sealed class Tool : AggregateRoot<ToolId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Tool() { }
#pragma warning restore CS8618

    public const int MaxNameLength = 60;

    private Tool(ToolId id, string name, Slug slug, ToolCategory category) : base(id)
    {
        Name = name;
        Slug = slug;
        Category = category;
    }

    public string Name { get; private set; }
    public Slug Slug { get; private set; }
    public ToolCategory Category { get; private set; }

    public static Result<Tool> Create(string name, string slug, ToolCategory category)
    {
        var parsed = Validate(name, slug);
        if (parsed.IsFailure) return Result<Tool>.Fail(parsed.Error);

        return Result<Tool>.Ok(new Tool(ToolId.New(), name.Trim(), parsed.Value, category));
    }

    public Result Rename(string name, string slug, ToolCategory category)
    {
        var parsed = Validate(name, slug);
        if (parsed.IsFailure) return Result.Fail(parsed.Error);

        Name = name.Trim();
        Slug = parsed.Value;
        Category = category;
        return Result.Ok();
    }

    /// <summary>
    /// Name and slug are checked in one place because a rename has to move both or neither: a
    /// half-applied rename leaves a link that no longer matches the label it points at.
    /// </summary>
    private static Result<Slug> Validate(string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
            return Result<Slug>.Fail(
                new Error("taxonomy.name", $"Name is required (max {MaxNameLength} chars)."));

        return Domain.Common.Slug.Create(slug);
    }
}
