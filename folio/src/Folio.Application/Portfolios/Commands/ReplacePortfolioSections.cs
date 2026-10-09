using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioSectionsCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<SectionDto> Sections) : ICommand<bool>;

public sealed class ReplacePortfolioSectionsHandler : PortfolioCommandHandler<ReplacePortfolioSectionsCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioSectionsHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioSectionsCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioSectionsCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioSectionsCommand c)
    {
        // Composition supplied in the payload wins; anything omitted is carried over per section
        // kind, so a reorder that only meant to change order never wipes the design.
        var existing = portfolio.Sections.ToDictionary(s => s.Key.Value, StringComparer.Ordinal);

        var sections = Mapping.All(c.Sections, dto =>
        {
            var kind = Mapping.ToEnum<SectionKind>(dto.Kind, "section.kind");
            if (kind.IsFailure) return Result<PortfolioSection>.Fail(kind.Error);

            var key = Slug.Create(dto.Key);
            if (key.IsFailure) return Result<PortfolioSection>.Fail(key.Error);

            var filter = WorkFilterMapper.ToDomain(dto.Filter);
            if (filter.IsFailure) return Result<PortfolioSection>.Fail(filter.Error);

            // Carried over by key, not by kind: with three Work sections, kind no longer
            // identifies which one's design is being preserved.
            existing.TryGetValue(key.Value.Value, out var previous);

            var layout = previous?.Layout;
            if (dto.Layout is not null)
            {
                var mapped = CompositionMapper.ToDomain(dto.Layout);
                if (mapped.IsFailure) return Result<PortfolioSection>.Fail(mapped.Error);
                layout = mapped.Value;
            }

            var motion = previous?.Motion;
            if (dto.Motion is not null)
            {
                var mapped = CompositionMapper.ToDomain(dto.Motion);
                if (mapped.IsFailure) return Result<PortfolioSection>.Fail(mapped.Error);
                motion = mapped.Value;
            }

            var style = previous?.Style;
            if (dto.Style is not null)
            {
                var mapped = CompositionMapper.ToDomain(dto.Style);
                if (mapped.IsFailure) return Result<PortfolioSection>.Fail(mapped.Error);
                style = mapped.Value;
            }

            // Carried over like the design when it is omitted, and for the same reason: a reorder
            // that sends no lens must not quietly turn a section written for engineers into one
            // everybody sees. Sending an empty VisibleTo is how a lens is deliberately lifted.
            var lens = previous?.Lens;
            if (dto.Lens is not null)
            {
                var mapped = CompositionMapper.ToDomain(dto.Lens);
                if (mapped.IsFailure) return Result<PortfolioSection>.Fail(mapped.Error);
                lens = mapped.Value;
            }

            var card = previous?.Card;
            if (dto.Card is not null)
            {
                var mapped = CompositionMapper.ToDomain(dto.Card);
                if (mapped.IsFailure) return Result<PortfolioSection>.Fail(mapped.Error);
                card = mapped.Value;
            }

            // The faces it is shown on, carried over the same way when omitted.
            var faces = previous?.Faces;
            if (dto.Faces is not null)
            {
                var named = new List<Slug>();
                foreach (var face in dto.Faces)
                {
                    var slug = Slug.Create(face);
                    if (slug.IsFailure)
                        return Result<PortfolioSection>.Fail(new Error("portfolio.section_face",
                            $"A section is shown on this portfolio's faces; '{face}' is not one of them."));
                    named.Add(slug.Value);
                }
                faces = named;
            }

            return Result<PortfolioSection>.Ok(new PortfolioSection(
                kind.Value, key.Value, dto.Order, dto.IsVisible, dto.Title, filter.Value,
                layout, motion, style, lens, card, faces));
        });
        if (sections.IsFailure) return sections;

        return portfolio.ReplaceSections(sections.Value, _clock);
    }
}
