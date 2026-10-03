using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.TestKit;

/// <summary>
/// The ObjectMother SPEC 21 asks for: aggregates that are valid by default, so a test states
/// only the thing it is about.
///
/// <para>The problem this solves is not typing. It is that a test built by hand buries its own
/// subject: twelve lines of construction with one meaningful value somewhere in the middle reads
/// as setup rather than as a scenario, and the reader cannot tell which of the twelve the
/// assertion depends on.</para>
///
/// <para>The second reason is churn. A new required field on <c>WorkItem</c> breaks one builder
/// here rather than every test that ever constructed one - which is what makes adding a field to
/// a well-tested aggregate a five-minute job instead of an afternoon.</para>
/// </summary>
public static class Some
{
    public static WorkItemBuilder WorkItem() => new();

    public static PortfolioBuilder Portfolio() => new();

    public static UserBuilder User() => new();

    /// <summary>A body that passes the markdown safety check and the minimum length.</summary>
    public static Markdown Markdown(string? text = null) =>
        Domain.Common.Markdown.Create(text ?? "A paragraph of ordinary prose about the work.").Value;
}

public sealed class WorkItemBuilder
{
    private PortfolioId _portfolio = PortfolioId.New();
    private string _title = "Subtitle translator";
    private string _summary = "Georgian subtitles are rare, so this makes them.";
    private string _slug = "subtitle-translator";
    private DateOnly _from = new(2025, 1, 1);
    private DateOnly? _to;
    private List<DisciplineId> _disciplines = [DisciplineId.New()];
    private readonly List<WorkFacet> _facets = [];
    private IDateTimeProvider? _publish;
    private MediaId? _cover;

    public WorkItemBuilder In(PortfolioId portfolio) { _portfolio = portfolio; return this; }
    public WorkItemBuilder Titled(string title) { _title = title; return this; }
    public WorkItemBuilder Summarised(string summary) { _summary = summary; return this; }
    public WorkItemBuilder At(string slug) { _slug = slug; return this; }

    public WorkItemBuilder Spanning(DateOnly from, DateOnly? to = null)
    {
        _from = from;
        _to = to;
        return this;
    }

    public WorkItemBuilder Under(params DisciplineId[] disciplines)
    {
        _disciplines = disciplines.ToList();
        return this;
    }

    public WorkItemBuilder WithFilm(TimeSpan? duration = null)
    {
        var film = FilmFacet.Create(
            format: FilmFormat.ShortFilm,
            role: ProductionRole.Director,
            duration: duration,
            video: null,
            poster: null,
            client: null,
            tools: Array.Empty<ToolId>(),
            aspect: null,
            spokenLanguage: "ka",
            subtitles: Array.Empty<string>(),
            externalUrl: WebUrl.Create("https://example.com/film").Value,
            credits: Array.Empty<Credit>());

        _facets.Add(Required(film, nameof(WithFilm)));
        return this;
    }

    public WorkItemBuilder WithCode(string? repository = null)
    {
        // At least one technology, because the facet requires it. A builder that passed none
        // would silently produce an item with no code facet at all.
        var code = CodeFacet.Create(
            techStack: [TechnologyId.New()],
            repository: WebUrl.Create(repository ?? "https://github.com/example/repo").Value,
            live: null,
            package: null,
            myRole: "Backend",
            teamSize: 1,
            stats: null);

        _facets.Add(Required(code, nameof(WithCode)));
        return this;
    }

    /// <summary>
    /// Publishes on build. A cover and a block are added first, because the aggregate refuses to
    /// publish without them - so a test that wants a published item does not have to know that.
    /// </summary>
    public WorkItemBuilder Published(IDateTimeProvider clock)
    {
        _publish = clock;
        _cover ??= MediaId.New();
        return this;
    }

    /// <summary>
    /// Turns a failed factory into a loud failure at the point of construction.
    ///
    /// <para>The first version of this builder wrote <c>if (result.IsSuccess) add(...)</c>, which
    /// meant a facet whose arguments were invalid was silently not added - and the test then
    /// failed somewhere else entirely, pointing at the assertion rather than at the fixture.
    /// A builder that quietly produces the wrong thing is worse than one that will not build.</para>
    /// </summary>
    private static TFacet Required<TFacet>(Result<TFacet> result, string builder)
        where TFacet : WorkFacet =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException(
                $"{builder}() produced an invalid facet: {result.Error.Code} - {result.Error.Message}");

    private WorkItemBuilder Apply(WorkItem item)
    {
        foreach (var facet in _facets) item.SetFacet(facet);
        return this;
    }

    public WorkItem Build()
    {
        var item = Folio.Domain.Work.WorkItem.Create(
            _portfolio, _title, _summary,
            Slug.Create(_slug).Value,
            DateRange.Create(_from, _to).Value,
            _disciplines).Value;

        Apply(item);

        if (_publish is { } clock)
        {
            if (_cover is { } cover) item.SetCover(cover);

            item.ReplaceBlocks([RichTextBlock.Create(0, Some.Markdown()).Value]);

            // Publishing needs a facet as well as a cover and a block. A test asking for a
            // published item should not have to know that, so one is added when none was named.
            if (_facets.Count == 0) WithCode().Apply(item);

            var published = item.Publish(clock);

            if (published.IsFailure)
                throw new InvalidOperationException(
                    $"Published() could not publish: {published.Error.Code} - {published.Error.Message}");
        }

        return item;
    }
}

public sealed class PortfolioBuilder
{
    private UserId _owner = UserId.New();
    private string _slug = "onise-dev";
    private string _fullName = "Onise Tsotskhalashvili";
    private string _headline = "Fullstack developer";
    private string _email = "owner@example.com";
    private IDateTimeProvider? _publish;

    public PortfolioBuilder OwnedBy(UserId owner) { _owner = owner; return this; }
    public PortfolioBuilder At(string slug) { _slug = slug; return this; }
    public PortfolioBuilder Named(string fullName) { _fullName = fullName; return this; }
    public PortfolioBuilder Headlined(string headline) { _headline = headline; return this; }
    public PortfolioBuilder Reachable(string email) { _email = email; return this; }
    public PortfolioBuilder Published(IDateTimeProvider clock) { _publish = clock; return this; }

    public Portfolio Build()
    {
        var portfolio = Folio.Domain.Portfolios.Portfolio.Create(
            _owner,
            Slug.Create(_slug).Value,
            Profile.Create(_fullName, _headline).Value,
            ContactInfo.Create(EmailAddress.Create(_email).Value).Value).Value;

        if (_publish is { } clock) portfolio.Publish(clock);

        return portfolio;
    }
}

public sealed class UserBuilder
{
    private string _email = "owner@example.com";
    private string _displayName = "Onise";
    private UserRole _role = UserRole.Owner;
    private IDateTimeProvider _clock = new FixedClock();

    public UserBuilder WithEmail(string email) { _email = email; return this; }
    public UserBuilder Named(string displayName) { _displayName = displayName; return this; }
    public UserBuilder AsRole(UserRole role) { _role = role; return this; }
    public UserBuilder On(IDateTimeProvider clock) { _clock = clock; return this; }

    public User Build() =>
        Folio.Domain.Users.User.Register(
            EmailAddress.Create(_email).Value, _displayName, _role, _clock).Value;
}
