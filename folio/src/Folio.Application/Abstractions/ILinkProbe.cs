namespace Folio.Application.Abstractions;

/// <summary>
/// What one external link answered.
///
/// <para><paramref name="Status"/> is the HTTP status, or 0 when nothing answered at all - a name
/// that does not resolve, a connection refused, a timeout. Zero is not folded into 404 because the
/// two mean different things to the owner: one says the page is gone, the other says the host is.
/// </para>
/// </summary>
public sealed record LinkProbeResult(int Status, bool Reachable, string? Detail = null);

/// <summary>
/// Asks whether a link a portfolio cites still answers.
///
/// <para>Behind an interface for the ordinary reason - the checker is about which links to look at
/// and what to do with the answer, not about HTTP - and for one specific one: this is the only
/// place in the system that makes an outbound request to an address a user typed, which is the
/// definition of a server-side request forgery surface. Keeping it in one implementation means
/// there is exactly one place the guard against that has to be right.</para>
/// </summary>
public interface ILinkProbe
{
    Task<LinkProbeResult> Probe(string url, CancellationToken ct);
}
