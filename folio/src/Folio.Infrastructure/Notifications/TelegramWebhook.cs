using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Folio.Application.Abstractions;
using Folio.Application.Assistant;
using Folio.Application.Auth;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Application.Notifications;
using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>Whether an update at the webhook may be read at all.</summary>
public enum TelegramWebhookAdmission
{
    /// <summary>No secret is configured, so the route is not open. ADR-25.</summary>
    NotConfigured,

    /// <summary>The secret token was missing or wrong.</summary>
    Refused,

    Accepted,
}

/// <summary>
/// The door in front of the webhook: the one check that tells Telegram apart from anybody who
/// found the route.
///
/// <para>Pure, so it can be proved without a host. A webhook that approves feedback is a write
/// endpoint with no session on it; this comparison is its whole authorization, and the kind of
/// thing that is worth a test that does not depend on how the endpoint happens to read a
/// header.</para>
/// </summary>
public static class TelegramWebhookGate
{
    /// <summary>Set by <c>setWebhook(secret_token)</c>; Telegram sends it on every update.</summary>
    public const string HeaderName = "X-Telegram-Bot-Api-Secret-Token";

    public static readonly Error NotConfigured = new("telegram.webhook_not_found",
        "No Telegram webhook secret is configured, so this route is not open.");

    public static readonly Error Refused = new("telegram.webhook_refused",
        "The webhook secret token is missing or wrong.");

    public static TelegramWebhookAdmission Check(TelegramOptions options, string? presented)
    {
        if (!options.AcceptsWebhooks) return TelegramWebhookAdmission.NotConfigured;

        if (string.IsNullOrEmpty(presented)) return TelegramWebhookAdmission.Refused;

        // Constant time, because a secret compared byte by byte leaks its length and its prefix
        // to anybody who can measure the answer.
        var expected = Encoding.UTF8.GetBytes(options.WebhookSecret);
        var given = Encoding.UTF8.GetBytes(presented);

        return CryptographicOperations.FixedTimeEquals(expected, given)
            ? TelegramWebhookAdmission.Accepted
            : TelegramWebhookAdmission.Refused;
    }
}

/// <summary>What the processor did with an update. Reported back so a caller - and a test - can tell.</summary>
public enum TelegramWebhookOutcome
{
    /// <summary>Not from the owner's chat, or not something this bot answers. Telegram still gets 200.</summary>
    Ignored,

    Approved,
    Rejected,

    /// <summary>The reply button: a forced-reply prompt was sent and the next reply to it posts the text.</summary>
    ReplyRequested,

    Replied,

    /// <summary>The copilot answered a message from the owner's chat (C40).</summary>
    Answered,

    /// <summary>The owner pressed something the domain would not allow; the reason went back to the chat.</summary>
    Refused,

    /// <summary><c>/start</c> with a link code: the chat that sent it is now the portfolio's.</summary>
    Linked,

    /// <summary>"Not me - sign it out" under a new-device notice: that one session is over.</summary>
    SessionEnded,
}

/// <summary>
/// The other half of the buttons: what happens when one is pressed.
///
/// <para>SPEC 5 chooses Telegram because "you put [Approve] [Reject] [Reply] right in the message
/// and moderate feedback from your phone". The buttons went out with the notice; this is what
/// answers them. Every press runs the same use case the admin runs - <c>ModerateFeedback</c>,
/// <c>ReplyToFeedback</c> - as the portfolio's owner, so the phone has no second way into the
/// domain and no rule the admin enforces is skipped from it.</para>
///
/// <para>Only the owner's chat is honoured. The chat id is looked up against what the owner
/// connected in their notification settings; an update from any other chat is ignored and
/// answered 200, because telling a stranger that their press was refused tells them the route
/// is live and that there is something behind it to refuse. The one message read from a chat
/// nobody has connected is <c>/start</c> with a link code, because connecting that chat is what
/// it is for; the code is what authorizes it.</para>
///
/// <para>The update is read as a <see cref="JsonElement"/> rather than bound to a record. Telegram
/// sends dozens of members this system has no use for and adds more with every release, and the
/// API refuses unknown members on every bound request body - which is right for this API's own
/// contract and would make the webhook break on the next Bot API version.</para>
/// </summary>
public sealed class TelegramWebhookProcessor
{
    /// <summary>The callback data under a feedback notice: an action and the feedback it is about.</summary>
    private static readonly Regex CallbackData = new(
        @"^fb:(approve|reject|reply):([0-9a-fA-F]{32}|[0-9a-fA-F-]{36})$", RegexOptions.Compiled);

    /// <summary>The button under a new-device notice: the session it is about.</summary>
    private static readonly Regex SessionData = new(
        @"^ss:end:([0-9a-fA-F]{32})$", RegexOptions.Compiled);

    /// <summary>The prompt the reply button sends, which the owner's reply then quotes.</summary>
    private static readonly Regex ReplyPrompt = new(
        @"Reply to feedback ([0-9a-fA-F]{32})", RegexOptions.Compiled);

    public const string RejectionReason = "Rejected from Telegram.";

    private readonly FolioDbContext _db;
    private readonly ITelegramClient _telegram;
    private readonly ICommandHandler<ModerateFeedbackCommand, bool> _moderate;
    private readonly ICommandHandler<ReplyToFeedbackCommand, bool> _reply;
    private readonly ICommandHandler<StartConversationCommand, ConversationDto> _start;
    private readonly ICommandHandler<SendMessageCommand, ConversationDto> _send;
    private readonly ICommandHandler<ConfirmActionCommand, PendingActionDto> _confirm;
    private readonly ICommandHandler<RejectActionCommand, bool> _rejectAction;
    private readonly ITelegramLinkCodes _linkCodes;
    private readonly ICommandHandler<ConnectTelegramCommand, bool> _connect;
    private readonly ICommandHandler<EndSignInSessionCommand, bool> _endSession;
    private readonly IConversationRepository _conversations;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<TelegramWebhookProcessor> _logger;

    public TelegramWebhookProcessor(
        FolioDbContext db,
        ITelegramClient telegram,
        ICommandHandler<ModerateFeedbackCommand, bool> moderate,
        ICommandHandler<ReplyToFeedbackCommand, bool> reply,
        ICommandHandler<StartConversationCommand, ConversationDto> start,
        ICommandHandler<SendMessageCommand, ConversationDto> send,
        ICommandHandler<ConfirmActionCommand, PendingActionDto> confirm,
        ICommandHandler<RejectActionCommand, bool> rejectAction,
        ITelegramLinkCodes linkCodes,
        ICommandHandler<ConnectTelegramCommand, bool> connect,
        ICommandHandler<EndSignInSessionCommand, bool> endSession,
        IConversationRepository conversations,
        IDateTimeProvider clock,
        ILogger<TelegramWebhookProcessor> logger)
    {
        _db = db;
        _telegram = telegram;
        _moderate = moderate;
        _reply = reply;
        _start = start;
        _send = send;
        _confirm = confirm;
        _rejectAction = rejectAction;
        _linkCodes = linkCodes;
        _connect = connect;
        _endSession = endSession;
        _conversations = conversations;
        _clock = clock;
        _logger = logger;
    }

    public async Task<TelegramWebhookOutcome> Handle(JsonElement update, CancellationToken ct)
    {
        if (update.ValueKind != JsonValueKind.Object) return TelegramWebhookOutcome.Ignored;

        if (update.TryGetProperty("callback_query", out var callback) && callback.ValueKind == JsonValueKind.Object)
            return await OnCallback(callback, ct);

        if (update.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object)
            return await OnMessage(message, ct);

        return TelegramWebhookOutcome.Ignored;
    }

    private async Task<TelegramWebhookOutcome> OnCallback(JsonElement callback, CancellationToken ct)
    {
        var callbackId = Text(callback, "id");
        var data = Text(callback, "data");

        if (callbackId is null || data is null) return TelegramWebhookOutcome.Ignored;
        if (!callback.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object)
            return TelegramWebhookOutcome.Ignored;

        var chatId = ChatIdOf(message);
        if (chatId is null) return TelegramWebhookOutcome.Ignored;

        var messageId = Number(message, "message_id");
        var original = Text(message, "text") ?? string.Empty;

        var session = SessionData.Match(data);
        if (session.Success && Guid.TryParse(session.Groups[1].Value, out var sessionId))
        {
            var account = await OwnerOf(chatId, ct);
            if (account is null) return TelegramWebhookOutcome.Ignored;

            return await EndSession(account.Value, sessionId, callbackId, chatId, messageId, original, ct);
        }

        var match = CallbackData.Match(data);
        if (!match.Success || !Guid.TryParse(match.Groups[2].Value, out var feedbackId))
            return TelegramWebhookOutcome.Ignored;

        var owner = await OwnerOf(chatId, ct);
        if (owner is null) return TelegramWebhookOutcome.Ignored;

        return match.Groups[1].Value switch
        {
            "approve" => await Moderate(owner.Value, feedbackId, true, callbackId, chatId, messageId, original, ct),
            "reject" => await Moderate(owner.Value, feedbackId, false, callbackId, chatId, messageId, original, ct),
            _ => await AskForReply(feedbackId, callbackId, chatId, ct),
        };
    }

    private async Task<TelegramWebhookOutcome> Moderate(
        UserId owner, Guid feedbackId, bool approve, string callbackId, string chatId,
        long? messageId, string original, CancellationToken ct)
    {
        var result = await _moderate.Handle(
            new ModerateFeedbackCommand(owner.Value, feedbackId, approve, approve ? null : RejectionReason), ct);

        if (result.IsFailure)
        {
            // The domain's own sentence, on the phone: "Only pending feedback can be approved."
            // is the answer to pressing a button twice, and it is already written.
            await _telegram.AnswerCallbackQuery(callbackId, result.Error.Message, ct);
            return TelegramWebhookOutcome.Refused;
        }

        var verdict = approve ? "Approved" : "Rejected";

        await _telegram.AnswerCallbackQuery(callbackId, $"{verdict}.", ct);

        // The message says what happened to it, and the buttons go: editing a message replaces
        // its markup, so a decided notice cannot be decided again from the same screen.
        if (messageId is { } id)
            await _telegram.EditMessageText(
                chatId, id, $"{TelegramText.Escape(original)}\n\n<b>{verdict}</b>", ct);

        _logger.LogInformation("Feedback {FeedbackId} was {Verdict} from Telegram.", feedbackId, verdict.ToLowerInvariant());

        return approve ? TelegramWebhookOutcome.Approved : TelegramWebhookOutcome.Rejected;
    }

    /// <summary>
    /// "Not me - sign it out": the same use case as "Sign out" on the account screen, run as the
    /// owner of the chat. A session of somebody else's answers not-found there, so a forged button
    /// ends nothing; an ended one is ended again without complaint.
    /// </summary>
    private async Task<TelegramWebhookOutcome> EndSession(
        UserId owner, Guid sessionId, string callbackId, string chatId,
        long? messageId, string original, CancellationToken ct)
    {
        var result = await _endSession.Handle(new EndSignInSessionCommand(owner.Value, sessionId), ct);

        if (result.IsFailure)
        {
            await _telegram.AnswerCallbackQuery(callbackId, result.Error.Message, ct);
            return TelegramWebhookOutcome.Refused;
        }

        const string done = "Signed out. Change your password if it was not you.";

        await _telegram.AnswerCallbackQuery(callbackId, "Signed out.", ct);

        if (messageId is { } id)
            await _telegram.EditMessageText(
                chatId, id, $"{TelegramText.Escape(original)}\n\n<b>{done}</b>", ct);

        _logger.LogInformation("Session {SessionId} was signed out from Telegram.", sessionId);
        return TelegramWebhookOutcome.SessionEnded;
    }

    private async Task<TelegramWebhookOutcome> AskForReply(
        Guid feedbackId, string callbackId, string chatId, CancellationToken ct)
    {
        await _telegram.AnswerCallbackQuery(callbackId, "Send your reply as a response to the next message.", ct);

        // The feedback id travels in the prompt, so the reply - which arrives as a separate update
        // with nothing but the quoted prompt to tie it to anything - can be matched back.
        var prompt = $"Reply to feedback {feedbackId:N}\nSend your reply as a response to this message.";

        var sent = await _telegram.SendMessage(
            chatId, TelegramText.Escape(prompt), TelegramReplyMarkup.Reply("Your reply"), ct);

        if (sent.IsFailure)
            _logger.LogWarning("The reply prompt for {FeedbackId} was not sent: {Code}.", feedbackId, sent.Error.Code);

        return TelegramWebhookOutcome.ReplyRequested;
    }

    private async Task<TelegramWebhookOutcome> OnMessage(JsonElement message, CancellationToken ct)
    {
        var chatId = ChatIdOf(message);
        var text = Text(message, "text");

        if (chatId is null || string.IsNullOrWhiteSpace(text)) return TelegramWebhookOutcome.Ignored;

        // The deep link the owner opened from the notification settings: t.me/<bot>?start=<code>
        // arrives as "/start <code>" from the chat that pressed Start. Read before anything asks
        // whether the chat is known, because connecting an unknown chat is what it is for.
        if (StartCommand.Match(text) is { Success: true } start)
            return await Link(chatId, start.Groups["code"].Value, ct);

        // A reply to the prompt the reply button sent is a reply to that feedback. Anything else
        // the owner types is for the copilot (SPEC 16.3, C40): the same assistant core, the
        // owner's face, from the chat they already read their notices in. A stranger's chat is
        // no portfolio's and is ignored before anything is read.
        if (!message.TryGetProperty("reply_to_message", out var quoted) || quoted.ValueKind != JsonValueKind.Object)
            return await Converse(chatId, text, ct);

        var match = ReplyPrompt.Match(Text(quoted, "text") ?? string.Empty);
        if (!match.Success || !Guid.TryParse(match.Groups[1].Value, out var feedbackId))
            return await Converse(chatId, text, ct);

        var owner = await OwnerOf(chatId, ct);
        if (owner is null) return TelegramWebhookOutcome.Ignored;

        var result = await _reply.Handle(new ReplyToFeedbackCommand(owner.Value.Value, feedbackId, text), ct);

        if (result.IsFailure)
        {
            await _telegram.SendMessage(chatId, TelegramText.Escape(result.Error.Message), null, ct);
            return TelegramWebhookOutcome.Refused;
        }

        await _telegram.SendMessage(chatId, "Reply posted.", null, ct);

        _logger.LogInformation("Feedback {FeedbackId} was replied to from Telegram.", feedbackId);

        return TelegramWebhookOutcome.Replied;
    }

    /// <summary>"/start", optionally "@bot", then the code; a bare /start carries no code.</summary>
    private static readonly Regex StartCommand = new(@"^/start(?:@\w{1,64})?(?:\s+(?<code>\S{1,64}))?\s*$",
        RegexOptions.Compiled | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// Connects the chat that started the bot with a link code. The code was issued to a signed-in
    /// owner minutes ago and is spent by this one try; the chat is then connected through
    /// <see cref="ConnectTelegramCommand"/> as that owner, the use case the settings screen runs.
    /// Whatever the outcome, the chat is told in one sentence, because the person holding the
    /// phone is the owner looking for confirmation.
    /// </summary>
    private async Task<TelegramWebhookOutcome> Link(string chatId, string code, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(code))
        {
            await _telegram.SendMessage(chatId,
                "Open the link from the notification settings in the admin to connect this chat.", null, ct);
            return TelegramWebhookOutcome.Ignored;
        }

        var claim = await _linkCodes.Redeem(code, ct);
        Error? refusal = null;
        if (claim is null) refusal = IntegrationErrors.LinkUnknown;
        else if (claim.Expired) refusal = IntegrationErrors.LinkExpired;

        if (refusal is null)
        {
            var connected = await _connect.Handle(new ConnectTelegramCommand(claim!.OwnerId, claim.PortfolioId, chatId), ct);
            if (connected.IsFailure) refusal = connected.Error;
        }

        if (refusal is not null)
        {
            await _telegram.SendMessage(chatId, TelegramText.Escape(refusal.Message), null, ct);
            _logger.LogInformation("A Telegram link was refused: {Code}.", refusal.Code);
            return TelegramWebhookOutcome.Refused;
        }

        await _telegram.SendMessage(chatId,
            "Connected. Notices for your portfolio will arrive here, with buttons to act on them.", null, ct);
        _logger.LogInformation("A Telegram chat was connected to portfolio {PortfolioId} by link.", claim!.PortfolioId);
        return TelegramWebhookOutcome.Linked;
    }

    private static readonly HashSet<string> Yes = new(StringComparer.OrdinalIgnoreCase)
        { "yes", "y", "ok", "okay", "confirm", "do it", "go", "go ahead", "sure", "კი", "დიახ", "ხო" };

    private static readonly HashSet<string> No = new(StringComparer.OrdinalIgnoreCase)
        { "no", "n", "cancel", "stop", "never mind", "nevermind", "არა", "გაუქმება" };

    /// <summary>
    /// SPEC 16.3's last line: the copilot from Telegram. One conversation per chat, kept for the
    /// owner's lifetime of a day; "yes" confirms what the last answer proposed and "no" drops it;
    /// anything else is a message, answered with the reply and, when there is one, the proposal
    /// to confirm.
    /// </summary>
    private async Task<TelegramWebhookOutcome> Converse(string chatId, string text, CancellationToken ct)
    {
        var site = await PortfolioOf(chatId, ct);
        if (site is null) return TelegramWebhookOutcome.Ignored;
        var (ownerId, portfolioId, slug) = site.Value;

        var sessionKey = $"telegram:{chatId}";
        var open = (await _conversations.ListByPortfolio(portfolioId, 50, ct))
            .FirstOrDefault(c => c.Face == Domain.Assistant.ConversationFace.Owner && c.SessionKey == sessionKey && !c.IsExpired(_clock));

        Guid conversationId;
        if (open is null)
        {
            var started = await _start.Handle(new StartConversationCommand(slug, sessionKey, ownerId.Value), ct);
            if (started.IsFailure)
            {
                await _telegram.SendMessage(chatId, TelegramText.Escape(started.Error.Message), null, ct);
                return TelegramWebhookOutcome.Refused;
            }
            conversationId = started.Value.Id;
        }
        else
        {
            conversationId = open.Id.Value;
        }

        var word = text.Trim().TrimEnd('.', '!');
        if (open?.Pending is not null && Yes.Contains(word))
        {
            var done = await _confirm.Handle(new ConfirmActionCommand(conversationId, sessionKey), ct);
            var line = done.IsFailure
                ? done.Error.Message
                : done.Value.Outcome is { } outcome
                    ? outcome.Summary + (outcome.Url is null ? string.Empty : "\n" + outcome.Url)
                    : "Done.";
            await _telegram.SendMessage(chatId, TelegramText.Escape(line), null, ct);
            return done.IsFailure ? TelegramWebhookOutcome.Refused : TelegramWebhookOutcome.Answered;
        }

        if (open?.Pending is not null && No.Contains(word))
        {
            await _rejectAction.Handle(new RejectActionCommand(conversationId, sessionKey), ct);
            await _telegram.SendMessage(chatId, "Dropped.", null, ct);
            return TelegramWebhookOutcome.Answered;
        }

        var answered = await _send.Handle(new SendMessageCommand(conversationId, sessionKey, text), ct);
        if (answered.IsFailure)
        {
            await _telegram.SendMessage(chatId, TelegramText.Escape(answered.Error.Message), null, ct);
            return TelegramWebhookOutcome.Refused;
        }

        var reply = answered.Value.Turns.LastOrDefault(t => t.Role == "Assistant" || t.Role == "System")?.Text ?? "Noted.";
        if (answered.Value.Pending is { } pending)
            reply += "\n\nReply yes to confirm, no to drop: " + pending.Tool + " " + pending.Arguments;
        if (answered.Value.Outcome is { Url: { } url })
            reply += "\n" + url;

        await _telegram.SendMessage(chatId, TelegramText.Escape(reply), null, ct);
        return TelegramWebhookOutcome.Answered;
    }

    /// <summary>The portfolio behind a chat: its owner, its id and its slug, or null for a stranger.</summary>
    private async Task<(UserId Owner, PortfolioId Portfolio, string Slug)?> PortfolioOf(string chatId, CancellationToken ct)
    {
        var settings = await _db.NotificationSettings.AsNoTracking()
            .Where(s => s.TelegramChatId == chatId)
            .Select(s => new { s.PortfolioId })
            .FirstOrDefaultAsync(ct);
        if (settings is null) return null;

        var portfolio = await _db.Portfolios.AsNoTracking()
            .Where(p => p.Id == settings.PortfolioId)
            .Select(p => new { p.Id, p.OwnerId, Slug = p.Slug.Value })
            .FirstOrDefaultAsync(ct);
        return portfolio is null ? null : (portfolio.OwnerId, portfolio.Id, portfolio.Slug);
    }

    /// <summary>
    /// The owner behind a chat, or null when no portfolio connected this chat - which is the
    /// case for every stranger and the reason the webhook ignores them.
    /// </summary>
    private async Task<UserId?> OwnerOf(string chatId, CancellationToken ct)
    {
        var settings = await _db.NotificationSettings.AsNoTracking()
            .Where(s => s.TelegramChatId == chatId)
            .Select(s => new { s.PortfolioId })
            .FirstOrDefaultAsync(ct);

        if (settings is null)
        {
            _logger.LogDebug("A Telegram update from a chat no portfolio connected was ignored.");
            return null;
        }

        var portfolio = await _db.Portfolios.AsNoTracking()
            .Where(p => p.Id == settings.PortfolioId)
            .Select(p => new { p.OwnerId })
            .FirstOrDefaultAsync(ct);

        return portfolio?.OwnerId;
    }

    private static string? ChatIdOf(JsonElement message)
    {
        if (!message.TryGetProperty("chat", out var chat) || chat.ValueKind != JsonValueKind.Object) return null;
        if (!chat.TryGetProperty("id", out var id)) return null;

        return id.ValueKind switch
        {
            JsonValueKind.Number => id.GetInt64().ToString(CultureInfo.InvariantCulture),
            JsonValueKind.String => id.GetString(),
            _ => null,
        };
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var number)
            ? number
            : null;
}
