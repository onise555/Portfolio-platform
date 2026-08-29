using System.Security.Claims;
using Folio.Application.Abstractions;

namespace Folio.Api.Common;

/// <summary>
/// Resolves the acting owner from authentication claims.
/// TEMPORARY: in Development only, an <c>X-Folio-Actor</c> header is accepted so the
/// admin endpoints can be exercised before ASP.NET Identity + passkeys land (stage 3).
/// The fallback is unreachable outside Development.
/// </summary>
public sealed class HttpContextCurrentUser : ICurrentUser
{
    public const string DevelopmentActorHeader = "X-Folio-Actor";

    private readonly IHttpContextAccessor _accessor;
    private readonly IHostEnvironment _environment;

    public HttpContextCurrentUser(IHttpContextAccessor accessor, IHostEnvironment environment)
    {
        _accessor = accessor;
        _environment = environment;
    }

    public Guid? UserId
    {
        get
        {
            var context = _accessor.HttpContext;
            if (context is null) return null;

            var claim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(claim, out var fromClaim)) return fromClaim;

            if (!_environment.IsDevelopment()) return null;

            var header = context.Request.Headers[DevelopmentActorHeader].ToString();
            return Guid.TryParse(header, out var fromHeader) ? fromHeader : null;
        }
    }
}
