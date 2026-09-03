using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Architecture;

/// <summary>
/// The portfolio proving its own engineering.
///
/// <para>ARCHITECTURE 13.1 asks for this and gives the reason: an engineer reading a portfolio
/// should see not only <em>what</em> it claims about its architecture but <em>what is checked
/// automatically</em>. That is the difference between a claim and evidence, and it is the one
/// argument a backend portfolio can make that a screenshot cannot.</para>
///
/// <para>The document specifies a build-time Roslyn artifact. This reads the loaded assemblies
/// instead, which is strictly stronger: a generated file can be stale if somebody forgets to
/// regenerate it, and a graph read from the assemblies that are actually running cannot be. If
/// the answer is wrong, the deployment is wrong.</para>
/// </summary>
public sealed record GetArchitectureQuery : IQuery<ArchitectureDto>;

public sealed class GetArchitectureHandler : IQueryHandler<GetArchitectureQuery, ArchitectureDto>
{
    private readonly IArchitectureReport _report;

    public GetArchitectureHandler(IArchitectureReport report) => _report = report;

    public async Task<Result<ArchitectureDto>> Handle(GetArchitectureQuery q, CancellationToken ct) =>
        Result<ArchitectureDto>.Ok(await _report.Describe(ct));
}
