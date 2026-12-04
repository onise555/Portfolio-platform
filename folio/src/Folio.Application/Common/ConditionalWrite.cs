using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Common;

/// <summary>
/// Whether the caller was editing the version that is actually there.
///
/// <para>Lived as a private method on <see cref="PortfolioCommandHandler{TCommand}"/>, which made
/// "conditional" and "on the base handler" the same thing. That is fine until a write cannot sit
/// on the base - the showcase reads work items to check the rule that stops the home page becoming
/// a single-discipline page, and that read is async where the base's <c>Apply</c> is not. The
/// choice was then between changing the base's shape for one caller and leaving the write
/// unconditional, and it was left unconditional with a note saying so.</para>
///
/// <para>Neither was necessary. The check needs the aggregate, the version and what the caller
/// asked for, and none of that is the base handler's property. Here, both callers run the same
/// comparison rather than two that drift.</para>
/// </summary>
public static class ConditionalWrite
{
    /// <summary>
    /// <para>A request that names no version is allowed through. Requiring one on every write
    /// would be a second decision - it breaks every existing caller, and the routes that do demand
    /// one say so at the edge, where a client can be told what to send before anything is loaded.
    /// This is the check for callers that did say, and for them it is exact.</para>
    ///
    /// <para>Call it with the aggregate already loaded. That is what keeps it free: the comparison
    /// is against an object in memory, and doing it in a filter instead would need its own read -
    /// which took the portfolio write from five queries to six against the budget ARCHITECTURE 06
    /// sets at five.</para>
    /// </summary>
    public static Result Check<T>(T entity, IEntityVersions versions, IRequestPreconditions preconditions)
        where T : notnull
    {
        var expected = preconditions.ExpectedVersion;

        if (string.IsNullOrWhiteSpace(expected)) return Result.Ok();

        var current = versions.Of(entity);

        // Nothing to compare against. Refusing here would fail every write on a provider or a
        // test harness that does not track the stamp; passing silently would be a conditional
        // write that is not conditional. The middle answer is the honest one: the caller asked
        // for a guarantee this cannot give, so it is refused rather than pretended.
        if (current is null)
            return Result.Fail(VersionUnavailable);

        var matches = expected
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(tag => tag == "*" || string.Equals(tag, current, StringComparison.Ordinal));

        return matches
            ? Result.Ok()
            : Result.Fail(VersionMismatch);
    }

    /// <summary>Also what the If-Match filter answers at the edge: two paths, one refusal.</summary>
    public static readonly Error VersionMismatch = new("concurrency.version_mismatch",
        "This changed since it was read; read it again and make the edit once more.");

    public static readonly Error VersionUnavailable = new("concurrency.version_unavailable",
        "This cannot report a version, so a conditional write cannot be checked; send it without If-Match.");
}
