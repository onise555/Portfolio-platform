using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

public sealed class Technology : AggregateRoot<TechnologyId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Technology() { }
#pragma warning restore CS8618

    private Technology(TechnologyId id, string name, TechCategory category) : base(id)
    {
        Name = name;
        Category = category;
    }

    public string Name { get; private set; }
    public TechCategory Category { get; private set; }

    public static Result<Technology> Create(string name, TechCategory category)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result<Technology>.Fail(new Error("taxonomy.name", "Name is required (max 60 chars)."));
        return Result<Technology>.Ok(new Technology(TechnologyId.New(), name.Trim(), category));
    }

    public Result Rename(string name, TechCategory category)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result.Fail(new Error("taxonomy.name", "Name is required (max 60 chars)."));

        Name = name.Trim();
        Category = category;
        return Result.Ok();
    }
}
