using Folio.Domain.Common;

namespace Folio.Domain.Site;

/// <summary>
/// The deployment pipeline said a build broke.
///
/// <para>Not raised by an aggregate, because no aggregate knows: this application is not the
/// thing that runs the build. It is written to the outbox by the ops webhook, once per
/// portfolio, so that SPEC 5's <c>BuildFailed</c> kind reaches whoever the owner said should
/// hear it, with the same guarantee every other notice has. The workflow name and the run URL
/// are the whole message; a notification that says "a build failed" and not which one is a
/// notification that makes the owner go and look.</para>
/// </summary>
public sealed record BuildFailed(
    PortfolioId PortfolioId, string Workflow, string RunUrl, DateTimeOffset OccurredAt) : IDomainEvent;
