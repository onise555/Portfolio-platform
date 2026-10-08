using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Cv;

public sealed record UpdateCvSettingsCommand(
    Guid ActorId, Guid PortfolioId, string Lens,
    string? Headline, IReadOnlyList<CvSectionSettingDto>? Sections,
    IReadOnlyList<Guid>? Projects, bool AttachPdfToFirstAnswer) : ICommand<bool>;

/// <summary>
/// Shapes one lens's CV. The pieces put forward are checked against the portfolio's own work -
/// a CV that names a piece another portfolio holds, or one that never existed, would print a
/// blank where the reader was promised a project - which is why this handler asks the work
/// repository and overrides <c>ApplyAsync</c> rather than <c>Apply</c>.
/// </summary>
public sealed class UpdateCvSettingsHandler : PortfolioCommandHandler<UpdateCvSettingsCommand>
{
    private readonly IWorkItemRepository _work;
    private readonly IDateTimeProvider _clock;

    public UpdateCvSettingsHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow,
        IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions)
    {
        _work = work;
        _clock = clock;
    }

    protected override Guid ActorOf(UpdateCvSettingsCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UpdateCvSettingsCommand c) => c.PortfolioId;

    protected override async Task<Result> ApplyAsync(Portfolio portfolio, UpdateCvSettingsCommand c, CancellationToken ct)
    {
        var lens = Mapping.ToEnum<CvLens>(c.Lens, "cv.lens");
        if (lens.IsFailure) return Result.Fail(lens.Error);

        var sections = new List<CvSectionSetting>();
        foreach (var part in c.Sections ?? Array.Empty<CvSectionSettingDto>())
        {
            var kind = Mapping.ToEnum<CvSection>(part.Section, "cv.section");
            if (kind.IsFailure) return Result.Fail(kind.Error);
            sections.Add(new CvSectionSetting(kind.Value, part.Visible));
        }

        var chosen = (c.Projects ?? Array.Empty<Guid>()).Select(id => new WorkItemId(id)).ToList();
        if (chosen.Count > 0)
        {
            var own = (await _work.ListAll(portfolio.Id, publishedOnly: false, ct)).Select(w => w.Id).ToHashSet();
            if (chosen.Any(id => !own.Contains(id)))
                return Result.Fail(new Error("cv.projects_unknown", "Every piece on a CV must be one of this portfolio's own."));
        }

        var settings = CvLensSettings.Create(c.Headline, sections, chosen, c.AttachPdfToFirstAnswer);
        if (settings.IsFailure) return Result.Fail(settings.Error);

        return portfolio.UpdateCvSettings(lens.Value, settings.Value, _clock);
    }
}
