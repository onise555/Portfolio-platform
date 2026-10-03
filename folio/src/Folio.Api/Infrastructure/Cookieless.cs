namespace Folio.Api.Infrastructure;

/// <summary>
/// Marks an endpoint that sets no cookie and reads no session, by contract.
///
/// <para>Written for visit ingestion. SPEC 4.1 says the visitor gets no cookie at all, and the
/// antiforgery middleware would have handed every anonymous POST a token cookie - correctly, for
/// the sign-in call it was written for, and wrongly here, where the cookie would be the one
/// thing the privacy statement says the page does not do. An endpoint carrying this metadata is
/// exempt from both halves: no token is issued to it, and none is demanded of it, because the
/// request changes nothing on anybody's behalf.</para>
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Delegate, AllowMultiple = false)]
public sealed class CookielessAttribute : Attribute
{
}
