using System.Security.Claims;
using Folio.Application.Abstractions;

namespace Folio.Api.Common;

/// <summary>
/// Resolves the acting owner from authentication claims, and from nothing else.
///
/// <para>There used to be a second way in: an <c>X-Folio-Actor</c> header, accepted in
/// Development so the admin endpoints could be exercised before authentication existed. It has
/// been removed. Authentication landed, the README promised the header would go with it, and a
/// development-only path that outlives its reason is exactly the kind of thing that survives one
/// hurried configuration change into somewhere it should never have been.</para>
///
/// <para>It had also stopped working: it produced an id and no principal, so every route that
/// requires authorization refused it anyway. Keeping it would have meant keeping a door that
/// opens onto a wall.</para>
/// </summary>
public sealed class HttpContextCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpContextCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    public Guid? UserId
    {
        get
        {
            var claim = _accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(claim, out var actor) ? actor : null;
        }
    }
}
