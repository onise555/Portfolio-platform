using Folio.Domain.Common;

namespace Folio.Domain.Assistant;

/// <summary>Which of the assistant's two faces this session belongs to. SPEC 16.</summary>
public enum ConversationFace
{
    /// <summary>A visitor asking about the work. Grounded, read-only, and forgotten when the session ends.</summary>
    Visitor,

    /// <summary>The owner's copilot: digests, drafts, and commands that change things.</summary>
    Owner,
}

public enum TurnRole { Visitor, Assistant, Owner, System }

/// <summary>
/// One line of the transcript.
/// </summary>
public sealed record ConversationTurn(
    int Order, TurnRole Role, string Text, DateTimeOffset At,
    // The published paths an assistant answer was grounded in, kept with the answer so a
    // transcript read later still shows where each one came from - not only the last.
    IReadOnlyList<string>? Citations = null)
{
    public const int MaxCitations = 10;

    public const int MaxTextLength = 8_000;

    public static Result<ConversationTurn> Create(int order, TurnRole role, string? text, DateTimeOffset at)
    {
        if (order < 0)
            return Result<ConversationTurn>.Fail(new Error("turn.order", "Turn order cannot be negative."));

        if (string.IsNullOrWhiteSpace(text))
            return Result<ConversationTurn>.Fail(new Error("turn.empty", "A turn needs text."));

        if (text.Length > MaxTextLength)
            return Result<ConversationTurn>.Fail(new Error("turn.too_long",
                $"A turn is at most {MaxTextLength} characters."));

        return Result<ConversationTurn>.Ok(new ConversationTurn(order, role, text.Trim(), at));
    }
}

/// <summary>
/// An action the assistant proposed and will not take until a person says so.
///
/// <para>SPEC 16.1 draws the line: answering a question is autonomous, but anything that reaches
/// outside - sending mail, publishing, unpublishing, minting a share link - always stops for a
/// confirm step. Modelling the pending action as state rather than as a prompt convention is
/// what makes that rule survive a model that has been talked into ignoring its instructions.</para>
/// </summary>
public sealed record PendingAction(string Tool, string Arguments, DateTimeOffset RequestedAt)
{
    public const int MaxArgumentsLength = 4_000;

    public static Result<PendingAction> Create(string? tool, string? arguments, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(tool))
            return Result<PendingAction>.Fail(new Error("action.tool", "An action names a tool."));

        var payload = arguments ?? "{}";

        if (payload.Length > MaxArgumentsLength)
            return Result<PendingAction>.Fail(new Error("action.too_long",
                $"Action arguments are at most {MaxArgumentsLength} characters."));

        return Result<PendingAction>.Ok(new PendingAction(tool.Trim(), payload, at));
    }
}

/// <summary>
/// An assistant session and its transcript: the eighth aggregate SPEC 1.1 names, and the one
/// that did not exist. A search for it over the source returned a single hit, and that hit was
/// the enum value <c>LanguageProficiency.Conversational</c>.
///
/// <para><b>Privacy is the defining invariant, not a feature.</b> SPEC 16.2 says a visitor is
/// remembered only within the session and that cross-visit recognition is not done. So a visitor
/// conversation carries no user, expires on its own, and is keyed by an opaque session key that
/// nothing else in the system can join to a person. The rule is enforced in
/// <see cref="Create"/>: a Visitor conversation with a <see cref="UserId"/> is refused, because
/// the moment one exists the transcript becomes a record of what a named person read.</para>
///
/// <para>The transcript is capped rather than unbounded. A session that can grow forever is a
/// way to fill a disk with a single open browser tab.</para>
/// </summary>
public sealed class Conversation : AggregateRoot<ConversationId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Conversation() { }
#pragma warning restore CS8618

    public const int MaxTurns = 200;
    public const int MaxSessionKeyLength = 100;

    /// <summary>
    /// How long a visitor session may live. Short on purpose: it is the mechanism that makes
    /// "only within the session" true rather than merely intended.
    /// </summary>
    public static readonly TimeSpan VisitorLifetime = TimeSpan.FromHours(4);

    /// <summary>The owner's copilot keeps context across a working day, not across a session.</summary>
    public static readonly TimeSpan OwnerLifetime = TimeSpan.FromDays(1);

    private readonly List<ConversationTurn> _turns = new();

    private Conversation(
        ConversationId id, PortfolioId portfolioId, ConversationFace face,
        string sessionKey, UserId? ownerId, DateTimeOffset startedAt, DateTimeOffset expiresAt)
        : base(id)
    {
        PortfolioId = portfolioId;
        Face = face;
        SessionKey = sessionKey;
        OwnerId = ownerId;
        StartedAt = startedAt;
        LastActivityAt = startedAt;
        ExpiresAt = expiresAt;
    }

    public PortfolioId PortfolioId { get; private set; }
    public ConversationFace Face { get; private set; }

    /// <summary>
    /// An opaque key for the browser session. Deliberately not an identity: nothing joins it to
    /// a person, and it is useless once the conversation has expired.
    /// </summary>
    public string SessionKey { get; private set; }

    /// <summary>Set only on the owner's face. Null on a visitor's, and refused if supplied.</summary>
    public UserId? OwnerId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset LastActivityAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public IReadOnlyList<ConversationTurn> Turns => _turns;

    /// <summary>
    /// The action waiting on a person. At most one: an assistant holding several unconfirmed
    /// intentions at once is one whose confirm step nobody can reason about.
    /// </summary>
    public PendingAction? Pending { get; private set; }

    public bool IsExpired(IDateTimeProvider clock) => clock.UtcNow >= ExpiresAt;

    public static Result<Conversation> Create(
        PortfolioId portfolioId, ConversationFace face, string? sessionKey,
        IDateTimeProvider clock, UserId? ownerId = null)
    {
        if (string.IsNullOrWhiteSpace(sessionKey))
            return Result<Conversation>.Fail(new Error("conversation.session", "A session key is required."));

        if (sessionKey.Length > MaxSessionKeyLength)
            return Result<Conversation>.Fail(new Error("conversation.session",
                $"A session key is at most {MaxSessionKeyLength} characters."));

        // The privacy rule, enforced rather than documented. A visitor transcript tied to a user
        // is a record of what a named person read, which SPEC 16.2 rules out.
        if (face == ConversationFace.Visitor && ownerId is not null)
            return Result<Conversation>.Fail(new Error("conversation.visitor_anonymous",
                "A visitor conversation cannot be attached to a user."));

        if (face == ConversationFace.Owner && ownerId is null)
            return Result<Conversation>.Fail(new Error("conversation.owner_required",
                "An owner conversation names the owner it belongs to."));

        var lifetime = face == ConversationFace.Visitor ? VisitorLifetime : OwnerLifetime;

        return Result<Conversation>.Ok(new Conversation(
            ConversationId.New(), portfolioId, face, sessionKey.Trim(), ownerId,
            clock.UtcNow, clock.UtcNow.Add(lifetime)));
    }

    public Result AddTurn(TurnRole role, string? text, IDateTimeProvider clock, IReadOnlyList<string>? citations = null)
    {
        if (IsExpired(clock))
            return Result.Fail(new Error("conversation.expired", "This conversation has ended."));

        // The role has to belong to the face. A visitor turn in the owner's copilot, or an owner
        // turn in a visitor session, would be a transcript that misattributes who said what.
        var allowed = Face == ConversationFace.Visitor
            ? role is TurnRole.Visitor or TurnRole.Assistant or TurnRole.System
            : role is TurnRole.Owner or TurnRole.Assistant or TurnRole.System;

        if (!allowed)
            return Result.Fail(new Error("conversation.role_mismatch",
                $"A {role} turn does not belong in a {Face} conversation."));

        if (_turns.Count >= MaxTurns)
            return Result.Fail(new Error("conversation.too_long",
                $"A conversation holds at most {MaxTurns} turns."));

        var turn = ConversationTurn.Create(_turns.Count, role, text, clock.UtcNow);
        if (turn.IsFailure) return Result.Fail(turn.Error);

        // Only an answer cites anything, and only so many links fit under one.
        var cited = role == TurnRole.Assistant && citations is { Count: > 0 }
            ? citations.Distinct(StringComparer.Ordinal).Take(ConversationTurn.MaxCitations).ToList()
            : null;

        _turns.Add(turn.Value with { Citations = cited });
        LastActivityAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>
    /// Records that the assistant wants to do something outward-facing, and stops.
    /// </summary>
    public Result Propose(string? tool, string? arguments, IDateTimeProvider clock)
    {
        if (IsExpired(clock))
            return Result.Fail(new Error("conversation.expired", "This conversation has ended."));

        // A visitor's assistant does things for the visitor and nothing to the owner's site: it
        // may propose the visitor tools (a CV to their own address, a message, a call, a link
        // made for them) and never an owner's action - there is no confirm step available to a
        // visitor that would make publishing somebody else's portfolio acceptable.
        if (Face == ConversationFace.Visitor && !AssistantToolNames.IsVisitorTool(tool))
            return Result.Fail(new Error("conversation.visitor_readonly",
                "A visitor conversation can only ask for what the assistant does for visitors."));

        if (Pending is not null)
            return Result.Fail(new Error("conversation.action_pending",
                "An action is already waiting for confirmation."));

        var action = PendingAction.Create(tool, arguments, clock.UtcNow);
        if (action.IsFailure) return Result.Fail(action.Error);

        Pending = action.Value;
        LastActivityAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>
    /// Clears the pending action and hands it back, so the caller runs it through the ordinary
    /// handler - the same one the API uses, with the same authorization. The assistant never
    /// gets a second path into the domain.
    /// </summary>
    public Result<PendingAction> Confirm(IDateTimeProvider clock)
    {
        if (IsExpired(clock))
            return Result<PendingAction>.Fail(new Error("conversation.expired", "This conversation has ended."));

        if (Pending is not { } action)
            return Result<PendingAction>.Fail(new Error("conversation.no_action",
                "There is nothing waiting for confirmation."));

        Pending = null;
        LastActivityAt = clock.UtcNow;
        return Result<PendingAction>.Ok(action);
    }

    public Result Reject(IDateTimeProvider clock)
    {
        if (Pending is null)
            return Result.Fail(new Error("conversation.no_action",
                "There is nothing waiting for confirmation."));

        Pending = null;
        LastActivityAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>
    /// The visitor asked for a person, and the assistant has written it down as <paramref name="feedbackId"/>.
    ///
    /// <para>The transcript gets a line, so the visitor sees that it happened rather than wondering,
    /// and the event goes out, so the owner hears now rather than when they next open the queue.
    /// Only a visitor's conversation: the owner's copilot has nobody to hand off to.</para>
    /// </summary>
    public Result HandOff(FeedbackId feedbackId, IDateTimeProvider clock)
    {
        if (IsExpired(clock))
            return Result.Fail(new Error("conversation.expired", "This conversation has ended."));

        if (Face != ConversationFace.Visitor)
            return Result.Fail(new Error("conversation.visitor_only",
                "Only a visitor's conversation can be handed off; the owner is already here."));

        var noted = AddTurn(TurnRole.System, "Passed on to the owner.", clock);
        if (noted.IsFailure) return noted;

        Raise(new ConversationHandedOff(Id, PortfolioId, feedbackId, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Ends the session now. The transcript is dropped rather than kept: for a visitor there is
    /// nothing the system is entitled to remember afterwards, and for the owner an ended session
    /// is one they chose to end.
    /// </summary>
    public Result End(IDateTimeProvider clock)
    {
        _turns.Clear();
        Pending = null;
        ExpiresAt = clock.UtcNow;
        LastActivityAt = clock.UtcNow;
        return Result.Ok();
    }
}
