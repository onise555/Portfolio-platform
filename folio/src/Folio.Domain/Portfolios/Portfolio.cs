using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Feedbacks;
using Folio.Domain.Work;

namespace Folio.Domain.Portfolios;

public sealed class Portfolio : AggregateRoot<PortfolioId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Portfolio() { }
#pragma warning restore CS8618

    public const int MaxShowcaseItems = 4;

    private readonly List<PortfolioSection> _sections = new();
    private readonly List<WorkItemId> _showcase = new();
    private readonly List<ExperienceEntry> _experience = new();
    private readonly List<EducationEntry> _education = new();
    private readonly List<CertificateEntry> _certificates = new();
    private readonly List<AwardEntry> _awards = new();
    private readonly List<LanguageSkill> _languages = new();
    private readonly List<SkillEmphasis> _skills = new();
    private readonly List<Profession> _professions = new();
    private readonly List<ProfileTranslation> _profileTranslations = new();
    private readonly List<Collaborator> _collaborators = new();

    private Portfolio(PortfolioId id, UserId ownerId, Slug slug, Profile profile, ContactInfo contact) : base(id)
    {
        OwnerId = ownerId;
        Slug = slug;
        Profile = profile;
        Contact = contact;
        State = PublicationState.Draft;
        FeedbackPolicy = FeedbackPolicy.Default;
        Seo = SeoMetadata.Empty;
        DefaultLocale = Translation.Default;
    }

    public UserId OwnerId { get; private set; }
    public Slug Slug { get; private set; }
    public Profile Profile { get; private set; }
    public ContactInfo Contact { get; private set; }
    public PublicationState State { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public FeedbackPolicy FeedbackPolicy { get; private set; }
    public PresentationProfileId? ThemeId { get; private set; }

    /// <summary>
    /// The language this portfolio's own prose is written in, and the language new work items
    /// start out in.
    ///
    /// <para>English was not a default before this existed, it was an assumption: the sitemap
    /// declared <c>hreflang="en"</c> on every page, and a work item refused a translation into
    /// English on the grounds that English was already the title. For an owner writing in
    /// Georgian - which is most of the people this platform was designed around - both were
    /// simply wrong. The sitemap told a crawler the wrong language, which is worse than telling
    /// it nothing, and the one translation such an owner most wants to add was the one the domain
    /// refused.</para>
    ///
    /// <para>It lives here rather than on the work item because it is a property of the site:
    /// each item carries its own <c>PrimaryLanguage</c>, copied from this when it is created, so
    /// an owner who writes one case study in the other language is not fighting the model.</para>
    /// </summary>
    public string DefaultLocale { get; private set; } = Translation.Default;

    /// <summary>
    /// What a search engine and a shared link show for this portfolio.
    ///
    /// <para>A published portfolio is a page other people link to, and without this the renderer
    /// guesses a title and description from whatever text it finds first. The guess is usually the
    /// name and the opening line of a bio, which is the one place the owner has not written for a
    /// stranger. Stating it is how the first impression stops being an accident of layout.</para>
    ///
    /// <para>Starts at <see cref="SeoMetadata.Empty"/> rather than null, so a caller reading it
    /// never has to decide what an absent value means.</para>
    /// </summary>
    public SeoMetadata Seo { get; private set; }

    public IReadOnlyList<PortfolioSection> Sections => _sections;

    /// <summary>The profile in other languages; see <see cref="ProfileTranslation"/>.</summary>
    public IReadOnlyList<ProfileTranslation> ProfileTranslations => _profileTranslations;

    /// <summary>The languages this portfolio can be read in besides its own, for hreflang and a switch.</summary>
    public IReadOnlyList<string> TranslationLanguages => _profileTranslations.Select(t => t.Language).ToList();
    public IReadOnlyList<WorkItemId> Showcase => _showcase;
    public IReadOnlyList<ExperienceEntry> Experience => _experience;
    public IReadOnlyList<EducationEntry> Education => _education;
    public IReadOnlyList<CertificateEntry> Certificates => _certificates;
    /// <summary>The owner's own awards - the ones that name no single piece. A piece's awards live on the piece.</summary>
    public IReadOnlyList<AwardEntry> Awards => _awards;

    /// <summary>Who helps on this portfolio, in the order the owner added them (docs/ROLES.md).</summary>
    public IReadOnlyList<Collaborator> Collaborators => _collaborators;

    /// <summary>A handful: past ten, the owner no longer knows who is in their drafts.</summary>
    public const int MaxCollaborators = 10;

    /// <summary>Whether this account helps on the portfolio. The owner is not a collaborator.</summary>
    public bool IsCollaborator(UserId user) => _collaborators.Any(c => c.User == user);

    /// <summary>
    /// Lets someone help. Not the owner (they have it all already), not twice, not past
    /// <see cref="MaxCollaborators"/>. No public content changes, so no content event: nothing a
    /// reader sees moves until something they make is published - by the owner.
    /// </summary>
    public Result AddCollaborator(UserId user, IDateTimeProvider clock)
    {
        if (user == OwnerId)
            return Result.Fail(new Error("portfolio.collaborator_owner", "The owner already has the portfolio; they cannot also help on it."));
        if (IsCollaborator(user))
            return Result.Fail(new Error("portfolio.collaborator_exists", "This account already helps on the portfolio."));
        if (_collaborators.Count >= MaxCollaborators)
            return Result.Fail(new Error("portfolio.collaborators_limit", $"At most {MaxCollaborators} people can help on a portfolio."));

        _collaborators.Add(new Collaborator(user, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>Stops someone helping. What they made stays; it was the owner's all along.</summary>
    public Result RemoveCollaborator(UserId user)
    {
        var at = _collaborators.FindIndex(c => c.User == user);
        if (at < 0)
            return Result.Fail(new Error("portfolio.collaborator_not_found", "This account does not help on the portfolio."));
        _collaborators.RemoveAt(at);
        return Result.Ok();
    }
    public IReadOnlyList<LanguageSkill> Languages => _languages;
    public IReadOnlyList<SkillEmphasis> Skills => _skills;
    public IReadOnlyList<Profession> Professions => _professions;

    /// <summary>The profession Home shows to a visitor who has chosen nothing; null means all of it.</summary>
    public Profession? DefaultProfession => _professions.FirstOrDefault(p => p.IsDefault);

    public static Result<Portfolio> Create(UserId ownerId, Slug slug, Profile profile, ContactInfo contact)
    {
        var portfolio = new Portfolio(PortfolioId.New(), ownerId, slug, profile, contact);
        portfolio._sections.AddRange(DefaultSections());
        return Result<Portfolio>.Ok(portfolio);
    }

    private static IEnumerable<PortfolioSection> DefaultSections() => new[]
    {
        new PortfolioSection(SectionKind.Work, Slug.Create("work").Value, 0, true, null, WorkFilter.All),
        new PortfolioSection(SectionKind.About, Slug.Create("about").Value, 1, true, null, WorkFilter.All),
        new PortfolioSection(SectionKind.Skills, Slug.Create("skills").Value, 2, true, null, WorkFilter.All),
        new PortfolioSection(SectionKind.Testimonials, Slug.Create("testimonials").Value, 3, true, null, WorkFilter.All),
        new PortfolioSection(SectionKind.Contact, Slug.Create("contact").Value, 4, true, null, WorkFilter.All)
    };

    /// <summary>
    /// Raises <see cref="ProfileUpdated"/>, because the profile is what every cached public
    /// surface is built from - the CV, the JSON-LD graph, the page header. Changing it silently
    /// left all three showing the previous name until they expired on their own.
    /// </summary>
    public Result UpdateProfile(Profile profile, IDateTimeProvider clock)
    {
        Profile = profile;
        Raise(new ProfileUpdated(Id, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Upsert, as for a work item: translating again replaces the previous version. A
    /// translation into the portfolio's own language is refused for the same reason there.
    /// </summary>
    public Result SetProfileTranslation(ProfileTranslation translation, IDateTimeProvider clock)
    {
        if (string.Equals(translation.Language, DefaultLocale, StringComparison.Ordinal))
            return Result.Fail(new Error("translation.primary",
                $"{DefaultLocale} is this portfolio's own language and is written on the profile itself."));
        _profileTranslations.RemoveAll(t => string.Equals(t.Language, translation.Language, StringComparison.Ordinal));
        _profileTranslations.Add(translation);
        Raise(new ProfileUpdated(Id, clock.UtcNow));
        return Result.Ok();
    }

    public Result RemoveProfileTranslation(string? language, IDateTimeProvider clock)
    {
        var code = Translation.Normalise(language);
        var removed = _profileTranslations.RemoveAll(t => string.Equals(t.Language, code, StringComparison.Ordinal));
        if (removed == 0)
            return Result.Fail(new Error("translation.not_found", "There is no translation in that language."));
        Raise(new ProfileUpdated(Id, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// The headline, bio and availability note in a language, falling back field by field to
    /// the profile's own text, with the language actually served. A half-translated profile
    /// never shows a Georgian headline over an empty bio: the bio comes from the original.
    /// </summary>
    public (string? Headline, string? Bio, string? AvailabilityNote, string Language) ProfileIn(string? language)
    {
        var match = TranslationFor(language);
        return match is null
            ? (Profile.Headline, Profile.Bio, Profile.AvailabilityNote, DefaultLocale)
            : (match.Headline ?? Profile.Headline, match.Bio ?? Profile.Bio,
               match.AvailabilityNote ?? Profile.AvailabilityNote, match.Language);
    }

    /// <summary>"Answers in" in a language, falling back to the profile's own words.</summary>
    public string? ResponseTimeIn(string? language) =>
        TranslationFor(language)?.ResponseTime ?? Profile.ResponseTime;

    /// <summary>Where the owner is, in a language, falling back to the profile's own words.</summary>
    public string? LocationIn(string? language) =>
        TranslationFor(language)?.Location ?? Profile.Location;

    /// <summary>
    /// A face's headline and bio in a language, falling back field by field to the face's own
    /// words and then to the profile's: a face without a bio of its own says the profile's.
    /// </summary>
    public (string? Headline, string? Bio) FaceIn(Profession face, string? language)
    {
        var match = TranslationFor(language);
        var words = match is not null && match.Faces.TryGetValue(face.Slug.Value, out var w) ? w : null;
        var profile = ProfileIn(language);
        return (words?.Headline ?? face.Headline, words?.Bio ?? face.Bio ?? profile.Bio);
    }

    /// <summary>A section's title in a language, or the owner's own custom title, or null for the kind's default.</summary>
    public string? SectionTitleIn(PortfolioSection section, string? language)
    {
        var match = TranslationFor(language);
        return match is not null && match.SectionTitles.TryGetValue(section.Key.Value, out var title)
            ? title
            : section.CustomTitle;
    }

    private ProfileTranslation? TranslationFor(string? language)
    {
        var code = Translation.Normalise(language);
        return code.Length == 0 ? null
            : _profileTranslations.FirstOrDefault(t => string.Equals(t.Language, code, StringComparison.Ordinal));
    }

    public Result UpdateContact(ContactInfo contact, IDateTimeProvider clock)
    {
        Contact = contact;
        Raise(new PortfolioContentChanged(Id, "Contact", clock.UtcNow));
        return Result.Ok();
    }

    public Result UpdateSeo(SeoMetadata seo, IDateTimeProvider clock)
    {
        Seo = seo;
        Raise(new PortfolioContentChanged(Id, "Seo", clock.UtcNow));
        return Result.Ok();
    }

    public Result UpdateFeedbackPolicy(FeedbackPolicy policy, IDateTimeProvider clock)
    {
        FeedbackPolicy = policy;
        Raise(new PortfolioContentChanged(Id, "FeedbackPolicy", clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>How each lens's CV is shaped; every lens reads as the default until the owner shapes it.</summary>
    public CvSettings CvSettings { get; private set; } = CvSettings.Default;

    public Result UpdateCvSettings(CvLens lens, CvLensSettings settings, IDateTimeProvider clock)
    {
        CvSettings = CvSettings.With(lens, settings);
        Raise(new PortfolioContentChanged(Id, "CvSettings", clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Changes the language the portfolio speaks. Existing work items keep the language they were
    /// written in - this is not a translation, and silently relabelling finished prose would put
    /// the wrong hreflang on every one of them, which is the exact bug this field exists to fix.
    /// </summary>
    public Result SetDefaultLocale(string? locale, IDateTimeProvider clock)
    {
        if (!Translation.IsSupported(locale))
            return Result.Fail(new Error("portfolio.locale",
                $"Supported languages are {string.Join(", ", Translation.Supported)}."));

        // A translation into the new default would be a second profile in the same language
        // that nothing knows how to choose between - the rule a work item applies to its own.
        if (_profileTranslations.Any(t => t.Language == Translation.Normalise(locale)))
            return Result.Fail(new Error("translation.primary",
                "The profile is translated into that language; remove the translation first."));

        DefaultLocale = Translation.Normalise(locale);
        Raise(new PortfolioContentChanged(Id, "DefaultLocale", clock.UtcNow));
        return Result.Ok();
    }

    public Result SetTheme(PresentationProfileId? themeId, IDateTimeProvider clock)
    {
        ThemeId = themeId;
        Raise(new PortfolioThemeChanged(Id, themeId, clock.UtcNow));
        return Result.Ok();
    }

    public Result ReplaceSections(IReadOnlyList<PortfolioSection> sections, IDateTimeProvider clock)
    {
        if (sections.Count == 0)
            return Result.Fail(new Error("portfolio.sections_invalid", "At least one section is required."));

        // Keyed, not kinded. Three Work sections - Engineering, Games, Film - are the point of
        // this portfolio; what must not repeat is the key that addresses one of them.
        if (sections.Select(s => s.Key.Value).Distinct().Count() != sections.Count)
            return Result.Fail(new Error("portfolio.sections_invalid", "Each section key may appear only once."));

        var orders = sections.Select(s => s.Order).OrderBy(o => o).ToList();
        for (var i = 0; i < orders.Count; i++)
        {
            if (orders[i] != i)
                return Result.Fail(new Error("portfolio.sections_invalid",
                    "Section orders must be contiguous starting at 0."));
        }

        var faces = _professions.Select(p => p.Slug).ToHashSet();
        foreach (var section in sections)
        {
            if (section.Motion is not null &&
                section.Motion.Trigger is MotionTrigger.OnHover or MotionTrigger.OnPress)
                return Result.Fail(new Error("portfolio.section_motion",
                    "Section motion cannot use hover/press triggers."));

            // A band is shown on the portfolio's own faces, each named once.
            if (section.Faces is { Count: > 0 } named)
            {
                if (named.Distinct().Count() != named.Count)
                    return Result.Fail(new Error("portfolio.section_face", "A section names each face once."));
                if (named.FirstOrDefault(f => !faces.Contains(f)) is { } unknown)
                    return Result.Fail(new Error("portfolio.section_face",
                        $"A section is shown on this portfolio's faces; '{unknown.Value}' is not one of them."));
            }
        }

        var ordered = sections.OrderBy(s => s.Order).ToList();
        _sections.Clear();
        _sections.AddRange(ordered);
        Raise(new PortfolioContentChanged(Id, "Sections", clock.UtcNow));
        return Result.Ok();
    }

    public Result SetShowcase(IReadOnlyList<WorkItemId> workItemIds, IDateTimeProvider clock)
    {
        if (workItemIds.Count > MaxShowcaseItems)
            return Result.Fail(new Error("portfolio.showcase_limit",
                $"Showcase can hold at most {MaxShowcaseItems} items."));
        if (workItemIds.Distinct().Count() != workItemIds.Count)
            return Result.Fail(new Error("portfolio.showcase_duplicate", "Showcase items must be unique."));

        var copy = workItemIds.ToList();
        _showcase.Clear();
        _showcase.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Showcase", clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Forgets a work item cited as evidence behind any skill, because that item no longer exists.
    ///
    /// <para>Evidence is the strongest thing this model claims - a skill is not a self-assessment,
    /// it names the work that proves it - which is exactly why a citation pointing at nothing is
    /// worse here than an ordinary broken link. It lived in <c>SkillsJson</c>, where no foreign
    /// key and no reference guard could see it, and nothing removed it when the work went.</para>
    ///
    /// <para>Rebuilt through the factory rather than mutated, because a SkillEmphasis is a value:
    /// and returned as a bool rather than a Result, because a cleanup that can be refused is not
    /// a cleanup. The factory cannot fail here - dropping an id from a list breaks no rule it
    /// enforces - and if a future rule made it fail, that skill is left exactly as it was rather
    /// than the whole portfolio being abandoned half-cleaned.</para>
    /// </summary>
    public bool DropEvidence(WorkItemId workItemId, IDateTimeProvider clock)
    {
        var touched = false;
        var rebuilt = new List<SkillEmphasis>(_skills.Count);

        foreach (var skill in _skills)
        {
            if (!skill.Evidence.Contains(workItemId))
            {
                rebuilt.Add(skill);
                continue;
            }

            var kept = skill.Evidence.Where(e => e != workItemId).ToList();
            var replacement = SkillEmphasis.Create(
                skill.Technology, skill.Tier, skill.Note, skill.Level, skill.Disciplines, kept);

            rebuilt.Add(replacement.IsSuccess ? replacement.Value : skill);
            touched |= replacement.IsSuccess;
        }

        if (!touched) return false;

        _skills.Clear();
        _skills.AddRange(rebuilt);
        Raise(new PortfolioContentChanged(Id, "Skills", clock.UtcNow));
        return true;
    }

    /// <summary>
    /// Says that a link this portfolio cites has stopped answering.
    ///
    /// <para>The portfolio is not changed by it. A dead link is a fact about the world rather than
    /// about the page, and removing the citation stays the owner's decision - a repository made
    /// private for a week should not quietly disappear from their own record of what they built.
    /// So this raises the event and touches nothing else.</para>
    ///
    /// <para>It goes through the aggregate rather than being written by the checker directly, for
    /// the reason every other notification does: the outbox, the routing, the quiet hours and the
    /// urgency floor all hang off a raised event, and a second path to the owner would honour none
    /// of them.</para>
    /// </summary>
    public void ReportRottedLink(string url, int status, string where, IDateTimeProvider clock) =>
        Raise(new LinkRotted(Id, url, status, where, clock.UtcNow));

    /// <summary>
    /// Somebody asked for the CV. Raised for the same reason and in the same way as
    /// <see cref="ReportRottedLink"/>: nothing about the portfolio changes, and routing it through
    /// the aggregate is what makes the owner's channels, quiet hours and urgency floor apply to it
    /// like they apply to everything else.
    /// </summary>
    public void RecordCvRequest(string email, string? name, string? context, IDateTimeProvider clock) =>
        Raise(new CvRequested(Id, email, name, context, clock.UtcNow));

    public Result ReplaceExperience(IReadOnlyList<ExperienceEntry> entries, IDateTimeProvider clock)
    {
        if (entries.Count > 20)
            return Result.Fail(new Error("portfolio.experience_limit", "At most 20 experience entries."));
        var copy = entries.ToList();
        _experience.Clear();
        _experience.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Experience", clock.UtcNow));
        return Result.Ok();
    }

    public Result ReplaceEducation(IReadOnlyList<EducationEntry> entries, IDateTimeProvider clock)
    {
        if (entries.Count > 20)
            return Result.Fail(new Error("portfolio.education_limit", "At most 20 education entries."));
        var copy = entries.ToList();
        _education.Clear();
        _education.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Education", clock.UtcNow));
        return Result.Ok();
    }

    public Result ReplaceCertificates(IReadOnlyList<CertificateEntry> entries, IDateTimeProvider clock)
    {
        if (entries.Count > 30)
            return Result.Fail(new Error("portfolio.certificates_limit", "At most 30 certificates."));
        var copy = entries.ToList();
        _certificates.Clear();
        _certificates.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Certificates", clock.UtcNow));
        return Result.Ok();
    }

    public const int MaxAwards = 20;

    /// <summary>
    /// A scholarship, a jury prize for a body of work, a placement that names the person and
    /// not a piece: these had nowhere to live, because an award was a fact about a work item.
    /// Replaced whole, like the certificates; the Awards section and the CV list them beside
    /// the pieces' own.
    /// </summary>
    public Result ReplaceAwards(IReadOnlyList<AwardEntry> entries, IDateTimeProvider clock)
    {
        if (entries.Count > MaxAwards)
            return Result.Fail(new Error("portfolio.awards_limit", $"At most {MaxAwards} awards."));
        _awards.Clear();
        _awards.AddRange(entries);
        Raise(new PortfolioContentChanged(Id, "Awards", clock.UtcNow));
        return Result.Ok();
    }


    public Result ReplaceLanguages(IReadOnlyList<LanguageSkill> entries, IDateTimeProvider clock)
    {
        if (entries.Count > 10)
            return Result.Fail(new Error("portfolio.languages_limit", "At most 10 languages."));
        if (entries.Select(l => l.Name.ToLowerInvariant()).Distinct().Count() != entries.Count)
            return Result.Fail(new Error("portfolio.languages_duplicate", "Languages must be unique."));
        var copy = entries.ToList();
        _languages.Clear();
        _languages.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Languages", clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// The professions, replaced whole like every other list here. Exactly one is default when
    /// there are any: an owner who marks none gets the first, an owner who marks two is told,
    /// because Home cannot show two portfolios at once.
    /// </summary>
    public Result ReplaceProfessions(IReadOnlyList<Profession> entries, IDateTimeProvider clock)
    {
        if (entries.Count > 8)
            return Result.Fail(new Error("portfolio.professions_limit", "At most 8 professions."));
        if (entries.Select(p => p.Slug.Value).Distinct().Count() != entries.Count)
            return Result.Fail(new Error("portfolio.professions_duplicate", "Each profession needs its own slug."));

        var defaults = entries.Count(p => p.IsDefault);
        if (defaults > 1)
            return Result.Fail(new Error("portfolio.professions_default", "Only one profession can be the default."));

        var copy = entries.ToList();
        if (copy.Count > 0 && defaults == 0) copy[0] = copy[0].AsDefault(true);

        _professions.Clear();
        _professions.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Professions", clock.UtcNow));

        // A band shown on a face that is gone is shown on the faces it has left; one left with
        // none is switched off rather than shown on every face, which nobody chose.
        var kept = copy.Select(p => p.Slug).ToHashSet();
        var pruned = false;
        for (var i = 0; i < _sections.Count; i++)
        {
            if (_sections[i].Faces is not { Count: > 0 } named || named.All(kept.Contains)) continue;
            var left = named.Where(kept.Contains).ToList();
            _sections[i] = _sections[i] with { Faces = left, IsVisible = _sections[i].IsVisible && left.Count > 0 };
            pruned = true;
        }
        if (pruned) Raise(new PortfolioContentChanged(Id, "Sections", clock.UtcNow));
        return Result.Ok();
    }

    // A taxonomy merge. Each goes through the ordinary Replace method, so every rule a list obeys
    // is checked on the merged list too and the ordinary content-changed notice is raised. Ok(false)
    // means the portfolio held nothing to change.

    /// <summary>
    /// Skills naming either technology become one skill: the first one in the list keeps its
    /// place and its tier, level and note, and a second emphasis on the same technology - which
    /// the list refuses - is dropped rather than failing the merge.
    /// </summary>
    public Result<bool> RepointTechnology(TechnologyId from, TechnologyId into, IDateTimeProvider clock)
    {
        var inSkills = _skills.Any(s => s.Technology == from);
        var inHistory = _experience.Any(e => e.Technologies.Contains(from));
        if (!inSkills && !inHistory) return Result<bool>.Ok(false);

        if (inSkills)
        {
            var merged = _skills.Select(s => s.WithTechnology(from, into))
                .GroupBy(s => s.Technology).Select(g => g.First()).ToList();
            var replaced = ReplaceSkillEmphases(merged, clock);
            if (replaced.IsFailure) return Result<bool>.Fail(replaced.Error);
        }

        // A job's tags name the survivor; one that named both keeps it once.
        if (inHistory)
        {
            var history = ReplaceExperience(_experience.Select(e => e.WithTechnology(from, into)).ToList(), clock);
            if (history.IsFailure) return Result<bool>.Fail(history.Error);
        }
        return Result<bool>.Ok(true);
    }

    public Result<bool> RepointTag(TagId from, TagId into, IDateTimeProvider clock)
    {
        if (!_sections.Any(s => s.Filter.Tags.Contains(from))) return Result<bool>.Ok(false);

        var replaced = ReplaceSections(
            _sections.Select(s => s with { Filter = s.Filter.WithTag(from, into) }).ToList(), clock);
        return replaced.IsFailure ? Result<bool>.Fail(replaced.Error) : Result<bool>.Ok(true);
    }

    public Result<bool> RepointDiscipline(DisciplineId from, DisciplineId into, IDateTimeProvider clock)
    {
        var touched = false;

        Result Apply<T>(List<T> list, Func<T, T> swap, Func<IReadOnlyList<T>, Result> replace) where T : class
        {
            var next = list.Select(swap).ToList();
            if (next.Zip(list).All(p => ReferenceEquals(p.First, p.Second))) return Result.Ok();
            touched = true;
            return replace(next);
        }

        foreach (var step in new Func<Result>[]
        {
            () => Apply(_sections, s => s.Filter.Disciplines.Contains(from) ? s with { Filter = s.Filter.WithDiscipline(from, into) } : s,
                l => ReplaceSections(l, clock)),
            () => Apply(_skills, s => s.WithDiscipline(from, into), l => ReplaceSkillEmphases(l, clock)),
            () => Apply(_experience, e => e.WithDiscipline(from, into), l => ReplaceExperience(l, clock)),
            () => Apply(_education, e => e.WithDiscipline(from, into), l => ReplaceEducation(l, clock)),
            () => Apply(_certificates, c => c.WithDiscipline(from, into), l => ReplaceCertificates(l, clock)),
            () => Apply(_professions, p => p.WithDiscipline(from, into), l => ReplaceProfessions(l, clock)),
        })
        {
            var result = step();
            if (result.IsFailure) return Result<bool>.Fail(result.Error);
        }

        return Result<bool>.Ok(touched);
    }

    public Result ReplaceSkillEmphases(IReadOnlyList<SkillEmphasis> entries, IDateTimeProvider clock)
    {
        if (entries.Count > 15)
            return Result.Fail(new Error("portfolio.skills_limit", "At most 15 curated skills."));
        if (entries.Select(s => s.Technology).Distinct().Count() != entries.Count)
            return Result.Fail(new Error("portfolio.skills_duplicate", "Each technology may be emphasized once."));
        var copy = entries.ToList();
        _skills.Clear();
        _skills.AddRange(copy);
        Raise(new PortfolioContentChanged(Id, "Skills", clock.UtcNow));
        return Result.Ok();
    }

    public Result Publish(IDateTimeProvider clock)
    {
        if (State == PublicationState.Published)
            return Result.Fail(new Error("portfolio.already_published", "Portfolio is already published."));
        if (!Profile.IsComplete)
            return Result.Fail(new Error("portfolio.profile_incomplete",
                "Profile needs a headline before publishing."));
        if (!_sections.Any(s => s.IsVisible))
            return Result.Fail(new Error("portfolio.no_visible_sections",
                "At least one visible section is required."));

        State = PublicationState.Published;
        PublishedAt = clock.UtcNow;
        Raise(new PortfolioPublished(Id, Slug.Value, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Takes the portfolio back off the public web.
    ///
    /// <para>Takes a clock so it can raise <see cref="PortfolioUnpublished"/>. Withdrawal has to
    /// announce itself for the same reason publishing does, and with more urgency: everything
    /// holding a cached copy of the public answer is, until told, still serving content the
    /// owner has just decided should not be served.</para>
    /// </summary>
    public Result Unpublish(IDateTimeProvider clock)
    {
        if (State != PublicationState.Published)
            return Result.Fail(new Error("portfolio.not_published", "Only a published portfolio can be unpublished."));

        State = PublicationState.Draft;
        PublishedAt = null;

        Raise(new PortfolioUnpublished(Id, Slug.Value, clock.UtcNow));
        return Result.Ok();
    }

    public Result ChangeSlug(Slug newSlug, IDateTimeProvider clock)
    {
        if (newSlug.Value == Slug.Value) return Result.Ok();
        var old = Slug;
        Slug = newSlug;
        if (State == PublicationState.Published)
            Raise(new PortfolioSlugChanged(Id, old.Value, newSlug.Value, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Every media asset the portfolio itself refers to: the avatar, the og:image, and each
    /// certificate's image. See <see cref="Work.WorkItem.MediaReferences"/> for why.
    /// </summary>
    public IReadOnlySet<MediaId> MediaReferences()
    {
        var ids = new HashSet<MediaId>();
        if (Profile.Avatar is { } avatar) ids.Add(avatar);
        if (Seo.OgImage is { } og) ids.Add(og);
        foreach (var c in _certificates)
            if (c.Image is { } image) ids.Add(image);
        return ids;
    }
}
