namespace Folio.Api;

/// <summary>
/// An explicit handle on this assembly for the test host.
///
/// <para>The obvious choice — <c>WebApplicationFactory&lt;Program&gt;</c> — does not work here:
/// the guardrails project has top-level statements of its own, so it compiles its own internal
/// <c>Program</c>, which shadows the one being imported. The result is a confusing pair of
/// errors about accessibility rather than about the real problem.</para>
///
/// <para>A named marker removes the ambiguity entirely. The factory only ever uses the type to
/// find the assembly and its entry point, so any public type in this project would do — this one
/// exists to say so out loud.</para>
/// </summary>
public sealed class ApiAssemblyMarker
{
}
