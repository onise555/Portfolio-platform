namespace Folio.Application.Abstractions;

/// <summary>
/// SPEC 9's feature flags: a way to roll a risky change out gradually and turn it off without a
/// deploy.
///
/// <para>A port, so a handler can ask "is this on" without knowing whether the answer comes from
/// configuration, a database or a service. Deliberately synchronous: a flag check happens on hot
/// paths, and a check that could block would make every caller pay for the flexibility.</para>
/// </summary>
public interface IFeatureFlags
{
    bool IsEnabled(string flag);
}
