using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Feedbacks;
using Folio.Application.Sharing;
using Folio.Application.Work;
using Folio.Domain.Assistant;
using Folio.Domain.Common;

namespace Folio.Application.Assistant.Tools;

/// <summary>
/// Every tool runs through the use case that already exists for it, as the person the
/// conversation belongs to: a visitor's CV request goes through RequestCv with its MX check and
/// its rate limit, a visitor's message is feedback, and the owner's link is the owner's link.
/// Nothing here can do what a form on the site could not.
/// </summary>
public sealed class ToolExecutor : IToolExecutor
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IBookingService _booking;
    private readonly ICommandHandler<RequestCvCommand, bool> _requestCv;
    private readonly ICommandHandler<SubmitFeedbackCommand, Guid> _submitFeedback;
    private readonly ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto> _createShareLink;
    private readonly ICommandHandler<PublishWorkItemCommand, bool> _publish;
    private readonly ICommandHandler<UnpublishWorkItemCommand, bool> _unpublish;
    private readonly IDateTimeProvider _clock;

    public ToolExecutor(
        IPortfolioRepository portfolios, IWorkItemRepository work, IBookingService booking,
        ICommandHandler<RequestCvCommand, bool> requestCv,
        ICommandHandler<SubmitFeedbackCommand, Guid> submitFeedback,
        ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto> createShareLink,
        ICommandHandler<PublishWorkItemCommand, bool> publish,
        ICommandHandler<UnpublishWorkItemCommand, bool> unpublish,
        IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _work = work;
        _booking = booking;
        _requestCv = requestCv;
        _submitFeedback = submitFeedback;
        _createShareLink = createShareLink;
        _publish = publish;
        _unpublish = unpublish;
        _clock = clock;
    }

    public async Task<Result<ToolOutcome>> Execute(Conversation conversation, PendingAction action, CancellationToken ct)
    {
        var tool = AssistantTools.Find(action.Tool);
        if (tool is null)
            return Fail(new Error("assistant.unknown_tool", $"There is no tool called {action.Tool}."));
        if (tool.Face != conversation.Face)
            return Fail(new Error("assistant.tool_face", $"{tool.Name} is not available in a {conversation.Face} conversation."));

        var portfolio = await _portfolios.GetById(conversation.PortfolioId, ct);
        if (portfolio is null) return Result<ToolOutcome>.Fail(ApplicationErrors.PortfolioNotFound);

        var args = ToolArguments.Parse(action.Arguments);
        return tool.Name switch
        {
            AssistantToolNames.SendCv => await SendCv(portfolio.Slug.Value, args, ct),
            AssistantToolNames.GetShareLink => await ShareLink(portfolio, args, forVisitor: true, ct),
            AssistantToolNames.CreateShareLink => await ShareLink(portfolio, args, forVisitor: false, ct),
            AssistantToolNames.ShowProject => await ShowProject(portfolio, args, ct),
            AssistantToolNames.LeaveMessage => await LeaveMessage(portfolio, args, ct),
            AssistantToolNames.BookCall => await BookCall(portfolio, args, ct),
            AssistantToolNames.DownloadCv => Ok(tool.Name,
                "The CV is ready to download.",
                $"/api/v1/public/portfolios/{portfolio.Slug.Value}/cv?lens={Lens(args.Text("lens"))}"),
            AssistantToolNames.PublishWork => await Lifecycle(portfolio, args, publish: true, ct),
            AssistantToolNames.UnpublishWork => await Lifecycle(portfolio, args, publish: false, ct),
            _ => Fail(new Error("assistant.unknown_tool", $"There is no tool called {action.Tool}.")),
        };
    }

    private async Task<Result<ToolOutcome>> SendCv(string slug, ToolArguments args, CancellationToken ct)
    {
        var email = args.Text("email");
        if (string.IsNullOrWhiteSpace(email))
            return Fail(new Error("assistant.email_required", "An email address is needed to send the CV."));
        var sent = await _requestCv.Handle(new RequestCvCommand(slug, email, args.Text("name"),
            args.Text("context") ?? "Asked the assistant"), ct);
        return sent.IsFailure
            ? Result<ToolOutcome>.Fail(sent.Error)
            : Ok(AssistantToolNames.SendCv, $"The CV is on its way to {email}.");
    }

    private async Task<Result<ToolOutcome>> ShareLink(
        Domain.Portfolios.Portfolio portfolio, ToolArguments args, bool forVisitor, CancellationToken ct)
    {
        var published = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);
        var wanted = args.Strings("pieces").Select(s => s.Trim().ToLowerInvariant()).ToHashSet();
        var highlighted = published.Where(w => wanted.Contains(w.Slug.Value)).Select(w => w.Id.Value).ToList();
        var days = Math.Clamp(args.WholeNumber("days") ?? (forVisitor ? 14 : 30), 1, 365);
        var label = args.Text("label") is { Length: > 0 } given
            ? given
            : forVisitor ? $"Made by the assistant on {_clock.UtcNow:yyyy-MM-dd}" : "From the copilot";

        var created = await _createShareLink.Handle(new CreateShareLinkCommand(
            portfolio.OwnerId.Value, portfolio.Id.Value, label, _clock.UtcNow.AddDays(days),
            highlighted, args.Text("message"), Lens(args.Text("lens"))), ct);
        if (created.IsFailure) return Result<ToolOutcome>.Fail(created.Error);

        return Ok(forVisitor ? AssistantToolNames.GetShareLink : AssistantToolNames.CreateShareLink,
            forVisitor
                ? "A page made for you, open for " + days + " days."
                : $"Share link \"{label}\" created, open for {days} days.",
            created.Value.Url, created.Value.ShareLinkId);
    }

    private async Task<Result<ToolOutcome>> ShowProject(Domain.Portfolios.Portfolio portfolio, ToolArguments args, CancellationToken ct)
    {
        var slug = (args.Text("slug") ?? string.Empty).Trim().ToLowerInvariant();
        var item = (await _work.ListAll(portfolio.Id, publishedOnly: true, ct))
            .FirstOrDefault(w => w.Slug.Value == slug);
        return item is null
            ? Fail(new Error("assistant.piece_not_found", "There is no published piece with that address."))
            : Ok(AssistantToolNames.ShowProject, $"Opening {item.Title}.", $"/work/{item.Slug.Value}", item.Id.Value);
    }

    private async Task<Result<ToolOutcome>> LeaveMessage(Domain.Portfolios.Portfolio portfolio, ToolArguments args, CancellationToken ct)
    {
        var body = args.Text("body");
        if (string.IsNullOrWhiteSpace(body))
            return Fail(new Error("assistant.message_required", "A message needs some words in it."));
        var left = await _submitFeedback.Handle(new SubmitFeedbackCommand(
            portfolio.Id.Value, null, "Question", args.Text("name"), args.Text("email"),
            "Left through the assistant", null, body), ct);
        return left.IsFailure
            ? Result<ToolOutcome>.Fail(left.Error)
            : Ok(AssistantToolNames.LeaveMessage, "Your message is with the owner.", Id: left.Value);
    }

    private async Task<Result<ToolOutcome>> BookCall(Domain.Portfolios.Portfolio portfolio, ToolArguments args, CancellationToken ct)
    {
        var booked = await _booking.Book(portfolio.Id, args.Text("slot"), args.Text("name"), args.Text("email"), ct);
        if (booked.IsSuccess)
            return Ok(AssistantToolNames.BookCall, "The call is booked.", booked.Value);

        // No calendar is wired: the contact card's booking address is what a visitor had before
        // the assistant existed, and it is still the right answer.
        return portfolio.Contact.BookingUrl is { } url
            ? Ok(AssistantToolNames.BookCall, "Pick a time on the booking page.", url.Value)
            : Result<ToolOutcome>.Fail(booked.Error);
    }

    private async Task<Result<ToolOutcome>> Lifecycle(Domain.Portfolios.Portfolio portfolio, ToolArguments args, bool publish, CancellationToken ct)
    {
        var slug = (args.Text("slug") ?? string.Empty).Trim().ToLowerInvariant();
        var item = (await _work.ListAll(portfolio.Id, publishedOnly: false, ct))
            .FirstOrDefault(w => w.Slug.Value == slug);
        if (item is null) return Fail(new Error("assistant.piece_not_found", "There is no piece with that address."));

        var done = publish
            ? await _publish.Handle(new PublishWorkItemCommand(portfolio.OwnerId.Value, item.Id.Value), ct)
            : await _unpublish.Handle(new UnpublishWorkItemCommand(portfolio.OwnerId.Value, item.Id.Value), ct);
        return done.IsFailure
            ? Result<ToolOutcome>.Fail(done.Error)
            : Ok(publish ? AssistantToolNames.PublishWork : AssistantToolNames.UnpublishWork,
                publish ? $"{item.Title} is published." : $"{item.Title} is taken down.",
                $"/work/{item.Slug.Value}", item.Id.Value);
    }

    private static string Lens(string? lens) =>
        lens?.Trim() is { Length: > 0 } l && Enum.TryParse<Domain.Sharing.AudienceLens>(l, true, out var parsed)
            ? parsed.ToString()
            : "Recruiter";

    private static Result<ToolOutcome> Ok(string tool, string summary, string? url = null, Guid? Id = null) =>
        Result<ToolOutcome>.Ok(new ToolOutcome(tool, summary, url, Id));

    private static Result<ToolOutcome> Fail(Error error) => Result<ToolOutcome>.Fail(error);
}
