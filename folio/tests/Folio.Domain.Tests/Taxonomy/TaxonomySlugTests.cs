using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class TaxonomySlugTests
{
    public static void Run()
    {
        Check.Section("Taxonomy slugs / technology");
        TechnologyRules();

        Check.Section("Taxonomy slugs / tool");
        ToolRules();

        Check.Section("Taxonomy slugs / tag");
        TagRules();
    }

    private static void TechnologyRules()
    {
        Check.Fails(Technology.Create("  ", "csharp", TechCategory.Language),
            "taxonomy.name", "blank technology name rejected");
        Check.Ok(Technology.Create(new string('t', Technology.MaxNameLength), "long-one",
                TechCategory.Language),
            "technology name at the limit accepted");
        Check.Fails(Technology.Create(new string('t', Technology.MaxNameLength + 1), "long-one",
                TechCategory.Language),
            "taxonomy.name", "technology name one character over the limit rejected");

        Check.Fails(Technology.Create("C Sharp", "   ", TechCategory.Language),
            "slug.empty", "blank technology slug rejected");
        Check.Fails(Technology.Create("C Sharp", "###", TechCategory.Language),
            "slug.too_short", "technology slug that normalises to nothing rejected");
        Check.Ok(Technology.Create("C Sharp", new string('c', Slug.MinLength), TechCategory.Language),
            "technology slug at the minimum length accepted");
        Check.Fails(Technology.Create("C Sharp", new string('c', Slug.MinLength - 1),
                TechCategory.Language),
            "slug.too_short", "technology slug one character under the minimum rejected");
        Check.Ok(Technology.Create("C Sharp", new string('c', Slug.MaxLength), TechCategory.Language),
            "technology slug at the maximum length accepted");
        Check.Fails(Technology.Create("C Sharp", new string('c', Slug.MaxLength + 1),
                TechCategory.Language),
            "slug.too_long", "technology slug one character over the maximum rejected");

        var created = Technology.Create("  C Sharp  ", "  C Sharp  ", TechCategory.Language);
        Check.Ok(created, "technology created");

        var tech = created.Value;
        Check.True(tech.Name == "C Sharp", "technology name trimmed and kept");
        Check.True(tech.Slug.Value == "c-sharp", "the technology slug normalised to c-sharp");
        Check.True(tech.Category == TechCategory.Language, "technology category kept");

        Check.Ok(tech.Rename("Unreal Engine", "Unreal Engine", TechCategory.Framework),
            "technology renamed");
        Check.True(tech.Name == "Unreal Engine" && tech.Slug.Value == "unreal-engine",
            "rename moved technology name and slug together");
        Check.True(tech.Category == TechCategory.Framework, "rename moved the technology category");

        Check.Fails(tech.Rename("Unreal Engine 5", "###", TechCategory.Framework),
            "slug.too_short", "technology rename with an unusable slug rejected");
        Check.True(tech.Name == "Unreal Engine" && tech.Slug.Value == "unreal-engine",
            "rejected technology rename left name and slug as they were");
    }

    private static void ToolRules()
    {
        Check.Fails(Tool.Create("  ", "kling-ai", ToolCategory.AiVideo),
            "taxonomy.name", "blank tool name rejected");
        Check.Ok(Tool.Create(new string('k', Tool.MaxNameLength), "long-one", ToolCategory.AiVideo),
            "tool name at the limit accepted");
        Check.Fails(Tool.Create(new string('k', Tool.MaxNameLength + 1), "long-one",
                ToolCategory.AiVideo),
            "taxonomy.name", "tool name one character over the limit rejected");

        Check.Fails(Tool.Create("Kling AI", "   ", ToolCategory.AiVideo),
            "slug.empty", "blank tool slug rejected");
        Check.Fails(Tool.Create("Kling AI", "###", ToolCategory.AiVideo),
            "slug.too_short", "tool slug that normalises to nothing rejected");
        Check.Ok(Tool.Create("Kling AI", new string('k', Slug.MinLength), ToolCategory.AiVideo),
            "tool slug at the minimum length accepted");
        Check.Fails(Tool.Create("Kling AI", new string('k', Slug.MinLength - 1), ToolCategory.AiVideo),
            "slug.too_short", "tool slug one character under the minimum rejected");
        Check.Ok(Tool.Create("Kling AI", new string('k', Slug.MaxLength), ToolCategory.AiVideo),
            "tool slug at the maximum length accepted");
        Check.Fails(Tool.Create("Kling AI", new string('k', Slug.MaxLength + 1), ToolCategory.AiVideo),
            "slug.too_long", "tool slug one character over the maximum rejected");

        var created = Tool.Create("  Kling AI  ", "  Kling AI  ", ToolCategory.AiVideo);
        Check.Ok(created, "tool created");

        var tool = created.Value;
        Check.True(tool.Name == "Kling AI", "tool name trimmed and kept");
        Check.True(tool.Slug.Value == "kling-ai", "the tool slug normalised to kling-ai");
        Check.True(tool.Category == ToolCategory.AiVideo, "tool category kept");

        Check.Ok(tool.Rename("Adobe Photoshop", "Adobe Photoshop", ToolCategory.Design),
            "tool renamed");
        Check.True(tool.Name == "Adobe Photoshop" && tool.Slug.Value == "adobe-photoshop",
            "rename moved tool name and slug together");
        Check.True(tool.Category == ToolCategory.Design, "rename moved the tool category");

        Check.Fails(tool.Rename("Adobe Photoshop 2026", "  ", ToolCategory.Design),
            "slug.empty", "tool rename with a blank slug rejected");
        Check.True(tool.Name == "Adobe Photoshop" && tool.Slug.Value == "adobe-photoshop",
            "rejected tool rename left name and slug as they were");
    }

    private static void TagRules()
    {
        Check.Fails(Tag.Create("  ", "performance"), "tag.name", "blank tag name rejected");
        Check.Ok(Tag.Create(new string('p', 40), "long-one"), "tag name at the limit accepted");
        Check.Fails(Tag.Create(new string('p', 41), "long-one"),
            "tag.name", "tag name one character over the limit rejected");

        Check.Fails(Tag.Create("###"),
            "slug.too_short", "tag slug that normalises to nothing rejected");
        Check.Ok(Tag.Create("Performance", new string('p', Slug.MinLength)),
            "tag slug at the minimum length accepted");
        Check.Fails(Tag.Create("Performance", new string('p', Slug.MinLength - 1)),
            "slug.too_short", "tag slug one character under the minimum rejected");

        var derived = Tag.Create("Chrome Extension");
        Check.Ok(derived, "tag created without an explicit slug");
        Check.True(derived.Value.Slug.Value == "chrome-extension",
            "an omitted tag slug falls back to the name");

        var created = Tag.Create("  Chrome Extension  ", "  Chrome Extension  ");
        Check.Ok(created, "tag created");

        var tag = created.Value;
        Check.True(tag.Name == "Chrome Extension", "tag name trimmed and kept");
        Check.True(tag.Slug.Value == "chrome-extension",
            "the tag slug normalised to chrome-extension");

        Check.Ok(tag.Rename("Browser Extension", "Browser Extension"), "tag renamed");
        Check.True(tag.Name == "Browser Extension" && tag.Slug.Value == "browser-extension",
            "rename moved tag name and slug together");

        Check.Fails(tag.Rename("Browser Extension", "###"),
            "slug.too_short", "tag rename with an unusable slug rejected");
        Check.True(tag.Name == "Browser Extension" && tag.Slug.Value == "browser-extension",
            "rejected tag rename left name and slug as they were");
    }
}
