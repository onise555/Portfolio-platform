using Folio.Domain.Common;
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

        // The owner's order, on the three lists that had none. New entries start at 0.
        var csharp = Technology.Create("C#", "csharp", TechCategory.Language).Value;
        var kling = Tool.Create("Kling AI", "kling-ai", ToolCategory.AiVideo).Value;
        var perf = Tag.Create("performance").Value;
        Check.True(csharp.Order == 0 && kling.Order == 0 && perf.Order == 0, "a new entry starts at 0");
        Check.Fails(csharp.Reorder(-1), "taxonomy.order", "a negative order is refused on a technology");
        Check.Fails(kling.Reorder(-1), "taxonomy.order", "and on a tool");
        Check.Fails(perf.Reorder(-1), "taxonomy.order", "and on a tag");
        Check.Ok(csharp.Reorder(3), "a technology takes its place");
        Check.Ok(kling.Reorder(2), "so does a tool");
        Check.Ok(perf.Reorder(1), "and a tag");
        Check.True(csharp.Order == 3 && kling.Order == 2 && perf.Order == 1, "and each keeps the number it was given");

        // A mark of the owner's own, beside the icon key.
        var mark = MediaId.New();
        Check.Ok(csharp.SetPresentation("https://dotnet.microsoft.com", "csharp", mark), "a technology takes its own mark");
        Check.True(csharp.Mark == mark && csharp.Icon == "csharp", "the mark sits beside the icon key");
        Check.Ok(csharp.SetPresentation(null, null), "presentation sent without a mark clears it");
        Check.True(csharp.Mark is null, "no mark remains");
        Check.Ok(kling.SetPresentation(null, "kling", mark), "a tool takes a mark too");
        Check.True(kling.Mark == mark, "and keeps it");
    }
}
