using Folio.Domain.Common;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// What a design audience asks: which practice the work belongs to, who it was for, what it was
/// made in, and what was actually handed over at the end of it.
///
/// <para>The practice is a <c>DisciplineId</c> pointing at the <c>Discipline</c> taxonomy
/// aggregate, not the old <c>DesignDiscipline</c> enum. That enum could only grow by a deploy and
/// only design work could use it; as a taxonomy row a fifth discipline is something a portfolio
/// owner adds on a Tuesday, and the same vocabulary is available to every kind of item.</para>
///
/// <para><see cref="Deliverables"/> are the concrete artefacts that changed hands: "Logo suite",
/// "Brand guidelines", "Figma library". Blank entries and duplicates are refused because a list
/// that repeats itself reads as padding, and padding is what makes a reader stop trusting the
/// entries that are real.</para>
/// </summary>
public sealed record DesignFacet : WorkFacet
{
    public const int MaxClientName = 120;
    public const int MaxTools = 20;
    public const int MaxDeliverables = 10;
    public const int MaxDeliverableLength = 60;

    private DesignFacet(
        DisciplineId discipline, ClientRef? client,
        IReadOnlyList<ToolId> tools, IReadOnlyList<string> deliverables)
    {
        Discipline = discipline;
        Client = client;
        Tools = tools;
        Deliverables = deliverables;
    }

    public override FacetKind Kind => FacetKind.Design;

    public DisciplineId Discipline { get; private init; }

    /// <summary>The same facet under another practice, for a taxonomy merge.</summary>
    public DesignFacet WithDiscipline(DisciplineId from, DisciplineId into) =>
        Discipline == from ? this with { Discipline = into } : this;

    public ClientRef? Client { get; }
    public IReadOnlyList<ToolId> Tools { get; private init; }

    /// <summary>The same facet with one tool swapped for another, for a taxonomy merge.</summary>
    public DesignFacet WithTool(ToolId from, ToolId into) =>
        Tools.Contains(from) ? this with { Tools = Repoint.Ids(Tools, from, into) } : this;

    public IReadOnlyList<string> Deliverables { get; }

    public static Result<DesignFacet> Create(
        DisciplineId discipline,
        ClientRef? client = null,
        IReadOnlyList<ToolId>? tools = null,
        IReadOnlyList<string>? deliverables = null)
    {
        // Discipline is required and it is a struct, so there is nothing to check on it here: any
        // DisciplineId that reaches this method is well formed by construction. Whether the row it
        // names exists is a question about the taxonomy table, and it is answered at the
        // persistence boundary rather than pretended at at this one.

        // ClientRef carries a name and nothing else, so a blank name is not a client. It collapses
        // to no client rather than to an empty commission nobody can read.
        var clientName = Clean(client?.Name);
        if (clientName is not null && clientName.Length > MaxClientName)
            return Fail(new Error("facet.client", $"Client name is at most {MaxClientName} chars."));

        var toolIds = tools ?? Array.Empty<ToolId>();
        if (toolIds.Count > MaxTools)
            return Fail(new Error("facet.tools", $"At most {MaxTools} tools."));
        if (toolIds.Distinct().Count() != toolIds.Count)
            return Fail(new Error("facet.tools_duplicate", "Tools must be unique."));

        var handover = (deliverables ?? Array.Empty<string>()).ToList();
        if (handover.Count > MaxDeliverables)
            return Fail(new Error("facet.deliverables", $"At most {MaxDeliverables} deliverables."));

        for (var i = 0; i < handover.Count; i++)
        {
            var entry = Clean(handover[i]);
            if (entry is null || entry.Length > MaxDeliverableLength)
                return Fail(new Error("facet.deliverable",
                    $"Each deliverable must be named (max {MaxDeliverableLength} chars)."));
            handover[i] = entry;
        }

        // Compared after trimming, so "Logo suite" and " Logo suite " count as the one thing they
        // are rather than as two items on the handover list.
        if (handover.Distinct().Count() != handover.Count)
            return Fail(new Error("facet.deliverables_duplicate", "Deliverables must be unique."));

        return Result<DesignFacet>.Ok(new DesignFacet(
            discipline,
            clientName is null ? null : new ClientRef(clientName),
            toolIds.ToList(), handover));
    }

    private static Result<DesignFacet> Fail(Error error) => Result<DesignFacet>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
