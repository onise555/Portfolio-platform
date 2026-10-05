using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Taxonomy;

public sealed record GetEnumsQuery : IQuery<EnumsDto>;

/// <summary>
/// Every enum the domain declares, by name, each with its values in declaration order, and the
/// languages a translation may be written in.
///
/// <para>The contract says a field is a string; only the domain knows which strings. Until this
/// existed every select in the admin carried its own copy - the skill levels, the page kinds, the
/// notification kinds, twenty of them - and a value added to an enum reached the screen only when
/// somebody remembered to add it there as well. Read by reflection over the domain assembly, so a
/// new enum or a new value is listed the moment it is compiled; declaration order is kept because
/// for several of them (a skill level, an urgency) the order is the meaning.</para>
/// </summary>
public sealed class GetEnumsHandler : IQueryHandler<GetEnumsQuery, EnumsDto>
{
    private static readonly EnumsDto Enums = Build();

    public Task<Result<EnumsDto>> Handle(GetEnumsQuery q, CancellationToken ct) =>
        Task.FromResult(Result<EnumsDto>.Ok(Enums));

    private static EnumsDto Build()
    {
        var enums = typeof(Translation).Assembly.GetExportedTypes()
            .Where(t => t.IsEnum)
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToDictionary(t => t.Name, t => (IReadOnlyList<string>)Enum.GetNames(t), StringComparer.Ordinal);

        return new EnumsDto(enums, Translation.Supported, Translation.Default);
    }
}
