using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Domain.Threads;

/// <summary>
/// A named throughline: one skill, claimed once and proved in more than one discipline.
///
/// <para>This is the feature that turns three separate practices into one engineer. Technology is
/// a weak link: C# joins an API to a Unity project and says nothing at all about a film, so a
/// shared language only ever proves that two projects happened to pick the same tool. A skill is
/// the strong link, and until this type existed the portfolio recorded it nowhere. "Pipelines" is
/// CI/CD on the backend, the asset pipeline in Unity, and the script-to-still-to-clip-to-cut
/// chain in the film. That is not three hobbies; it is one skill, proved three times.</para>
///
/// <para>The invariant that defines the type is that <see cref="Evidence"/> spans at least two
/// distinct <see cref="DisciplineId"/> values, which is why it is checked in <see cref="Create"/>
/// and again in every mutator that replaces evidence. Evidence drawn from one discipline is a
/// tag, not a throughline: it says only what the work item already said about itself, and a page
/// of single-discipline threads would repeat the technology list under a grander heading.</para>
/// </summary>
public sealed class Thread : AggregateRoot<ThreadId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Thread() { }
#pragma warning restore CS8618

    public const int MaxTitleLength = 80;
    public const int MaxClaimLength = 300;
    public const int MinEvidence = 2;
    public const int MaxEvidence = 12;

    private readonly List<ThreadEvidence> _evidence = new();

    private readonly List<ThreadTranslation> _translations = new();

    private Thread(ThreadId id, PortfolioId portfolioId, Slug slug, string title, string claim, int order)
        : base(id)
    {
        PortfolioId = portfolioId;
        Slug = slug;
        Title = title;
        Claim = claim;
        Order = order;
    }

    public PortfolioId PortfolioId { get; private set; }

    /// <summary>
    /// How this thread is reached. A thread is the one thing here that is worth sending on its
    /// own - "look at how the pipeline argument holds across three disciplines" is a link, not a
    /// scroll position - and until it had a slug it could only be fetched inside the list of all
    /// threads, or by a guid that nobody puts in a message.
    ///
    /// <para>Separate from <see cref="Title"/> rather than derived from it on read, for the same
    /// reason work items and pages keep theirs: renaming a heading must not silently break every
    /// link that was already sent.</para>
    /// </summary>
    public Slug Slug { get; private set; }

    /// <summary>
    /// The name of the skill, short enough to be read as a heading: "Pipelines", "Iteration",
    /// "Systems that other people have to use".
    /// </summary>
    public string Title { get; private set; }

    /// <summary>
    /// One sentence saying what the thread claims. It is required because a title on its own is
    /// a label, and a label is what the reader is being asked to take on trust.
    /// </summary>
    public string Claim { get; private set; }

    /// <summary>
    /// Where this thread sits among the others. The order is decided once, by the person whose
    /// portfolio it is, rather than argued about at every place threads are listed.
    /// </summary>
    public int Order { get; private set; }

    /// <summary>
    /// The proofs, each citing one piece of work, the discipline it is being read as here, and
    /// what it proves. Between <see cref="MinEvidence"/> and <see cref="MaxEvidence"/> of them:
    /// one proof cannot span two disciplines, and past a dozen the reader stops reading and the
    /// thread has become a list.
    ///
    /// <para>The same work item may not be cited twice. Citing one project under two headings
    /// does not make a second proof, and a thread leaning on a single project is a description of
    /// that project wearing a skill's name.</para>
    /// </summary>
    public IReadOnlyList<ThreadEvidence> Evidence => _evidence;

    /// <summary>
    /// Forgets a piece of work this thread cited, because that work no longer exists.
    ///
    /// <para>The thread is kept: a throughline is an argument somebody made, and it survives one
    /// of its citations going away exactly as an essay survives a dead link. ThreadEvidence
    /// requires a work item, so the citation is removed rather than emptied.</para>
    /// </summary>
    public bool DropEvidence(WorkItemId workItemId) =>
        _evidence.RemoveAll(e => e.Work == workItemId) > 0;

    public static Result<Thread> Create(
        PortfolioId portfolioId, Slug slug, string title, string claim, int order,
        IReadOnlyList<ThreadEvidence> evidence)
    {
        var naming = ValidateNaming(title, claim);
        if (naming.IsFailure) return Result<Thread>.Fail(naming.Error);

        var placing = ValidateOrder(order);
        if (placing.IsFailure) return Result<Thread>.Fail(placing.Error);

        var thread = new Thread(ThreadId.New(), portfolioId, slug, title.Trim(), claim.Trim(), order);

        // The two-discipline rule lives in one place and Create goes through it, so a thread
        // cannot be born in a state that ReplaceEvidence would refuse to put it back into.
        var proved = thread.ReplaceEvidence(evidence);
        if (proved.IsFailure) return Result<Thread>.Fail(proved.Error);

        return Result<Thread>.Ok(thread);
    }

    public IReadOnlyList<ThreadTranslation> Translations => _translations;

    /// <summary>Upsert: translating again replaces the previous version rather than adding one.</summary>
    public Result SetTranslation(ThreadTranslation translation)
    {
        _translations.RemoveAll(t => string.Equals(t.Language, translation.Language, StringComparison.Ordinal));
        _translations.Add(translation);
        return Result.Ok();
    }

    public Result RemoveTranslation(string? language)
    {
        var code = Translation.Normalise(language);
        var removed = _translations.RemoveAll(t => string.Equals(t.Language, code, StringComparison.Ordinal));
        return removed == 0
            ? Result.Fail(new Error("translation.not_found", "There is no translation in that language."))
            : Result.Ok();
    }

    /// <summary>The title and claim in a language, or the thread's own; language null means its own.</summary>
    public (string Title, string Claim, string? Language) InLanguage(string? language)
    {
        var code = Translation.Normalise(language);
        var match = code.Length == 0 ? null
            : _translations.FirstOrDefault(t => string.Equals(t.Language, code, StringComparison.Ordinal));
        return match is null ? (Title, Claim, null) : (match.Title, match.Claim, match.Language);
    }

    public Result Rename(string title, string claim)
    {
        var check = ValidateNaming(title, claim);
        if (check.IsFailure) return check;

        Title = title.Trim();
        Claim = claim.Trim();
        return Result.Ok();
    }

    /// <summary>
    /// Moves the thread to a new address. The old one keeps answering: the use case records an
    /// owner redirect from it, because a throughline is listed in the sitemap and so is held by
    /// search engines as well as by whoever it was sent to. Renaming is <see cref="Rename"/> and
    /// does not touch this.
    /// </summary>
    public Result ChangeSlug(Slug slug)
    {
        Slug = slug;
        return Result.Ok();
    }

    public Result Reorder(int order)
    {
        var check = ValidateOrder(order);
        if (check.IsFailure) return check;

        Order = order;
        return Result.Ok();
    }

    /// <summary>
    /// Swaps the whole set of proofs. Whole-set replacement rather than add and remove, because
    /// the rules are about the set and not about any one entry: dropping a proof can take the
    /// last discipline away with it, and an aggregate that had to pass through a one-discipline
    /// state to reach a legal one would have no invariant left worth the name.
    /// </summary>
    /// <summary>A taxonomy merge: every proof filed under one discipline is filed under the other.</summary>
    public Result<bool> RepointDiscipline(DisciplineId from, DisciplineId into)
    {
        if (!_evidence.Any(e => e.Discipline == from)) return Result<bool>.Ok(false);

        var replaced = ReplaceEvidence(_evidence.Select(e => e.WithDiscipline(from, into)).ToList());
        return replaced.IsFailure ? Result<bool>.Fail(replaced.Error) : Result<bool>.Ok(true);
    }

    public Result ReplaceEvidence(IReadOnlyList<ThreadEvidence> evidence)
    {
        var check = ValidateEvidence(evidence);
        if (check.IsFailure) return check;

        var copy = evidence.ToList();
        _evidence.Clear();
        _evidence.AddRange(copy);
        return Result.Ok();
    }

    private static Result ValidateNaming(string title, string claim)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitleLength)
            return Result.Fail(new Error("thread.title", $"Title is required (max {MaxTitleLength} chars)."));
        if (string.IsNullOrWhiteSpace(claim) || claim.Trim().Length > MaxClaimLength)
            return Result.Fail(new Error("thread.claim", $"Claim is required (max {MaxClaimLength} chars)."));
        return Result.Ok();
    }

    private static Result ValidateOrder(int order) =>
        order < 0
            ? Result.Fail(new Error("thread.order", "Order cannot be negative."))
            : Result.Ok();

    private static Result ValidateEvidence(IReadOnlyList<ThreadEvidence> evidence)
    {
        if (evidence.Count is < MinEvidence or > MaxEvidence)
            return Result.Fail(new Error("thread.evidence",
                $"A thread carries between {MinEvidence} and {MaxEvidence} pieces of evidence."));

        if (evidence.Select(e => e.Work).Distinct().Count() != evidence.Count)
            return Result.Fail(new Error("thread.evidence_duplicate",
                "One work item may be cited once in a thread."));

        // The line between a throughline and a tag. Two proofs from the same practice show that
        // the practice was done twice, which is what a discipline listing already shows.
        if (evidence.Select(e => e.Discipline).Distinct().Count() < 2)
            return Result.Fail(new Error("thread.single_discipline",
                "A throughline has to be proved in at least two disciplines."));

        return Result.Ok();
    }
}

/// <summary>
/// One proof: a piece of work, the discipline it is being read as here, and what it proves.
///
/// <para><see cref="Discipline"/> is carried on the evidence rather than looked up from the work
/// item, because the same project can be cited under either of the practices it belongs to and
/// the thread has to say which one it is leaning on. That is also what makes the
/// two-discipline rule checkable at all.</para>
///
/// <para><see cref="Anchor"/> points at the exact block inside the case study, so a reader who
/// follows a proof lands on the paragraph that supports it instead of on the top of a long page
/// with the claim left to their patience.</para>
/// </summary>
public sealed record ThreadEvidence
{
    public const int MaxNote = 300;

    private ThreadEvidence(WorkItemId work, DisciplineId discipline, string note, BlockId? anchor)
    {
        Work = work;
        Discipline = discipline;
        Note = note;
        Anchor = anchor;
    }

    public WorkItemId Work { get; }
    public DisciplineId Discipline { get; private init; }

    /// <summary>The same proof filed under another discipline, for a taxonomy merge.</summary>
    public ThreadEvidence WithDiscipline(DisciplineId from, DisciplineId into) =>
        Discipline == from ? this with { Discipline = into } : this;

    public string Note { get; }
    public BlockId? Anchor { get; }

    public static Result<ThreadEvidence> Create(
        WorkItemId work, DisciplineId discipline, string note, BlockId? anchor = null)
    {
        // Without the note the entry is a link, and a list of links back to the same projects is
        // the navigation the portfolio already has. The note is the argument.
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > MaxNote)
            return Result<ThreadEvidence>.Fail(new Error("evidence.note",
                $"Note is required (max {MaxNote} chars)."));

        return Result<ThreadEvidence>.Ok(new ThreadEvidence(work, discipline, note.Trim(), anchor));
    }
}
