using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// Whether an address's domain can receive mail at all.
///
/// <para>SPEC 20 asks for an MX check before <c>send_cv</c> sends anything. A domain with no mail
/// exchanger produces a guaranteed bounce, and guaranteed bounces are exactly what a sending
/// reputation is scored on - so this is cheaper than the damage it prevents.</para>
///
/// <para>A port rather than a direct DNS call, because it reaches the network: a test that had to
/// resolve a real domain would be slow, flaky, and different on a machine with no DNS.</para>
/// </summary>
public interface IEmailDeliverability
{
    Task<Result<bool>> CanReceive(string address, CancellationToken ct);
}
