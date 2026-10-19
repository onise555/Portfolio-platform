using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// The picture a shared link shows, drawn when nothing was chosen.
///
/// <para>SPEC 10.5: publish → OG image. <c>SeoMetadata.OgImage</c> exists so a case study can
/// name its own picture, and most will not - the owner publishes and moves on - so a link pasted
/// into a message rendered as a grey box with a title. This is the fallback: 1200 by 630, the
/// paper, the title in the display cut, the owner's name, and a bar in the theme's accent, which
/// is enough for a card to read as this site's rather than as nobody's.</para>
///
/// <para>Static and pure so the handler is the only thing that knows about storage and the
/// database, and so a test can look at the pixels without either.</para>
/// </summary>
public static class OpenGraphCard
{
    public const int Width = 1200;
    public const int Height = 630;

    /// <summary>The design's own accent, used when the portfolio has no theme to read one from.</summary>
    public const string DefaultAccent = "#1D4ED8";

    private const int Margin = 80;
    private const int BarHeight = 18;

    public static byte[] Render(string title, string subtitle, string accentHex)
    {
        var accent = SKColor.TryParse(accentHex, out var parsed) ? parsed : SKColor.Parse(DefaultAccent);

        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;

        // The site's paper, ink and cobalt (tokens.css): the card reads as the page it links to.
        canvas.Clear(new SKColor(0xFF, 0xFF, 0xFF));

        using var bar = new SKPaint { Color = accent, IsAntialias = false };
        canvas.DrawRect(0, Height - BarHeight, Width, BarHeight, bar);

        // One family in every role, as the design decides; the fallback is whatever the host
        // calls its default, because a card with the wrong face beats a card with no words.
        using var display = SKTypeface.FromFamilyName("Geist", SKFontStyle.Bold)
                            ?? SKTypeface.Default;
        using var text = SKTypeface.FromFamilyName("Geist", SKFontStyle.Normal)
                         ?? SKTypeface.Default;

        using var titlePaint = new SKPaint
        {
            Typeface = display,
            TextSize = 64,
            IsAntialias = true,
            Color = new SKColor(0x0B, 0x0C, 0x0F),
        };
        using var subtitlePaint = new SKPaint
        {
            Typeface = text,
            TextSize = 30,
            IsAntialias = true,
            Color = new SKColor(0x57, 0x5C, 0x68),
        };

        var lines = Wrap(title, titlePaint, Width - 2 * Margin, maxLines: 3);
        var lineHeight = titlePaint.TextSize * 1.15f;

        // The block of title lines sits above the centre line; the name sits under it. Vertical
        // placement is from the middle so one line and three lines both look intended.
        var blockHeight = lines.Count * lineHeight + 24 + subtitlePaint.TextSize;
        var y = (Height - BarHeight - blockHeight) / 2 + titlePaint.TextSize;

        foreach (var line in lines)
        {
            canvas.DrawText(line, Margin, y, titlePaint);
            y += lineHeight;
        }

        canvas.DrawText(Ellipsis(subtitle, subtitlePaint, Width - 2 * Margin), Margin, y + 24, subtitlePaint);

        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    /// <summary>Greedy word wrap; the last allowed line is cut with an ellipsis if more remains.</summary>
    private static List<string> Wrap(string text, SKPaint paint, float width, int maxLines)
    {
        var lines = new List<string>();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var current = string.Empty;

        foreach (var word in words)
        {
            var candidate = current.Length == 0 ? word : $"{current} {word}";

            if (paint.MeasureText(candidate) <= width || current.Length == 0)
            {
                current = candidate;
                continue;
            }

            lines.Add(current);
            current = word;

            if (lines.Count == maxLines - 1)
            {
                var rest = string.Join(' ', words.Skip(words.ToList().IndexOf(word)));
                lines.Add(Ellipsis(rest, paint, width));
                return lines;
            }
        }

        if (current.Length > 0) lines.Add(Ellipsis(current, paint, width));
        return lines.Count == 0 ? new List<string> { string.Empty } : lines;
    }

    private static string Ellipsis(string text, SKPaint paint, float width)
    {
        if (paint.MeasureText(text) <= width) return text;

        var kept = text;
        while (kept.Length > 1 && paint.MeasureText(kept + "…") > width)
            kept = kept[..^1].TrimEnd();

        return kept + "…";
    }
}

/// <summary>
/// Draws and files the card when something is published without one. An outbox handler, for the
/// reason every side effect of publishing is one: the publish is committed, and a card that
/// could not be drawn is a card to retry, not a publish to refuse.
///
/// <para>Idempotent by construction: the first check is whether the page already names a
/// picture, and a second delivery of the same event finds the first delivery's answer.</para>
/// </summary>
public abstract class OpenGraphCardWriter : IOutboxMessageHandler
{
    /// <summary>How a drawn card names itself in the library; the cleanup reads it to tell a card from a photograph.</summary>
    public const string AltPrefix = "Open Graph card for ";

    /// <summary>A card this writer drew - its words, its kind and its exact size - rather than a picture somebody chose.</summary>
    public static bool IsDrawn(MediaAsset asset) =>
        asset.Kind == MediaKind.Image
        && asset.Width == OpenGraphCard.Width && asset.Height == OpenGraphCard.Height
        && asset.AltText is { } alt && alt.StartsWith(AltPrefix, StringComparison.Ordinal);

    private readonly IMediaStorage _storage;
    private readonly ILogger _logger;

    protected OpenGraphCardWriter(FolioDbContext db, IMediaStorage storage, ILogger logger)
    {
        Db = db;
        _storage = storage;
        _logger = logger;
    }

    protected FolioDbContext Db { get; }

    public abstract string EventType { get; }

    public abstract Task Handle(OutboxMessage message, CancellationToken ct);

    /// <summary>
    /// Renders, stores, and registers the card as an image in the owner's library. Null when
    /// storage refused it, which is logged and leaves the page on the site default.
    /// </summary>
    protected async Task<MediaId?> Write(
        Portfolio portfolio, string title, string subtitle, string fileName, CancellationToken ct)
    {
        var png = OpenGraphCard.Render(title, subtitle, await Accent(portfolio, ct));

        await using var stream = new MemoryStream(png);
        var stored = await _storage.Save(stream, fileName, ct);

        if (stored.IsFailure)
        {
            _logger.LogWarning("The Open Graph card for {Title} could not be stored ({Code}).",
                title, stored.Error.Code);
            return null;
        }

        var asset = MediaAsset.Create(
            portfolio.OwnerId, MediaKind.Image, stored.Value.StorageKey,
            altText: AltPrefix + title,
            width: OpenGraphCard.Width, height: OpenGraphCard.Height,
            bytes: stored.Value.Length, contentType: stored.Value.ContentType);

        if (asset.IsFailure)
        {
            await _storage.Delete(stored.Value.StorageKey, ct);
            _logger.LogWarning("The Open Graph card for {Title} was refused by the domain ({Code}).",
                title, asset.Error.Code);
            return null;
        }

        Db.MediaAssets.Add(asset.Value);
        return asset.Value.Id;
    }

    /// <summary>The active theme's accent, or the design's own when the portfolio has no theme.</summary>
    private async Task<string> Accent(Portfolio portfolio, CancellationToken ct)
    {
        if (portfolio.ThemeId is not { } themeId) return OpenGraphCard.DefaultAccent;

        var theme = await Db.PresentationProfiles.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == themeId, ct);

        if (theme is null) return OpenGraphCard.DefaultAccent;

        var accent = theme.Light.Accent;
        return $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
    }
}

public sealed class WorkItemOpenGraphCard : OpenGraphCardWriter
{
    public WorkItemOpenGraphCard(FolioDbContext db, IMediaStorage storage, ILogger<WorkItemOpenGraphCard> logger)
        : base(db, storage, logger) { }

    public override string EventType => nameof(WorkItemPublished);

    public override async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var published = JsonStore.Read<WorkItemPublished>(message.Payload);

        var item = await Db.WorkItems.FirstOrDefaultAsync(w => w.Id == published.WorkItemId, ct);
        if (item is null || item.Seo.OgImage is not null) return;

        var portfolio = await Db.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == item.PortfolioId, ct);
        if (portfolio is null) return;

        var card = await Write(portfolio, item.Title, portfolio.Profile.FullName,
            $"og-{portfolio.Slug.Value}-{item.Slug.Value}.png", ct);
        if (card is null) return;

        item.UpdateSeo(SeoMetadata.Create(item.Seo.MetaTitle, item.Seo.MetaDescription, card).Value);
        await Db.SaveChangesAsync(ct);
    }
}

public sealed class PortfolioOpenGraphCard : OpenGraphCardWriter
{
    private readonly IDateTimeProvider _clock;

    public PortfolioOpenGraphCard(
        FolioDbContext db, IMediaStorage storage, IDateTimeProvider clock,
        ILogger<PortfolioOpenGraphCard> logger)
        : base(db, storage, logger) => _clock = clock;

    public override string EventType => nameof(PortfolioPublished);

    public override async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var published = JsonStore.Read<PortfolioPublished>(message.Payload);

        var portfolio = await Db.Portfolios.FirstOrDefaultAsync(p => p.Id == published.PortfolioId, ct);
        if (portfolio is null || portfolio.Seo.OgImage is not null) return;

        // The home page's card: the name is the title, the headline is the line under it.
        var card = await Write(portfolio, portfolio.Profile.FullName, portfolio.Profile.Headline ?? string.Empty,
            $"og-{portfolio.Slug.Value}.png", ct);
        if (card is null) return;

        portfolio.UpdateSeo(
            SeoMetadata.Create(portfolio.Seo.MetaTitle, portfolio.Seo.MetaDescription, card).Value, _clock);
        await Db.SaveChangesAsync(ct);
    }
}
