using System.Text.RegularExpressions;
using Folio.Domain.Common;

namespace Folio.Domain.Media;

/// <summary>
/// One subtitle track on a video: the language it is in, the name a player shows for it, and
/// the WebVTT file in storage. A video has one track per language; the file is the owner's
/// and is deleted with the track.
/// </summary>
public sealed record CaptionTrack
{
    public const int MaxLanguage = 20;
    public const int MaxLabel = 60;
    public const int MaxStorageKey = 500;

    private static readonly Regex Tag = new("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$", RegexOptions.Compiled);

    private CaptionTrack(string language, string label, string storageKey)
    {
        Language = language;
        Label = label;
        StorageKey = storageKey;
    }

    /// <summary>A language tag - "ka", "en", "pt-BR" - which is what a player's menu keys on.</summary>
    public string Language { get; }

    /// <summary>What the menu shows; the language tag when the owner gave none.</summary>
    public string Label { get; }

    public string StorageKey { get; }

    public static Result<CaptionTrack> Create(string? language, string? label, string? storageKey)
    {
        var tag = language?.Trim() ?? string.Empty;
        if (tag.Length == 0 || tag.Length > MaxLanguage || !Tag.IsMatch(tag))
            return Result<CaptionTrack>.Fail(new Error("media.captions_language",
                "A subtitle track names its language as a tag such as ka, en or pt-BR."));

        var name = string.IsNullOrWhiteSpace(label) ? tag : label.Trim();
        if (name.Length > MaxLabel)
            return Result<CaptionTrack>.Fail(new Error("media.captions_label", $"A track's label is at most {MaxLabel} chars."));

        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Trim().Length > MaxStorageKey)
            return Result<CaptionTrack>.Fail(new Error("media.captions_key", "A subtitle track needs its file."));

        return Result<CaptionTrack>.Ok(new CaptionTrack(tag, name, storageKey.Trim()));
    }
}
