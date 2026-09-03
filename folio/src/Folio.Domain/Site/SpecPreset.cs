using Folio.Domain.Common;

namespace Folio.Domain.Site;

/// <summary>Which part of the composition system a preset holds.</summary>
public enum SpecPresetKind { Layout, Motion, Card, Style }

/// <summary>
/// A saved piece of composition the owner can apply somewhere else.
///
/// <para>The design system is data rather than code, which means a good arrangement can be
/// reused - and until this existed it could not be. Getting a grid right on one section and
/// wanting it on another meant setting every field again by hand, which is how two sections that
/// were meant to match end up almost matching.</para>
///
/// <para>The spec is stored as the same JSON the section stores, so a preset is exactly what was
/// saved rather than an approximation of it. That also means a preset written under an older
/// shape fails to load rather than loading wrongly, which is the behaviour ADR-4 chose
/// everywhere else.</para>
/// </summary>
public sealed class SpecPreset : AggregateRoot<SpecPresetId>
{
#pragma warning disable CS8618 // EF Core materialization
    private SpecPreset() { }
#pragma warning restore CS8618

    public const int MaxName = 60;
    public const int MaxSpecLength = 20_000;

    private SpecPreset(
        SpecPresetId id, PortfolioId portfolioId, string name, SpecPresetKind kind,
        string spec, DateTimeOffset createdAt) : base(id)
    {
        PortfolioId = portfolioId;
        Name = name;
        Kind = kind;
        Spec = spec;
        CreatedAt = createdAt;
    }

    public PortfolioId PortfolioId { get; private set; }
    public string Name { get; private set; }
    public SpecPresetKind Kind { get; private set; }

    /// <summary>The stored composition, in the shape its own snapshot record uses.</summary>
    public string Spec { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<SpecPreset> Create(
        PortfolioId portfolioId, string name, SpecPresetKind kind, string spec, IDateTimeProvider clock)
    {
        var check = Validate(name, spec);
        if (check.IsFailure) return Result<SpecPreset>.Fail(check.Error);

        return Result<SpecPreset>.Ok(new SpecPreset(
            SpecPresetId.New(), portfolioId, name.Trim(), kind, spec.Trim(), clock.UtcNow));
    }

    /// <summary>
    /// Renames or re-saves. The kind cannot change: a layout preset that became a motion preset
    /// would carry a payload nothing on the other side could read.
    /// </summary>
    public Result Update(string name, string spec)
    {
        var check = Validate(name, spec);
        if (check.IsFailure) return check;

        Name = name.Trim();
        Spec = spec.Trim();
        return Result.Ok();
    }

    private static Result Validate(string name, string spec)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxName)
            return Result.Fail(new Error("preset.name", $"A name is required (max {MaxName} chars)."));
        if (string.IsNullOrWhiteSpace(spec) || spec.Trim().Length > MaxSpecLength)
            return Result.Fail(new Error("preset.spec",
                $"A preset needs a stored spec (max {MaxSpecLength} chars)."));

        return Result.Ok();
    }
}
