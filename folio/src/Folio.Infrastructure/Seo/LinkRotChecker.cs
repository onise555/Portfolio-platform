using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Seo;

public sealed class LinkRotOptions
{
    /// <summary>Daily. The thing being watched is somebody else's server going away, which
    /// happens on the scale of weeks - checking hourly would be four hundred requests a day to
    /// other people's hosts to learn the same thing.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(24);

    /// <summary>How long to wait after start before the first sweep, so a restart loop cannot
    /// turn into a burst of outbound traffic.</summary>
    public TimeSpan StartDelay { get; set; } = TimeSpan.FromMinutes(5);


    /// <summary>Between one link and the next, so a portfolio citing forty pages on one host does
    /// not arrive there as a burst.</summary>
    public TimeSpan Pause { get; set; } = TimeSpan.FromMilliseconds(400);

    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Finds the links a portfolio cites that have stopped answering.
///
/// <para>Portfolios rot outwards, and nothing about that rot touches this system. An itch.io page
/// comes down, a repository is made private, a company is acquired and its site redirected, a
/// video is removed - and the portfolio goes on citing all of it. The owner finds out when
/// somebody they sent it to finds out, which is the one moment it costs something.</para>
///
/// <para><c>NotificationKind.LinkRotted</c> has been in the enum since notifications were written.
/// The owner could route it to Telegram, set quiet hours for it and give it an urgency floor, and
/// nothing in the system could ever raise it - one of five kinds that were preferences over an
/// event that did not exist.</para>
///
/// <para>Three consecutive failures before anybody is told, and told once per stretch of being
/// dead. A single 500 is somebody restarting a server; being told about the same dead repository
/// every night is how a notification channel gets muted, and a muted channel loses the next thing
/// it carries too.</para>
/// </summary>
public sealed class LinkRotChecker : BackgroundService
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<LinkRotOptions> _options;
    private readonly ILogger<LinkRotChecker> _logger;

    public LinkRotChecker(
        IServiceScopeFactory scopeFactory,
        IOptions<LinkRotOptions> options,
        ILogger<LinkRotChecker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _options.Value;

        if (!options.Enabled)
        {
            _logger.LogInformation("Link checking is disabled.");
            return;
        }

        try
        {
            await Task.Delay(options.StartDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepOnce(options, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "A link-checking sweep failed; retrying after the interval.");
            }

            try
            {
                await Task.Delay(options.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task SweepOnce(LinkRotOptions options, CancellationToken ct)
    {
        if (!await OneAtATime.WaitAsync(TimeSpan.Zero, ct)) return;

        try
        {
            await Sweep(options, ct);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>One pass over the published portfolios. Internal so a test can drive it without
    /// waiting a day for the timer, exactly as the outbox dispatcher is.</summary>
    internal async Task Sweep(LinkRotOptions options, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var probe = scope.ServiceProvider.GetRequiredService<ILinkProbe>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        // Every published portfolio, every sweep. There is no batch here, and two attempts at one
        // are why.
        //
        // Taking the first N by id looked like the outbox and the scheduled publisher, and it is
        // not the same thing: their batches drain. A message is marked processed, a due item is
        // published, so the next pass sees different rows. Nothing here drains - a portfolio is
        // checked and stays exactly as eligible as it was - so "the first twenty" meant the same
        // twenty forever and the twenty-first was never checked at all.
        //
        // Ordering by the oldest check instead did not fix it either, and failed in a way worth
        // recording: a portfolio that cites no links never gets a LinkChecks row, so its minimum
        // stays null, so it sorts first on every sweep and starves everything behind it. The
        // ordering key only exists for portfolios the work has already been done for.
        //
        // So the bound is the rate rather than the count. Pause sits between links, the sweep runs
        // daily, and a thousand portfolios of twenty links each at 400ms is a little over two
        // hours - inside the interval, and polite to the hosts on the other end. Cancellation is
        // what stops it, not arithmetic.
        var portfolios = await db.Portfolios
            .Where(p => p.State == PublicationState.Published)
            .OrderBy(p => p.Id)
            .ToListAsync(ct);

        foreach (var portfolio in portfolios)
        {
            var published = await db.WorkItems
                .Where(w => w.PortfolioId == portfolio.Id && w.State == PublicationState.Published)
                .ToListAsync(ct);

            var cited = CitedLinks.Of(portfolio, published);
            if (cited.Count == 0) continue;

            var known = await db.LinkChecks
                .Where(c => c.PortfolioId == portfolio.Id)
                .ToListAsync(ct);

            // A link the owner has since removed stops being watched. Otherwise the table grows
            // forever and eventually reports on a citation that is no longer on the page.
            var current = cited.Select(l => l.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var abandoned = known.Where(c => !current.Contains(c.Url)).ToList();
            if (abandoned.Count > 0) db.LinkChecks.RemoveRange(abandoned);

            foreach (var link in cited)
            {
                ct.ThrowIfCancellationRequested();

                var result = await probe.Probe(link.Url, ct);

                var state = known.FirstOrDefault(
                    c => string.Equals(c.Url, link.Url, StringComparison.OrdinalIgnoreCase));

                if (state is null)
                {
                    state = new LinkCheck(portfolio.Id, link.Url, link.Where);
                    db.LinkChecks.Add(state);
                }

                if (state.Record(result.Reachable, result.Status, link.Where, clock.UtcNow))
                {
                    // Through the aggregate, so the notification travels the same road every other
                    // one does - the outbox, the owner's routing, their quiet hours.
                    portfolio.ReportRottedLink(link.Url, result.Status, link.Where, clock);

                    _logger.LogWarning(
                        "{Where} in portfolio {Slug} has failed {Count} checks in a row "
                        + "(last status {Status}): {Url}",
                        link.Where, portfolio.Slug.Value, state.ConsecutiveFailures,
                        result.Status, link.Url);
                }

                if (options.Pause > TimeSpan.Zero) await Task.Delay(options.Pause, ct);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
