using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

public sealed class Tool : AggregateRoot<ToolId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Tool() { }
#pragma warning restore CS8618

    private Tool(ToolId id, string name, ToolCategory category) : base(id)
    {
        Name = name;
        Category = category;
    }

    public string Name { get; private set; }
    public ToolCategory Category { get; private set; }

    public static Result<Tool> Create(string name, ToolCategory category)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result<Tool>.Fail(new Error("taxonomy.name", "Name is required (max 60 chars)."));
        return Result<Tool>.Ok(new Tool(ToolId.New(), name.Trim(), category));
    }

    public Result Rename(string name, ToolCategory category)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result.Fail(new Error("taxonomy.name", "Name is required (max 60 chars)."));

        Name = name.Trim();
        Category = category;
        return Result.Ok();
    }
}
