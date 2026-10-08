using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

/// <summary>
/// A technology a work item was built with: "C#", "Unity", "PostgreSQL". Shared reference data,
/// so work items hold ids and a single correction lands on every project at once.
///
/// <para><see cref="Slug"/> is what makes a technology addressable by name. An id in a URL is
/// unreadable and unstable to share, while a filter link like /work?tech=csharp is one a person
/// can type from memory and a search engine can index, and it is what lets the public API ask
/// for a technology by name instead of by guid. The slug is normalised by
/// <see cref="Common.Slug"/> on the way in, so "C Sharp" and "c-sharp" cannot become two
/// different filters over the same rows.</para>
/// </summary>
public sealed class Technology : AggregateRoot<TechnologyId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Technology() { }
#pragma warning restore CS8618

    public const int MaxNameLength = 60;
    public const int MaxIconLength = 40;

    private Technology(TechnologyId id, string name, Slug slug, TechCategory category) : base(id)
    {
        Name = name;
        Slug = slug;
        Category = category;
    }

    public string Name { get; private set; }
    public Slug Slug { get; private set; }

    /// <summary>
    /// The canonical site for this technology. Kept on the taxonomy rather than repeated on every
    /// work item that uses it: the URL for "PostgreSQL" is a fact about PostgreSQL, and storing it
    /// per item is how forty work items end up with thirty-eight spellings of the same link.
    /// </summary>
    public WebUrl? WebsiteUrl { get; private set; }

    /// <summary>An icon key - a name a renderer resolves, not a file. Which icon set is used is a
    /// presentation decision, and this is the domain.</summary>
    public string? Icon { get; private set; }

    /// <summary>
    /// The owner's own mark - an image from the library - drawn ahead of the icon key: for a
    /// brand the icon set withdrew, or a tool no set has ever carried. The library counts it
    /// like any other reference, so the image cannot be deleted while the vocabulary draws it.
    /// </summary>
    public MediaId? Mark { get; private set; }

    /// <summary>
    /// Set separately from <c>Rename</c>, because the two change for different reasons: a rename
    /// is a correction, and this is enrichment that arrives later and from elsewhere.
    /// </summary>
    public Result SetPresentation(string? websiteUrl, string? icon, MediaId? mark = null)
    {
        WebUrl? url = null;

        if (!string.IsNullOrWhiteSpace(websiteUrl))
        {
            var parsed = WebUrl.Create(websiteUrl);
            if (parsed.IsFailure) return Result.Fail(parsed.Error);

            url = parsed.Value;
        }

        if (icon is not null && icon.Trim().Length > MaxIconLength)
            return Result.Fail(new Error("taxonomy.icon", $"An icon key is at most {MaxIconLength} characters."));

        WebsiteUrl = url;
        Icon = string.IsNullOrWhiteSpace(icon) ? null : icon.Trim();
        Mark = mark;
        return Result.Ok();
    }
    public TechCategory Category { get; private set; }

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

    public static Result<Technology> Create(string name, string slug, TechCategory category)
    {
        var parsed = Validate(name, slug);
        if (parsed.IsFailure) return Result<Technology>.Fail(parsed.Error);

        return Result<Technology>.Ok(
            new Technology(TechnologyId.New(), name.Trim(), parsed.Value, category));
    }

    public Result Rename(string name, string slug, TechCategory category)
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
