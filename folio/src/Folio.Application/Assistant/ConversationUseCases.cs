using System.Text;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;

namespace Folio.Application.Assistant;

// The assistant's session management. The model that writes the prose is a port
// (IAssistantResponder); everything here is the part that must be right whether or not there is
// a model behind it - who may speak, what is remembered, and what stops for a confirmation.

public sealed record StartConversationCommand(
    string PortfolioSlug, string SessionKey, Guid? ActorId) : ICommand<ConversationDto>;

public sealed record SendMessageCommand(
    Guid ConversationId, string SessionKey, string Text) : ICommand<ConversationDto>;

public sealed record GetConversationQuery(Guid ConversationId, string SessionKey) : IQuery<ConversationDto>;

public sealed record ConfirmActionCommand(Guid ConversationId, string SessionKey) : ICommand<PendingActionDto>;

public sealed record RejectActionCommand(Guid ConversationId, string SessionKey) : ICommand<bool>;

public sealed record EndConversationCommand(Guid ConversationId, string SessionKey) : ICommand<bool>;

/// <summary>
/// "I'll pass this on": the visitor's message, with whatever they gave to be reached at, becomes
/// a private note in the owner's queue, and the owner is told. Answers with the note's id.
/// </summary>
public sealed record HandOffConversationCommand(
    Guid ConversationId, string SessionKey, string? Name, string? Email, string Message) : ICommand<Guid>;

public sealed class StartConversationHandler : ICommandHandler<StartConversationCommand, ConversationDto>
{
    private readonly IConversationRepository _conversations;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public StartConversationHandler(
        IConversationRepository conversations, IPortfolioRepository portfolios,
        IUserRepository users, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _portfolios = portfolios;
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<ConversationDto>> Handle(StartConversationCommand c, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(c.PortfolioSlug, ct);
        if (portfolio is null) return Result<ConversationDto>.Fail(ApplicationErrors.PortfolioNotFound);

        // The face is decided by who is asking, never by the caller. A visitor who could name
        // their own face could ask for the owner's copilot, which can change things.
        var face = ConversationFace.Visitor;
        UserId? ownerId = null;

        if (c.ActorId is { } actorId)
        {
            var actor = await UserAccess.RequireActiveUser(_users, actorId, ct);
            if (actor.IsFailure) return Result<ConversationDto>.Fail(actor.Error);

            if (portfolio.OwnerId == actor.Value.Id)
            {
                face = ConversationFace.Owner;
                ownerId = actor.Value.Id;
            }
        }

        var conversation = Conversation.Create(portfolio.Id, face, c.SessionKey, _clock, ownerId);
        if (conversation.IsFailure) return Result<ConversationDto>.Fail(conversation.Error);

        _conversations.Add(conversation.Value);
        await _uow.SaveChangesAsync(ct);

        return Result<ConversationDto>.Ok(ConversationMapper.FromDomain(conversation.Value));
    }
}

public sealed class SendMessageHandler : ICommandHandler<SendMessageCommand, ConversationDto>
{
    private readonly IConversationRepository _conversations;
    private readonly IAssistantResponder _responder;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SendMessageHandler(
        IConversationRepository conversations, IAssistantResponder responder,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _responder = responder;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<ConversationDto>> Handle(SendMessageCommand c, CancellationToken ct)
    {
        var found = await ConversationAccess.Open(_conversations, c.ConversationId, c.SessionKey, _clock, ct);
        if (found.IsFailure) return Result<ConversationDto>.Fail(found.Error);

        var conversation = found.Value;

        var asked = conversation.AddTurn(
            conversation.Face == ConversationFace.Owner ? TurnRole.Owner : TurnRole.Visitor,
            c.Text, _clock);
        if (asked.IsFailure) return Result<ConversationDto>.Fail(asked.Error);

        var reply = await _responder.Respond(conversation, c.Text, ct);
        if (reply.IsFailure) return Result<ConversationDto>.Fail(reply.Error);

        var answered = conversation.AddTurn(TurnRole.Assistant, reply.Value.Text, _clock);
        if (answered.IsFailure) return Result<ConversationDto>.Fail(answered.Error);

        // A proposal only ever reaches the owner's face; the aggregate refuses it on a visitor's,
        // so a responder that misbehaved could not turn a visitor session into a write path.
        if (reply.Value.Proposal is { } proposal)
        {
            var proposed = conversation.Propose(proposal.Tool, proposal.Arguments, _clock);
            if (proposed.IsFailure) return Result<ConversationDto>.Fail(proposed.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<ConversationDto>.Ok(ConversationMapper.FromDomain(conversation));
    }
}

public sealed class GetConversationHandler : IQueryHandler<GetConversationQuery, ConversationDto>
{
    private readonly IConversationRepository _conversations;
    private readonly IDateTimeProvider _clock;

    public GetConversationHandler(IConversationRepository conversations, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _clock = clock;
    }

    public async Task<Result<ConversationDto>> Handle(GetConversationQuery q, CancellationToken ct)
    {
        var found = await ConversationAccess.Open(_conversations, q.ConversationId, q.SessionKey, _clock, ct);

        return found.IsFailure
            ? Result<ConversationDto>.Fail(found.Error)
            : Result<ConversationDto>.Ok(ConversationMapper.FromDomain(found.Value));
    }
}

public sealed class ConfirmActionHandler : ICommandHandler<ConfirmActionCommand, PendingActionDto>
{
    private readonly IConversationRepository _conversations;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ConfirmActionHandler(
        IConversationRepository conversations, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<PendingActionDto>> Handle(ConfirmActionCommand c, CancellationToken ct)
    {
        var found = await ConversationAccess.Open(_conversations, c.ConversationId, c.SessionKey, _clock, ct);
        if (found.IsFailure) return Result<PendingActionDto>.Fail(found.Error);

        var action = found.Value.Confirm(_clock);
        if (action.IsFailure) return Result<PendingActionDto>.Fail(action.Error);

        await _uow.SaveChangesAsync(ct);

        // Handed back rather than executed here. The caller runs it through the ordinary handler,
        // with the ordinary authorization - the assistant never gets a second way into the domain.
        return Result<PendingActionDto>.Ok(
            new PendingActionDto(action.Value.Tool, action.Value.Arguments, action.Value.RequestedAt));
    }
}

public sealed class RejectActionHandler : ICommandHandler<RejectActionCommand, bool>
{
    private readonly IConversationRepository _conversations;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RejectActionHandler(
        IConversationRepository conversations, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(RejectActionCommand c, CancellationToken ct)
    {
        var found = await ConversationAccess.Open(_conversations, c.ConversationId, c.SessionKey, _clock, ct);
        if (found.IsFailure) return Result<bool>.Fail(found.Error);

        var rejected = found.Value.Reject(_clock);
        if (rejected.IsFailure) return Result<bool>.Fail(rejected.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class EndConversationHandler : ICommandHandler<EndConversationCommand, bool>
{
    private readonly IConversationRepository _conversations;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public EndConversationHandler(
        IConversationRepository conversations, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(EndConversationCommand c, CancellationToken ct)
    {
        var found = await ConversationAccess.Open(_conversations, c.ConversationId, c.SessionKey, _clock, ct);
        if (found.IsFailure) return Result<bool>.Fail(found.Error);

        var ended = found.Value.End(_clock);
        if (ended.IsFailure) return Result<bool>.Fail(ended.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// SPEC 3.3's human handoff, as the two aggregates agreeing: the feedback is the note, the
/// conversation is what decided and what raises the event. The session key is the authorization,
/// as on every other conversation route; nothing here needs an account, because the visitor
/// has none and the whole point is that they can still reach a person.
/// </summary>
public sealed class HandOffConversationHandler : ICommandHandler<HandOffConversationCommand, Guid>
{
    private readonly IConversationRepository _conversations;
    private readonly IPortfolioRepository _portfolios;
    private readonly IFeedbackRepository _feedback;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public HandOffConversationHandler(
        IConversationRepository conversations, IPortfolioRepository portfolios,
        IFeedbackRepository feedback, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _conversations = conversations;
        _portfolios = portfolios;
        _feedback = feedback;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(HandOffConversationCommand c, CancellationToken ct)
    {
        var found = await ConversationAccess.Open(_conversations, c.ConversationId, c.SessionKey, _clock, ct);
        if (found.IsFailure) return Result<Guid>.Fail(found.Error);

        var conversation = found.Value;

        var portfolio = await _portfolios.GetById(conversation.PortfolioId, ct);
        if (portfolio is null) return Result<Guid>.Fail(ApplicationErrors.PortfolioNotFound);

        var email = Mapping.Optional(c.Email, EmailAddress.Create);
        if (email.IsFailure) return Result<Guid>.Fail(email.Error);

        var author = Author.Create(c.Name, email.Value, null, "Asked through the assistant");
        if (author.IsFailure) return Result<Guid>.Fail(author.Error);

        var body = FeedbackBody.Create(Compose(c.Message, conversation));
        if (body.IsFailure) return Result<Guid>.Fail(body.Error);

        var note = Feedback.HandOff(portfolio.Id, portfolio.FeedbackPolicy, author.Value, body.Value, _clock);
        if (note.IsFailure) return Result<Guid>.Fail(note.Error);

        var handed = conversation.HandOff(note.Value.Id, _clock);
        if (handed.IsFailure) return Result<Guid>.Fail(handed.Error);

        _feedback.Add(note.Value);
        await _uow.SaveChangesAsync(ct);

        return Result<Guid>.Ok(note.Value.Id.Value);
    }

    /// <summary>
    /// The visitor's message first, then the tail of the conversation, within what a note holds.
    /// The owner reads this in the queue with no transcript beside it, and "could you call me?"
    /// means something different after six turns about a Unity contract.
    /// </summary>
    private static string Compose(string message, Conversation conversation)
    {
        var text = new StringBuilder((message ?? string.Empty).Trim());

        var recent = conversation.Turns
            .Where(t => t.Role is TurnRole.Visitor or TurnRole.Assistant)
            .OrderByDescending(t => t.Order)
            .Take(6)
            .Reverse()
            .ToList();

        if (recent.Count == 0) return text.ToString();

        text.Append("\n\n— the conversation so far —");

        foreach (var turn in recent)
        {
            var line = $"\n{turn.Role}: {turn.Text}";
            if (text.Length + line.Length > FeedbackBody.MaxLength) break;

            text.Append(line);
        }

        return text.ToString();
    }
}

internal static class ConversationAccess
{
    /// <summary>
    /// The conversation, if the caller holds the session key it was created with.
    ///
    /// <para>The key is the authorization. It has to be, because a visitor has no account -
    /// and it is why the key is compared here rather than trusted from the id alone: knowing a
    /// conversation id must not be enough to read somebody else's transcript.</para>
    /// </summary>
    public static async Task<Result<Conversation>> Open(
        IConversationRepository conversations, Guid id, string? sessionKey,
        IDateTimeProvider clock, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(sessionKey))
            return Result<Conversation>.Fail(ApplicationErrors.ConversationNotFound);

        var conversation = await conversations.GetById(new ConversationId(id), ct);
        if (conversation is null) return Result<Conversation>.Fail(ApplicationErrors.ConversationNotFound);

        if (!string.Equals(conversation.SessionKey, sessionKey.Trim(), StringComparison.Ordinal))
            return Result<Conversation>.Fail(ApplicationErrors.ConversationNotFound);

        // An expired session answers not-found rather than "expired": to somebody holding a dead
        // key, the difference is information about a conversation that is none of their business.
        if (conversation.IsExpired(clock))
            return Result<Conversation>.Fail(ApplicationErrors.ConversationNotFound);

        return Result<Conversation>.Ok(conversation);
    }
}

public static class ConversationMapper
{
    public static ConversationDto FromDomain(Conversation c) =>
        new(c.Id.Value, c.Face.ToString(), c.ExpiresAt,
            c.Turns.OrderBy(t => t.Order)
                .Select(t => new ConversationTurnDto(t.Order, t.Role.ToString(), t.Text, t.At))
                .ToList(),
            c.Pending is { } p ? new PendingActionDto(p.Tool, p.Arguments, p.RequestedAt) : null);
}
