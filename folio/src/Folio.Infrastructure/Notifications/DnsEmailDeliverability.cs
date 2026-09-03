using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// The MX check, done by resolving the domain.
///
/// <para>.NET has no MX lookup in the base library, so this resolves the host instead: a domain
/// that resolves to nothing cannot be receiving mail either, and that catches the typo and the
/// made-up domain, which is what this is for. It deliberately does not try to be an
/// authoritative deliverability oracle - a domain that resolves may still bounce, and the
/// suppression list is what handles that.</para>
///
/// <para>A resolution failure that is not "no such host" answers <c>true</c>. A DNS outage must
/// not turn into a site that refuses everybody's CV request: failing open here costs a bounce,
/// failing closed costs every legitimate request for as long as the outage lasts.</para>
/// </summary>
public sealed class DnsEmailDeliverability : IEmailDeliverability
{
    private readonly ILogger<DnsEmailDeliverability> _logger;

    public DnsEmailDeliverability(ILogger<DnsEmailDeliverability> logger) => _logger = logger;

    public async Task<Result<bool>> CanReceive(string address, CancellationToken ct)
    {
        var at = address.LastIndexOf('@');
        if (at <= 0 || at == address.Length - 1)
            return Result<bool>.Ok(false);

        var domain = address[(at + 1)..];

        try
        {
            var hosts = await System.Net.Dns.GetHostAddressesAsync(domain, ct);
            return Result<bool>.Ok(hosts.Length > 0);
        }
        catch (System.Net.Sockets.SocketException ex)
            when (ex.SocketErrorCode == System.Net.Sockets.SocketError.HostNotFound)
        {
            return Result<bool>.Ok(false);
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException)
        {
            // Failing open on purpose. A DNS outage costs a bounce; refusing everybody costs
            // every legitimate request for as long as it lasts.
            _logger.LogWarning(ex, "Could not resolve {Domain}; treating it as deliverable.", domain);
            return Result<bool>.Ok(true);
        }
    }
}
