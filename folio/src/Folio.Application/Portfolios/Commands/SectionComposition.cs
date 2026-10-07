using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Site;

namespace Folio.Application.Portfolios;

// Two things the composition system promised and no route could do. A section's design could be
// set and never taken off: ReplaceSections carries an omitted part over - rightly, so a reorder
// cannot wipe a design - which also meant nothing could clear one. And a preset could be saved
// and listed and never applied: "copy this grid to that section" was a sentence on the Presets
// screen with no request behind it.

/// <summary>Takes one part of a section's composition off: layout, motion, style, lens or card.</summary>
public sealed record ClearSectionPartCommand(Guid ActorId, Guid PortfolioId, string Key, string Part) : ICommand<bool>;

/// <summary>Puts a preset's spec on a section, in the part the preset's kind names.</summary>
public sealed record ApplyPresetCommand(Guid ActorId, Guid PortfolioId, string SectionKey, Guid PresetId) : ICommand<bool>;

public sealed class ClearSectionPartHandler : PortfolioCommandHandler<ClearSectionPartCommand>
{
    private readonly IDateTimeProvider _clock;

    public ClearSectionPartHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions,
        IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ClearSectionPartCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ClearSectionPartCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ClearSectionPartCommand c)
    {
        var section = SectionParts.Find(portfolio, c.Key);
        if (section.IsFailure) return section;

        PortfolioSection? cleared = c.Part.Trim().ToLowerInvariant() switch
        {
            "layout" => section.Value with { Layout = null },
            "motion" => section.Value with { Motion = null },
            "style" => section.Value with { Style = null },
            "lens" => section.Value with { Lens = null },
            "card" => section.Value with { Card = null },
            _ => null,
        };
        if (cleared is null)
            return Result.Fail(new Error("section.part", "A section's part is layout, motion, style, lens or card."));

        return portfolio.ReplaceSections(SectionParts.Swap(portfolio, cleared), _clock);
    }
}

public sealed class ApplyPresetHandler : PortfolioCommandHandler<ApplyPresetCommand>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ISpecPresetRepository _presets;
    private readonly IDateTimeProvider _clock;

    public ApplyPresetHandler(
        ISpecPresetRepository presets, IPortfolioRepository portfolios, IUnitOfWork uow,
        IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions)
    {
        _presets = presets;
        _clock = clock;
    }

    protected override Guid ActorOf(ApplyPresetCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ApplyPresetCommand c) => c.PortfolioId;

    protected override async Task<Result> ApplyAsync(Portfolio portfolio, ApplyPresetCommand c, CancellationToken ct)
    {
        // Another portfolio's preset is not found rather than forbidden, the way a stranger's
        // id is everywhere else: saying it exists would say something about somebody else.
        var preset = await _presets.GetById(new SpecPresetId(c.PresetId), ct);
        if (preset is null || preset.PortfolioId != portfolio.Id) return Result.Fail(ApplicationErrors.PresetNotFound);

        var section = SectionParts.Find(portfolio, c.SectionKey);
        if (section.IsFailure) return section;

        // The spec is the same JSON a section's part is written in - the shape the composition
        // schema documents - so applying it is reading it as that part and validating it the way
        // a section save would. A preset that no longer reads says so rather than half-applying.
        var applied = Read(preset, section.Value);
        if (applied.IsFailure) return applied;

        return portfolio.ReplaceSections(SectionParts.Swap(portfolio, applied.Value), _clock);
    }

    private static Result<PortfolioSection> Read(SpecPreset preset, PortfolioSection section)
    {
        try
        {
            return preset.Kind switch
            {
                SpecPresetKind.Layout => Map(preset, JsonSerializer.Deserialize<LayoutSpecDto>(preset.Spec, Json), CompositionMapper.ToDomain, v => section with { Layout = v }),
                SpecPresetKind.Motion => Map(preset, JsonSerializer.Deserialize<MotionSpecDto>(preset.Spec, Json), CompositionMapper.ToDomain, v => section with { Motion = v }),
                SpecPresetKind.Style => Map(preset, JsonSerializer.Deserialize<StyleSpecDto>(preset.Spec, Json), CompositionMapper.ToDomain, v => section with { Style = v }),
                SpecPresetKind.Card => Map(preset, JsonSerializer.Deserialize<CardSpecDto>(preset.Spec, Json), CompositionMapper.ToDomain, v => section with { Card = v }),
                _ => Shape(preset),
            };
        }
        catch (JsonException)
        {
            return Shape(preset);
        }
    }

    private static Result<PortfolioSection> Map<TDto, TSpec>(
        SpecPreset preset, TDto? dto, Func<TDto, Result<TSpec>> toDomain, Func<TSpec, PortfolioSection> put) where TDto : class
    {
        if (dto is null) return Shape(preset);
        var spec = toDomain(dto);
        return spec.IsFailure ? Result<PortfolioSection>.Fail(spec.Error) : Result<PortfolioSection>.Ok(put(spec.Value));
    }

    private static Result<PortfolioSection> Shape(SpecPreset preset) =>
        Result<PortfolioSection>.Fail(new Error("preset.shape",
            $"This preset's spec does not read as a {preset.Kind} spec; open it on the Presets screen and save it in the composition schema's shape."));
}

internal static class SectionParts
{
    public static Result<PortfolioSection> Find(Portfolio portfolio, string key)
    {
        var section = portfolio.Sections.FirstOrDefault(s => string.Equals(s.Key.Value, key?.Trim(), StringComparison.Ordinal));
        return section is null
            ? Result<PortfolioSection>.Fail(new Error("section.not_found", $"There is no section with the key '{key}'."))
            : Result<PortfolioSection>.Ok(section);
    }

    public static IReadOnlyList<PortfolioSection> Swap(Portfolio portfolio, PortfolioSection changed) =>
        portfolio.Sections.Select(s => s.Key == changed.Key ? changed : s).ToList();
}
