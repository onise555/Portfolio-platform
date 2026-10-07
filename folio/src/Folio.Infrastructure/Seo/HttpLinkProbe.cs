using System.Net;
using System.Net.Sockets;
using Folio.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// Asks a cited link whether it still answers, over HTTP.
///
/// <para>HEAD first, because the question is "is this there" and a portfolio cites video pages and
/// store listings whose bodies are megabytes. A good many hosts refuse HEAD with 405 or 501 while
/// serving GET perfectly well, so a refusal of the method is retried as a GET rather than reported
/// as a dead link - the alternative is telling somebody their working itch.io page is broken.</para>
///
/// <para><b>This is the system's only outbound request to an address a user typed</b>, which makes
/// it the whole of its server-side request forgery surface. The guard is below and it is deliberately
/// blunt: the host is resolved first, and if any address it resolves to is loopback, private,
/// link-local, unique-local or otherwise not routable on the public internet, nothing is sent. That
/// covers the shapes that matter here - <c>http://localhost:5000/admin</c>, <c>http://10.0.0.5</c>,
/// and the cloud metadata endpoint at <c>169.254.169.254</c>, which is the one that turns a link
/// checker into a credential leak.</para>
///
/// <para>Resolving and then connecting leaves a DNS rebinding window: a name can answer with a
/// public address here and a private one when the request is made. Closing it properly means
/// pinning the connection to the address that was checked, which the socket handler below does not
/// let us do without taking over connection creation for every client in the process. Stated rather
/// than hidden: the exposure is one request to an internal address whose response this service
/// reads only the status line of, and never returns to anybody.</para>
/// </summary>
public sealed class HttpLinkProbe : ILinkProbe
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly ILogger<HttpLinkProbe> _logger;

    public HttpLinkProbe(HttpClient http, ILogger<HttpLinkProbe> logger)
    {
        _http = http;
        _logger = logger;

        // Redirects are followed by the handler, so a link that moved is not reported as rotted.
        // A permanent redirect is still a working link from a reader's point of view.
        _http.Timeout = Timeout;

        // Some hosts answer a bare client with 403. Saying who this is costs nothing and stops
        // a large share of false reports.
        if (!_http.DefaultRequestHeaders.Contains("User-Agent"))
            _http.DefaultRequestHeaders.Add("User-Agent", "Folio-LinkCheck/1.0 (+link health check)");
    }

    public async Task<LinkProbeResult> Probe(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return new LinkProbeResult(0, false, "not an http(s) address");

        if (await IsPrivate(uri.DnsSafeHost, ct))
        {
            // Not reported as rotted: it is not a statement about the link, it is a refusal to
            // make the request. Reporting it would tell the owner their own intranet link is
            // broken every single day.
            _logger.LogWarning(
                "Refusing to probe {Host}: it resolves to an address that is not on the public "
                + "internet.", uri.DnsSafeHost);

            return new LinkProbeResult(0, true, "not probed: private address");
        }

        var head = await Send(HttpMethod.Head, uri, ct);

        // 405 and 501 are the host objecting to the method, not answering the question.
        if (head.Status is not ((int)HttpStatusCode.MethodNotAllowed or (int)HttpStatusCode.NotImplemented))
            return head;

        return await Send(HttpMethod.Get, uri, ct);
    }

    private async Task<LinkProbeResult> Send(HttpMethod method, Uri uri, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, uri);
            using var response = await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, ct);

            var status = (int)response.StatusCode;

            // 4xx and 5xx are both "this is not serving the page any more" to a reader. A 500 may
            // be temporary, which is why the caller requires several consecutive failures before
            // it says anything to anybody.
            return new LinkProbeResult(status, status < 400, response.ReasonPhrase);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new LinkProbeResult(0, false, "timed out");
        }
        catch (HttpRequestException e)
        {
            return new LinkProbeResult(0, false, e.Message);
        }
    }

    /// <summary>
    /// Whether a host resolves to anything that is not on the public internet.
    ///
    /// <para>Every address it resolves to is checked, not the first: a name that answers with one
    /// public address and one loopback address is exactly how this guard gets walked past.</para>
    /// </summary>
    private static async Task<bool> IsPrivate(string host, CancellationToken ct)
    {
        IPAddress[] addresses;

        if (IPAddress.TryParse(host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host, ct);
            }
            catch (SocketException)
            {
                // It does not resolve, so there is nothing to forge a request to. Let the probe
                // itself report the failure, which is the honest answer for the owner.
                return false;
            }
        }

        return addresses.Length == 0 || addresses.Any(NotPublic);
    }

    private static bool NotPublic(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;

        if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal)
            return true;

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv4MappedToIPv6) return NotPublic(address.MapToIPv4());
            return address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6None);
        }

        if (address.AddressFamily != AddressFamily.InterNetwork) return true;

        var octets = address.GetAddressBytes();

        return octets[0] switch
        {
            0 => true,                                        // this network
            10 => true,                                       // private
            127 => true,                                      // loopback
            169 when octets[1] == 254 => true,                // link-local, and cloud metadata
            172 when octets[1] >= 16 && octets[1] <= 31 => true,
            192 when octets[1] == 168 => true,
            100 when octets[1] >= 64 && octets[1] <= 127 => true,  // carrier-grade NAT
            >= 224 => true,                                   // multicast and reserved
            _ => false,
        };
    }
}
