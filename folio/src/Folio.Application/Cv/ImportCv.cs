using System.Text.RegularExpressions;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Portfolios;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Cv;

/// <summary>
/// SPEC §3.5: a CV in, a draft of the profile out. The model reads it when there is one; the
/// headings and dates are read by rule when there is not, or when the model could not. Nothing
/// is written here: the draft goes back to the owner, who confirms it with the next command.
/// </summary>
public sealed record ImportCvCommand(Guid ActorId, Guid PortfolioId, Stream Document) : ICommand<CvImportDraftDto>;

public sealed class ImportCvHandler : ICommandHandler<ImportCvCommand, CvImportDraftDto>
{
    /// <summary>Longer than any CV and shorter than what a model call should carry.</summary>
    public const int MaxCharacters = 60_000;

    private readonly IPortfolioRepository _portfolios;
    private readonly IDocumentTextExtractor _extractor;
    private readonly ICvParser _parser;

    public ImportCvHandler(IPortfolioRepository portfolios, IDocumentTextExtractor extractor, ICvParser parser)
    {
        _portfolios = portfolios;
        _extractor = extractor;
        _parser = parser;
    }

    public async Task<Result<CvImportDraftDto>> Handle(ImportCvCommand command, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetById(new PortfolioId(command.PortfolioId), ct);
        if (portfolio is null) return Result<CvImportDraftDto>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != command.ActorId)
            return Result<CvImportDraftDto>.Fail(ApplicationErrors.PortfolioForbidden);

        var text = await _extractor.ExtractText(command.Document, ct);
        if (text is null)
            return Result<CvImportDraftDto>.Fail(new Error("cv.unreadable",
                "The file is not a PDF this system can read; export the CV as a text PDF and try again."));
        if (string.IsNullOrWhiteSpace(text))
            return Result<CvImportDraftDto>.Fail(new Error("cv.no_text",
                "The PDF carries no text, only images; export it from the editor rather than scanning it."));

        if (text.Length > MaxCharacters) text = text[..MaxCharacters];

        var draft = _parser.IsAvailable ? await _parser.Parse(text, ct) : null;
        draft ??= CvTextReader.Read(text);

        return Result<CvImportDraftDto>.Ok(draft);
    }
}

/// <summary>
/// The owner's yes. Each part of the draft is written through the command that already owns
/// it, so every rule those commands enforce - an experience's dates, a skill's tier, the
/// profile's lengths - is enforced here too, and refused with the same code.
/// </summary>
public sealed record ConfirmCvImportCommand(
    Guid ActorId, Guid PortfolioId, CvImportDraftDto Draft,
    bool Profile = true, bool Experience = true, bool Education = true, bool Skills = true)
    : ICommand<CvImportResultDto>;

public sealed class ConfirmCvImportHandler : ICommandHandler<ConfirmCvImportCommand, CvImportResultDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly ITechnologyRepository _technologies;
    private readonly ICommandHandler<UpdatePortfolioProfileCommand, bool> _profile;
    private readonly ICommandHandler<ReplacePortfolioExperienceCommand, bool> _experience;
    private readonly ICommandHandler<ReplacePortfolioEducationCommand, bool> _education;
    private readonly ICommandHandler<ReplacePortfolioSkillsCommand, bool> _skills;
    private readonly IUnitOfWork _uow;

    public ConfirmCvImportHandler(
        IPortfolioRepository portfolios, ITechnologyRepository technologies,
        ICommandHandler<UpdatePortfolioProfileCommand, bool> profile,
        ICommandHandler<ReplacePortfolioExperienceCommand, bool> experience,
        ICommandHandler<ReplacePortfolioEducationCommand, bool> education,
        ICommandHandler<ReplacePortfolioSkillsCommand, bool> skills,
        IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _technologies = technologies;
        _profile = profile;
        _experience = experience;
        _education = education;
        _skills = skills;
        _uow = uow;
    }

    public async Task<Result<CvImportResultDto>> Handle(ConfirmCvImportCommand command, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetById(new PortfolioId(command.PortfolioId), ct);
        if (portfolio is null) return Result<CvImportResultDto>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != command.ActorId)
            return Result<CvImportResultDto>.Fail(ApplicationErrors.PortfolioForbidden);

        var draft = command.Draft;
        if (draft is null)
            return Result<CvImportResultDto>.Fail(new Error("cv.draft_required", "Confirm needs the draft to write."));

        var writeProfile = command.Profile && (draft.FullName ?? draft.Headline ?? draft.Bio ?? draft.Location) is not null;
        var writeExperience = command.Experience && draft.Experience is { Count: > 0 };
        var writeEducation = command.Education && draft.Education is { Count: > 0 };
        var writeSkills = command.Skills && draft.Skills is { Count: > 0 };

        if (!writeProfile && !writeExperience && !writeEducation && !writeSkills)
            return Result<CvImportResultDto>.Fail(new Error("cv.nothing_to_import",
                "The draft has nothing selected to write."));

        if (writeProfile)
        {
            var current = portfolio.Profile;
            var updated = await _profile.Handle(new UpdatePortfolioProfileCommand(
                command.ActorId, command.PortfolioId,
                draft.FullName ?? current.FullName,
                draft.Headline ?? current.Headline,
                draft.Bio ?? current.Bio,
                current.Avatar?.Value,
                draft.Location ?? current.Location,
                current.Availability.ToString(), current.AvailabilityNote), ct);
            if (updated.IsFailure) return Result<CvImportResultDto>.Fail(updated.Error);
        }

        if (writeExperience)
        {
            var replaced = await _experience.Handle(
                new ReplacePortfolioExperienceCommand(command.ActorId, command.PortfolioId, draft.Experience), ct);
            if (replaced.IsFailure) return Result<CvImportResultDto>.Fail(replaced.Error);
        }

        if (writeEducation)
        {
            var replaced = await _education.Handle(
                new ReplacePortfolioEducationCommand(command.ActorId, command.PortfolioId, draft.Education), ct);
            if (replaced.IsFailure) return Result<CvImportResultDto>.Fail(replaced.Error);
        }

        var created = 0;
        if (writeSkills)
        {
            // Names become technologies: the ones the taxonomy has, by name; the rest are made,
            // filed under Other, for the owner to re-file. A skill with no technology behind it
            // is not a shape this system has, and inventing one for the import would be a second
            // way of saying the same thing.
            var known = (await _technologies.List(ct)).ToList();
            var entries = new List<SkillDto>();
            foreach (var skill in draft.Skills.DistinctBy(s => s.Name.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                var name = skill.Name.Trim();
                if (name.Length == 0) continue;
                var technology = known.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
                if (technology is null)
                {
                    var made = Technology.Create(name, SlugFor(name, known), TechCategory.Other);
                    if (made.IsFailure) return Result<CvImportResultDto>.Fail(made.Error);
                    technology = made.Value;
                    _technologies.Add(technology);
                    known.Add(technology);
                    created++;
                }
                entries.Add(new SkillDto(technology.Id.Value, null, skill.Tier, skill.Level, null));
            }

            if (created > 0) await _uow.SaveChangesAsync(ct);

            var replaced = await _skills.Handle(
                new ReplacePortfolioSkillsCommand(command.ActorId, command.PortfolioId, entries), ct);
            if (replaced.IsFailure) return Result<CvImportResultDto>.Fail(replaced.Error);
        }

        return Result<CvImportResultDto>.Ok(new CvImportResultDto(
            writeProfile,
            writeExperience ? draft.Experience.Count : 0,
            writeEducation ? draft.Education.Count : 0,
            writeSkills ? draft.Skills.Count : 0,
            created));
    }

    /// <summary>"C#" is "csharp", "Node.js" is "node-js", "Go" is "go-tech", and a name that leaves nothing latin is "tech-" and a number.</summary>
    public static string SlugFor(string name, IReadOnlyList<Technology> taken)
    {
        var slug = name.ToLowerInvariant()
            .Replace("c#", "csharp", StringComparison.Ordinal)
            .Replace("c++", "cpp", StringComparison.Ordinal)
            .Replace(".net", "dotnet", StringComparison.Ordinal)
            .Replace("f#", "fsharp", StringComparison.Ordinal);
        slug = Regex.Replace(slug, @"[^a-z0-9]+", "-").Trim('-');
        if (slug.Length == 0) slug = "tech-" + Math.Abs(string.GetHashCode(name, StringComparison.OrdinalIgnoreCase) % 100_000);
        // "Go" and "R" are real names and too short for a slug; the suffix says what they are.
        if (slug.Length < Slug.MinLength) slug += "-tech";

        var candidate = slug;
        var n = 2;
        while (taken.Any(t => t.Slug.Value == candidate)) candidate = $"{slug}-{n++}";
        return candidate;
    }
}
