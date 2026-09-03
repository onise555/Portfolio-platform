using Folio.Application.Abstractions;
using Microsoft.Extensions.Configuration;

namespace Folio.Infrastructure.Configuration;

/// <summary>
/// Flags read from configuration, under a <c>Features</c> section.
///
/// <para>Configuration rather than a database, because that is what can be changed without a
/// deploy on every host this runs on - an environment variable, a mounted file, a container
/// restart. A database-backed store is a strictly larger thing and buys nothing until there is
/// an admin screen to edit it from.</para>
///
/// <para>Unknown flags are off. A flag whose name was mistyped must not enable the risky path it
/// was supposed to gate: failing closed is the only safe direction for something whose whole
/// purpose is to hold back a change that might be wrong.</para>
/// </summary>
public sealed class ConfigurationFeatureFlags : IFeatureFlags
{
    private readonly IConfiguration _configuration;

    public ConfigurationFeatureFlags(IConfiguration configuration) => _configuration = configuration;

    public bool IsEnabled(string flag) =>
        !string.IsNullOrWhiteSpace(flag)
        && bool.TryParse(_configuration[$"Features:{flag}"], out var enabled)
        && enabled;
}
