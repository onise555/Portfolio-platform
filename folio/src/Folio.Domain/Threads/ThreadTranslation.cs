using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Domain.Threads;

/// <summary>A throughline's title and claim in another language. Optional, as SPEC 19 asks.</summary>
public sealed record ThreadTranslation(string Language, string Title, string Claim)
{
    public static Result<ThreadTranslation> Create(string? language, string? title, string? claim)
    {
        var code = Translation.Normalise(language);
        if (!Translation.IsSupported(code))
            return Result<ThreadTranslation>.Fail(new Error("translation.language",
                $"Supported languages are {string.Join(", ", Translation.Supported)}."));
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > Thread.MaxTitleLength)
            return Result<ThreadTranslation>.Fail(new Error("thread.title",
                $"Title is required (max {Thread.MaxTitleLength} chars)."));
        if (string.IsNullOrWhiteSpace(claim) || claim.Trim().Length > Thread.MaxClaimLength)
            return Result<ThreadTranslation>.Fail(new Error("thread.claim",
                $"Claim is required (max {Thread.MaxClaimLength} chars)."));
        return Result<ThreadTranslation>.Ok(new ThreadTranslation(code, title.Trim(), claim.Trim()));
    }
}
