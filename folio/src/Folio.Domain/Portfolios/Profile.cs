using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record Profile
{
    private Profile(
        string fullName, string? headline, string? bio, MediaId? avatar,
        string? location, AvailabilityStatus availability, string? availabilityNote, string? responseTime)
    {
        FullName = fullName;
        Headline = headline;
        Bio = bio;
        Avatar = avatar;
        Location = location;
        Availability = availability;
        AvailabilityNote = availabilityNote;
        ResponseTime = responseTime;
    }

    /// <summary>The longest "Answers in" line: a phrase, not a policy.</summary>
    public const int MaxResponseTime = 80;

    public string FullName { get; }
    public string? Headline { get; }
    public string? Bio { get; }
    public MediaId? Avatar { get; }
    public string? Location { get; }
    public AvailabilityStatus Availability { get; }
    public string? AvailabilityNote { get; }

    /// <summary>
    /// How soon the owner answers, in their words - "Two days, usually sooner" - for the Contact
    /// page's facts. Optional: a page that promises nothing says nothing.
    /// </summary>
    public string? ResponseTime { get; }

    public bool IsComplete => !string.IsNullOrWhiteSpace(Headline);

    public static Result<Profile> Create(
        string fullName, string? headline = null, string? bio = null,
        MediaId? avatar = null, string? location = null,
        AvailabilityStatus availability = AvailabilityStatus.OpenToWork, string? availabilityNote = null,
        string? responseTime = null)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > 100)
            return Result<Profile>.Fail(new Error("profile.fullname", "Full name is required (max 100 chars)."));
        if (headline is { Length: > 120 })
            return Result<Profile>.Fail(new Error("profile.headline", "Headline exceeds 120 characters."));
        if (bio is { Length: > 2000 })
            return Result<Profile>.Fail(new Error("profile.bio", "Bio exceeds 2000 characters."));
        if (location is { Length: > 80 })
            return Result<Profile>.Fail(new Error("profile.location", "Location exceeds 80 characters."));
        if (availabilityNote is { Length: > 140 })
            return Result<Profile>.Fail(new Error("profile.availability_note",
                "Availability note exceeds 140 characters."));
        if (responseTime?.Trim() is { Length: > MaxResponseTime })
            return Result<Profile>.Fail(new Error("profile.response_time",
                $"How soon you answer is at most {MaxResponseTime} characters."));
        return Result<Profile>.Ok(new Profile(
            fullName.Trim(), headline?.Trim(), bio?.Trim(), avatar,
            location?.Trim(), availability, availabilityNote?.Trim(),
            string.IsNullOrWhiteSpace(responseTime) ? null : responseTime.Trim()));
    }
}
