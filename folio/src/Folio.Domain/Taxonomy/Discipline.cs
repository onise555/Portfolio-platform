using Folio.Domain.Common;

namespace Folio.Domain.Taxonomy;

/// <summary>
/// A named field of practice: "Storyboard", "Concept Art", "Shader Work", "Backend".
///
/// <para>This replaces the <c>DesignDiscipline</c> enum, which could only grow by a deploy and
/// which only design work could use. As data, a fifth discipline is a row, and any work item can
/// be filed under one — a game is filed under Games even though it carries a code facet, which
/// is precisely the distinction an enum on one subtype could not express.</para>
///
/// <para><see cref="Order"/> is the taxonomy's own order, not a portfolio's: it decides how
/// disciplines line up wherever they are listed together, so the sequence is a decision taken
/// once rather than a sort key argued about at each call site.</para>
/// </summary>
public sealed class Discipline : AggregateRoot<DisciplineId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Discipline() { }
#pragma warning restore CS8618

    public const int MaxNameLength = 60;

    private Discipline(DisciplineId id, string name, Slug slug, int order) : base(id)
    {
        Name = name;
        Slug = slug;
        Order = order;
    }

    public string Name { get; private set; }
    public Slug Slug { get; private set; }
    public int Order { get; private set; }

    public static Result<Discipline> Create(string name, Slug slug, int order)
    {
        var check = Validate(name, order);
        if (check.IsFailure) return Result<Discipline>.Fail(check.Error);

        return Result<Discipline>.Ok(new Discipline(DisciplineId.New(), name.Trim(), slug, order));
    }

    public Result Rename(string name, Slug slug, int order)
    {
        var check = Validate(name, order);
        if (check.IsFailure) return check;

        Name = name.Trim();
        Slug = slug;
        Order = order;
        return Result.Ok();
    }

    private static Result Validate(string name, int order)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
            return Result.Fail(new Error("taxonomy.name", $"Name is required (max {MaxNameLength} chars)."));
        if (order < 0)
            return Result.Fail(new Error("taxonomy.order", "Order cannot be negative."));
        return Result.Ok();
    }
}
