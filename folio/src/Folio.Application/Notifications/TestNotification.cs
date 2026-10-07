using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Notifications;

namespace Folio.Application.Notifications;

/// <summary>
/// Sends one message through one channel, now, so the owner learns that it works before the
/// first real notice depends on it.
///
/// <para>Sent directly rather than through the outbox, and on purpose: the question is "does
/// this reach me", and the answer has to come back in the response. Through the outbox a broken
/// channel would be a retry, then a parked row, an hour later - long after the owner closed the
/// settings screen believing it worked. Nothing is stored and no event is raised; a test leaves
/// no trace but the message itself.</para>
///
/// <para>Each way it can fail says which, because each has a different remedy: the server lacks
/// the channel (<c>notification.*_not_configured</c>), the portfolio has nowhere to send on it
/// (<c>notification.no_address</c>), or the provider refused, whose own error is passed through.</para>
/// </summary>
public sealed record SendTestNotificationCommand(Guid ActorId, Guid PortfolioId, string Channel)
    : ICommand<TestNotificationDto>;

public sealed class SendTestNotificationHandler
    : ICommandHandler<SendTestNotificationCommand, TestNotificationDto>, Behaviors.IWritesOutsideTransaction
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IUserRepository _users;
    private readonly INotificationSettingsRepository _settings;
    private readonly IIntegrationStatus _integrations;
    private readonly IEnumerable<INotificationSender> _senders;

    public SendTestNotificationHandler(
        IPortfolioRepository portfolios, IUserRepository users, INotificationSettingsRepository settings,
        IIntegrationStatus integrations, IEnumerable<INotificationSender> senders)
    {
        _portfolios = portfolios;
        _users = users;
        _settings = settings;
        _integrations = integrations;
        _senders = senders;
    }

    public async Task<Result<TestNotificationDto>> Handle(SendTestNotificationCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<TestNotificationDto>.Fail(portfolio.Error);

        var channel = Mapping.ToEnum<Channel>(c.Channel, "notification.channel");
        if (channel.IsFailure) return Result<TestNotificationDto>.Fail(channel.Error);

        var available = ChannelAvailability.Require(_integrations, channel.Value);
        if (available.IsFailure) return Result<TestNotificationDto>.Fail(available.Error);

        var sender = _senders.FirstOrDefault(s => s.Channel == channel.Value);
        if (sender is null)
            return Result<TestNotificationDto>.Fail(ChannelAvailability.Require(new Nothing(), channel.Value).Error);

        var owner = await _users.GetById(portfolio.Value.OwnerId, ct);
        var settings = await _settings.ForPortfolio(portfolio.Value.Id, ct);

        // The addresses a real notice would use, from the same places: the owner's own address
        // for email, and what the portfolio's notification settings hold for the rest.
        IReadOnlyList<string> addresses = channel.Value switch
        {
            Channel.Email => owner is null ? [] : [owner.Email.Value],
            Channel.Telegram => settings?.TelegramChatId is { Length: > 0 } chat ? [chat] : [],
            Channel.Sms => settings?.PhoneNumber is { Length: > 0 } phone ? [phone] : [],
            _ => settings?.PushSubscriptions.Select(p => p.Endpoint).ToList() ?? [],
        };

        if (addresses.Count == 0)
            return Result<TestNotificationDto>.Fail(new Error("notification.no_address", channel.Value switch
            {
                Channel.Telegram => "No Telegram chat is connected to this portfolio; connect one first.",
                Channel.Sms => "No phone number is set for this portfolio; add one first.",
                Channel.WebPush => "No browser is subscribed to this portfolio's notifications; subscribe one first.",
                _ => "There is no address to send to.",
            }));

        var georgian = string.Equals(owner?.Locale, "ka", StringComparison.Ordinal);
        var subject = georgian ? "Folio: სატესტო შეტყობინება" : "Folio: a test notification";
        var body = georgian
            ? $"ეს სატესტო შეტყობინებაა. თუ ამას კითხულობთ, შეტყობინებები ამ არხით ({channel.Value}) თქვენამდე აღწევს."
            : $"This is a test. If you can read it, notifications reach you through {channel.Value}.";

        var delivered = 0;

        foreach (var address in addresses)
        {
            var sent = await sender.Send(address, subject, body, ct);
            if (sent.IsFailure) return Result<TestNotificationDto>.Fail(sent.Error);
            delivered++;
        }

        return Result<TestNotificationDto>.Ok(new TestNotificationDto(channel.Value.ToString(), delivered));
    }

    /// <summary>A status with nothing configured, for a channel the container holds no sender for.</summary>
    private sealed class Nothing : IIntegrationStatus
    {
        public IntegrationsDto Read() => new(Array.Empty<ChannelStatusDto>(), false, false, null);
    }
}
