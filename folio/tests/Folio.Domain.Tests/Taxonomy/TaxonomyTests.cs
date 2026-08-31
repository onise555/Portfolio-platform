using Folio.Domain.Taxonomy;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class TaxonomyTests
{
    public static void Run()
    {
        Check.Section("Taxonomy");

        Check.Fails(Technology.Create("  ", "blank", TechCategory.Language), "taxonomy.name", "blank technology name rejected");
        Check.Ok(Technology.Create("C#", "csharp", TechCategory.Language), "technology created");
        Check.Ok(Tool.Create("Kling AI", "kling-ai", ToolCategory.AiVideo), "tool created");
    }
}
