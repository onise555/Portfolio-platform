using Folio.Application.Abstractions;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Reads <c>If-Match</c> off the current request, so a handler can honour it without HTTP
/// reaching into the application layer.
///
/// <para>The same arrangement as <c>HttpContextCurrentUser</c>: the interface is an application
/// concern - "what version did the caller claim to have read" - and only the implementation knows
/// that the answer arrives in a header.</para>
///
/// <para>Outside a request there is no header and no precondition, which is the correct answer for
/// the background services: the outbox dispatcher and the link checker write through the same
/// aggregates and are not editing something a person is looking at.</para>
/// </summary>
public sealed class HttpRequestPreconditions : IRequestPreconditions
{
    private readonly IHttpContextAccessor _accessor;

    public HttpRequestPreconditions(IHttpContextAccessor accessor) => _accessor = accessor;

    public string? ExpectedVersion
    {
        get
        {
            var header = _accessor.HttpContext?.Request.Headers.IfMatch.ToString();
            return string.IsNullOrWhiteSpace(header) ? null : header;
        }
    }
}
