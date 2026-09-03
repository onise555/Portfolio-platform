using Folio.Application.Contracts;

namespace Folio.Application.Abstractions;

/// <summary>
/// Describes the running system to itself: which layers exist, what each may depend on, and what
/// the suite verified on its last green run.
///
/// <para>A port because the answer comes from the process and the filesystem rather than the
/// database - and because a test must be able to ask the question without a deployment.</para>
/// </summary>
public interface IArchitectureReport
{
    Task<ArchitectureDto> Describe(CancellationToken ct);
}
