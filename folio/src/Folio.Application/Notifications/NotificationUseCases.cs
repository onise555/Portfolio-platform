using System.Globalization;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Notifications;

namespace Folio.Application.Notifications;

// The owner's notification rules. SPEC 5 gives the shape; these use cases are the way in.

public sealed record GetNotificationSettingsQuery(Guid ActorId, Guid PortfolioId)
    : IQuery<NotificationSettingsDto>;

public sealed record SetNotificationPreferenceCommand(
    Guid ActorId, Guid PortfolioId, string Kind, IReadOnlyList<string> Channels,
    string? QuietFrom, string? QuietTo, string MinimumUrgency) : ICommand<bool>;

public sealed record RemoveNotificationPreferenceCommand(
    Guid ActorId, Guid PortfolioId, string Kind) : ICommand<bool>;

public sealed record ConnectTelegramCommand(
    Guid ActorId, Guid PortfolioId, string ChatId) : ICommand<bool>;

public sealed record DisconnectTelegramCommand(Guid ActorId, Guid PortfolioId) : ICommand<bool>;

public sealed record SetPhoneNumberCommand(Guid ActorId, Guid PortfolioId, string PhoneNumber) : ICommand<bool>;

public sealed record ClearPhoneNumberCommand(Guid ActorId, Guid PortfolioId) : ICommand<bool>;

/// <summary>
/// A browser's <c>PushSubscription</c>, as <c>toJSON()</c> gives it: the endpoint and the two
/// keys under <c>keys</c>. Answers with the subscription's id, which is what a later removal
/// names - and the same id again when the same endpoint re-subscribes.
/// </summary>
public sealed record AddPushSubscriptionCommand(
    Guid ActorId, Guid PortfolioId, string Endpoint, string P256dh, string Auth) : ICommand<Guid>;

public sealed record RemovePushSubscriptionCommand(
    Guid ActorId, Guid PortfolioId, Guid SubscriptionId) : ICommand<bool>;

public sealed class GetNotificationSettingsHandler
    : IQueryHandler<GetNotificationSettingsQuery, NotificationSettingsDto>
{
    private readonly INotificationSettingsRepository _settings;
    private readonly IPortfolioRepository _portfolios;

    public GetNotificationSettingsHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios)
    {
        _settings = settings;
        _portfolios = portfolios;
    }

    public async Task<Result<NotificationSettingsDto>> Handle(
        GetNotificationSettingsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<NotificationSettingsDto>.Fail(portfolio.Error);

        var settings = await _settings.ForPortfolio(portfolio.Value.Id, ct);

        // No row yet answers with an empty set rather than a 404: "I have configured nothing" is
        // the honest answer to "what have I configured", and it is also the starting state.
        return Result<NotificationSettingsDto>.Ok(settings is null
            ? new NotificationSettingsDto(
                null, null, Array.Empty<PushSubscriptionDto>(), Array.Empty<NotificationPreferenceDto>())
            : NotificationMapper.FromDomain(settings));
    }
}

/// <summary>
/// Loads or creates the settings row, then applies one change. Shared by every mutator here
/// because "create it on first write" is a rule about the row, not about any one edit.
/// </summary>
public abstract class NotificationCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    private readonly INotificationSettingsRepository _settings;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    protected NotificationCommandHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _settings = settings;
        _portfolios = portfolios;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);
    protected abstract Guid PortfolioOf(TCommand command);
    protected abstract Result Apply(NotificationSettings settings, TCommand command);

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(
            _portfolios, PortfolioOf(command), ActorOf(command), ct);
        if (portfolio.IsFailure) return Result<bool>.Fail(portfolio.Error);

        var settings = await _settings.ForPortfolio(portfolio.Value.Id, ct);

        if (settings is null)
        {
            var created = NotificationSettings.Create(portfolio.Value.Id);
            if (created.IsFailure) return Result<bool>.Fail(created.Error);

            settings = created.Value;
            _settings.Add(settings);
        }

        var applied = Apply(settings, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class SetNotificationPreferenceHandler
    : NotificationCommandHandler<SetNotificationPreferenceCommand>
{
    public SetNotificationPreferenceHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(SetNotificationPreferenceCommand c) => c.ActorId;
    protected override Guid PortfolioOf(SetNotificationPreferenceCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, SetNotificationPreferenceCommand c)
    {
        var kind = Mapping.ToEnum<NotificationKind>(c.Kind, "notification.kind");
        if (kind.IsFailure) return Result.Fail(kind.Error);

        var urgency = Mapping.ToEnum<Urgency>(c.MinimumUrgency, "notification.urgency");
        if (urgency.IsFailure) return Result.Fail(urgency.Error);

        var channels = new List<Channel>();
        foreach (var name in c.Channels)
        {
            var channel = Mapping.ToEnum<Channel>(name, "notification.channel");
            if (channel.IsFailure) return Result.Fail(channel.Error);

            channels.Add(channel.Value);
        }

        QuietHours? quiet = null;
        if (c.QuietFrom is not null || c.QuietTo is not null)
        {
            // Both or neither: half a window is not a window, and guessing the missing end
            // would silence notifications for a stretch the owner never asked for.
            if (c.QuietFrom is null || c.QuietTo is null)
                return Result.Fail(new Error("notification.quiet_hours",
                    "Quiet hours need both a start and an end."));

            if (!TimeOnly.TryParse(c.QuietFrom, CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)
                || !TimeOnly.TryParse(c.QuietTo, CultureInfo.InvariantCulture, DateTimeStyles.None, out var to))
                return Result.Fail(new Error("notification.quiet_hours",
                    "Quiet hours are times of day, such as 23:00."));

            var window = QuietHours.Create(from, to);
            if (window.IsFailure) return Result.Fail(window.Error);

            quiet = window.Value;
        }

        var preference = NotificationPreference.Create(kind.Value, channels, quiet, urgency.Value);
        if (preference.IsFailure) return Result.Fail(preference.Error);

        return settings.Set(preference.Value);
    }
}

public sealed class RemoveNotificationPreferenceHandler
    : NotificationCommandHandler<RemoveNotificationPreferenceCommand>
{
    public RemoveNotificationPreferenceHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(RemoveNotificationPreferenceCommand c) => c.ActorId;
    protected override Guid PortfolioOf(RemoveNotificationPreferenceCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, RemoveNotificationPreferenceCommand c)
    {
        var kind = Mapping.ToEnum<NotificationKind>(c.Kind, "notification.kind");
        return kind.IsFailure ? Result.Fail(kind.Error) : settings.Remove(kind.Value);
    }
}

public sealed class ConnectTelegramHandler : NotificationCommandHandler<ConnectTelegramCommand>
{
    public ConnectTelegramHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(ConnectTelegramCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ConnectTelegramCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, ConnectTelegramCommand c) =>
        settings.ConnectTelegram(c.ChatId);
}

public sealed class DisconnectTelegramHandler : NotificationCommandHandler<DisconnectTelegramCommand>
{
    public DisconnectTelegramHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(DisconnectTelegramCommand c) => c.ActorId;
    protected override Guid PortfolioOf(DisconnectTelegramCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, DisconnectTelegramCommand c) =>
        settings.DisconnectTelegram();
}

public sealed class SetPhoneNumberHandler : NotificationCommandHandler<SetPhoneNumberCommand>
{
    public SetPhoneNumberHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(SetPhoneNumberCommand c) => c.ActorId;
    protected override Guid PortfolioOf(SetPhoneNumberCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, SetPhoneNumberCommand c) =>
        settings.SetPhoneNumber(c.PhoneNumber);
}

public sealed class ClearPhoneNumberHandler : NotificationCommandHandler<ClearPhoneNumberCommand>
{
    public ClearPhoneNumberHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(ClearPhoneNumberCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ClearPhoneNumberCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, ClearPhoneNumberCommand c) =>
        settings.ClearPhoneNumber();
}

/// <summary>
/// Not on the shared base because it answers with an id rather than a yes: the id is what a
/// client keeps to unsubscribe this browser later. Otherwise the same shape - the owner's
/// portfolio, the row created on first write, one change, one save.
/// </summary>
public sealed class AddPushSubscriptionHandler : ICommandHandler<AddPushSubscriptionCommand, Guid>
{
    private readonly INotificationSettingsRepository _settings;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public AddPushSubscriptionHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _settings = settings;
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(AddPushSubscriptionCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var settings = await _settings.ForPortfolio(portfolio.Value.Id, ct);

        if (settings is null)
        {
            var created = NotificationSettings.Create(portfolio.Value.Id);
            if (created.IsFailure) return Result<Guid>.Fail(created.Error);

            settings = created.Value;
            _settings.Add(settings);
        }

        var added = settings.AddPushSubscription(c.Endpoint, c.P256dh, c.Auth, _clock);
        if (added.IsFailure) return Result<Guid>.Fail(added.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(added.Value.Value);
    }
}

public sealed class RemovePushSubscriptionHandler : NotificationCommandHandler<RemovePushSubscriptionCommand>
{
    public RemovePushSubscriptionHandler(
        INotificationSettingsRepository settings, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(settings, portfolios, uow) { }

    protected override Guid ActorOf(RemovePushSubscriptionCommand c) => c.ActorId;
    protected override Guid PortfolioOf(RemovePushSubscriptionCommand c) => c.PortfolioId;

    protected override Result Apply(NotificationSettings settings, RemovePushSubscriptionCommand c) =>
        settings.RemovePushSubscription(new PushSubscriptionId(c.SubscriptionId));
}

public static class NotificationMapper
{
    public static NotificationSettingsDto FromDomain(NotificationSettings s) =>
        new(s.TelegramChatId,
            s.PhoneNumber,
            s.PushSubscriptions
                .OrderBy(p => p.AddedAt)
                .Select(p => new PushSubscriptionDto(p.Id.Value, p.Endpoint, p.AddedAt))
                .ToList(),
            s.Preferences
                .OrderBy(p => p.Kind)
                .Select(p => new NotificationPreferenceDto(
                    p.Kind.ToString(),
                    p.Channels.Select(c => c.ToString()).ToList(),
                    p.QuietHours?.From.ToString("HH:mm"),
                    p.QuietHours?.To.ToString("HH:mm"),
                    p.MinimumUrgency.ToString()))
                .ToList());
}

// The suppression list SPEC 20 asks for: who this system has stopped writing to, and why. One
// list for the whole instance - a bounce is a fact about the address, whichever portfolio wrote -
// so it holds every tenant's visitors and is the administrator's (docs/ROLES.md), not an owner's.

public sealed record ListSuppressionsQuery(Guid ActorId) : IQuery<IReadOnlyList<SuppressionDto>>;

public sealed record SuppressAddressCommand(
    Guid ActorId, string Address, string Reason, string? Detail) : ICommand<bool>;

public sealed record LiftSuppressionCommand(Guid ActorId, string Address) : ICommand<bool>;

public sealed class ListSuppressionsHandler
    : IQueryHandler<ListSuppressionsQuery, IReadOnlyList<SuppressionDto>>
{
    private readonly IEmailSuppressionRepository _suppressions;
    private readonly IUserRepository _users;
    private readonly IDateTimeProvider _clock;

    public ListSuppressionsHandler(
        IEmailSuppressionRepository suppressions, IUserRepository users, IDateTimeProvider clock)
    {
        _suppressions = suppressions;
        _users = users;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<SuppressionDto>>> Handle(
        ListSuppressionsQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<IReadOnlyList<SuppressionDto>>.Fail(actor.Error);

        var all = await _suppressions.List(ct);

        // Active first: the expired ones are history, and the list exists to answer "why did
        // this person not get the mail".
        return Result<IReadOnlyList<SuppressionDto>>.Ok(all
            .OrderByDescending(s => s.IsActive(_clock))
            .ThenByDescending(s => s.SuppressedAt)
            .Select(s => new SuppressionDto(
                s.Address, s.Reason.ToString(), s.Detail, s.SuppressedAt, s.ExpiresAt, s.IsActive(_clock)))
            .ToList());
    }
}

public sealed class SuppressAddressHandler : ICommandHandler<SuppressAddressCommand, bool>
{
    private readonly IEmailSuppressionRepository _suppressions;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SuppressAddressHandler(
        IEmailSuppressionRepository suppressions, IUserRepository users,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _suppressions = suppressions;
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(SuppressAddressCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var reason = Mapping.ToEnum<SuppressionReason>(c.Reason, "suppression.reason");
        if (reason.IsFailure) return Result<bool>.Fail(reason.Error);

        var email = EmailAddress.Create(c.Address);
        if (email.IsFailure) return Result<bool>.Fail(email.Error);

        var existing = await _suppressions.ByAddress(email.Value.Value.ToLowerInvariant(), ct);

        if (existing is not null)
        {
            var escalated = existing.Escalate(reason.Value, c.Detail, _clock);
            if (escalated.IsFailure) return Result<bool>.Fail(escalated.Error);
        }
        else
        {
            var created = EmailSuppression.Create(c.Address, reason.Value, c.Detail, _clock);
            if (created.IsFailure) return Result<bool>.Fail(created.Error);

            _suppressions.Add(created.Value);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class LiftSuppressionHandler : ICommandHandler<LiftSuppressionCommand, bool>
{
    private readonly IEmailSuppressionRepository _suppressions;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public LiftSuppressionHandler(
        IEmailSuppressionRepository suppressions, IUserRepository users, IUnitOfWork uow)
    {
        _suppressions = suppressions;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(LiftSuppressionCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var existing = await _suppressions.ByAddress(c.Address.Trim().ToLowerInvariant(), ct);

        if (existing is null)
            return Result<bool>.Fail(new Error("suppression.not_found", "That address is not suppressed."));

        var lifted = existing.Lift();
        if (lifted.IsFailure) return Result<bool>.Fail(lifted.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
