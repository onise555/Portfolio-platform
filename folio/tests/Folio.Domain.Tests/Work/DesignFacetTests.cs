using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class DesignFacetTests
{
    public static void Run()
    {
        Check.Section("Facets / design");

        var discipline = DisciplineId.New();
        var tool = ToolId.New();

        // The discipline is the only required field, and a struct cannot arrive malformed, so a
        // facet that names nothing else is still a complete one.
        Check.Ok(DesignFacet.Create(discipline), "a discipline on its own is enough");

        Check.Fails(DesignFacet.Create(discipline, client: new ClientRef(new string('c', 121))),
            "facet.client", "over-long client name rejected");
        Check.Ok(DesignFacet.Create(discipline, client: new ClientRef(new string('c', 120))),
            "a client name at the limit accepted");

        // ClientRef validates nothing itself, so a blank name would otherwise be stored as a
        // commission with no client on it.
        var blankClient = DesignFacet.Create(discipline, client: new ClientRef("   "));
        Check.Ok(blankClient, "a blank client name accepted");
        Check.True(blankClient.Value.Client is null, "a blank client name is stored as no client");

        Check.Fails(DesignFacet.Create(discipline,
                tools: Enumerable.Range(0, 21).Select(_ => ToolId.New()).ToList()),
            "facet.tools", "more than twenty tools rejected");
        Check.Ok(DesignFacet.Create(discipline,
                tools: Enumerable.Range(0, 20).Select(_ => ToolId.New()).ToList()),
            "twenty tools accepted");
        Check.Fails(DesignFacet.Create(discipline, tools: new[] { tool, tool }),
            "facet.tools_duplicate", "duplicate tools rejected");

        Check.Fails(DesignFacet.Create(discipline,
                deliverables: Enumerable.Range(0, 11).Select(i => $"Deliverable {i}").ToList()),
            "facet.deliverables", "more than ten deliverables rejected");
        Check.Ok(DesignFacet.Create(discipline,
                deliverables: Enumerable.Range(0, 10).Select(i => $"Deliverable {i}").ToList()),
            "ten deliverables accepted");

        Check.Fails(DesignFacet.Create(discipline, deliverables: new[] { "Logo suite", "   " }),
            "facet.deliverable", "a blank deliverable rejected");
        Check.Fails(DesignFacet.Create(discipline, deliverables: new[] { new string('d', 61) }),
            "facet.deliverable", "over-long deliverable rejected");
        Check.Ok(DesignFacet.Create(discipline, deliverables: new[] { new string('d', 60) }),
            "a deliverable at the limit accepted");

        // Padding is what the uniqueness rule is there to catch, and padding survives a space.
        Check.Fails(DesignFacet.Create(discipline,
                deliverables: new[] { "Logo suite", " Logo suite " }),
            "facet.deliverables_duplicate", "a deliverable repeated after trimming rejected");

        var facet = DesignFacet.Create(discipline,
            client: new ClientRef("  Chris Berkenkamp  "),
            tools: new[] { tool, ToolId.New() },
            deliverables: new[] { " Logo suite ", "Brand guidelines", "Figma library" });

        Check.Ok(facet, "a fully described design facet accepted");
        Check.True(facet.Value.Kind == FacetKind.Design, "a design facet reports its kind");
        Check.True(facet.Value.Discipline == discipline, "the discipline is stored as given");
        Check.True(facet.Value.Client!.Name == "Chris Berkenkamp", "the client name is trimmed");
        Check.True(facet.Value.Tools.Count == 2 && facet.Value.Tools[0] == tool,
            "tools are kept in the order they were given");
        Check.True(facet.Value.Deliverables.Count == 3
            && facet.Value.Deliverables[0] == "Logo suite"
            && facet.Value.Deliverables[2] == "Figma library",
            "deliverables are trimmed and kept in the order they were given");
    }
}
