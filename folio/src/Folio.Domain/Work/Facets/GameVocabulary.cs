using Folio.Domain.Common;

namespace Folio.Domain.Work.Facets;

public enum Platform { Windows, MacOS, Linux, Web, Android, iOS, Switch, PlayStation, Xbox }

public enum InputMethod { KeyboardMouse, Gamepad, Touch, Motion }

/// <summary>
/// Honest scale. A game-jam entry and a released title are both worth showing, but showing them
/// as the same thing is the lie a portfolio is most tempted to tell, so the difference is a
/// required field rather than a matter of wording.
/// </summary>
public enum ReleaseStatus { Prototype, GameJam, Demo, EarlyAccess, Released, Cancelled }

public enum Storefront { Itch, Steam, GooglePlay, AppStore, GameJolt, Epic, Other }

public sealed record StorePage(Storefront Store, WebUrl Url);

/// <summary>
/// One system inside a game, described the way an engineer would ask about it: what problem
/// stood there, what approach was taken, and what it cost.
///
/// <para>This is the field that makes a game entry readable by an engineering audience without
/// writing the project up twice. The optional snippet, source link and clip let the same note
/// carry code, a repository anchor and a few seconds of the system running.</para>
/// </summary>
public sealed record SystemNote
{
    public const int MaxName = 80;
    public const int MaxProblem = 600;
    public const int MaxApproach = 1200;

    private SystemNote(int order, string name, string problem, string approach,
        string? language, string? snippet, WebUrl? source, MediaId? clip)
    {
        Order = order;
        Name = name;
        Problem = problem;
        Approach = approach;
        Language = language;
        Snippet = snippet;
        Source = source;
        Clip = clip;
    }

    public int Order { get; }
    public string Name { get; }
    public string Problem { get; }
    public string Approach { get; }
    public string? Language { get; }
    public string? Snippet { get; }
    public WebUrl? Source { get; }
    public MediaId? Clip { get; }

    public static Result<SystemNote> Create(int order, string name, string problem, string approach,
        string? language = null, string? snippet = null, WebUrl? source = null, MediaId? clip = null)
    {
        if (order < 0)
            return Result<SystemNote>.Fail(new Error("system.order", "System note order cannot be negative."));
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxName)
            return Result<SystemNote>.Fail(new Error("system.name", $"Name is required (max {MaxName} chars)."));
        if (string.IsNullOrWhiteSpace(problem) || problem.Trim().Length > MaxProblem)
            return Result<SystemNote>.Fail(new Error("system.problem", $"Problem is required (max {MaxProblem} chars)."));
        if (string.IsNullOrWhiteSpace(approach) || approach.Trim().Length > MaxApproach)
            return Result<SystemNote>.Fail(new Error("system.approach", $"Approach is required (max {MaxApproach} chars)."));

        // A snippet without a language cannot be highlighted, and a language without a snippet
        // describes nothing. Either both or neither.
        if (string.IsNullOrWhiteSpace(snippet) != string.IsNullOrWhiteSpace(language))
            return Result<SystemNote>.Fail(new Error("system.snippet",
                "A snippet needs a language, and a language needs a snippet."));

        return Result<SystemNote>.Ok(new SystemNote(
            order, name.Trim(), problem.Trim(), approach.Trim(),
            string.IsNullOrWhiteSpace(language) ? null : language.Trim(),
            string.IsNullOrWhiteSpace(snippet) ? null : snippet,
            source, clip));
    }
}
