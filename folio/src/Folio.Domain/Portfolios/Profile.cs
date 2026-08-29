using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record Profile
{
    private Profile(
        string fullName, string? headline, string? bio, MediaId? avatar,
        string? location, AvailabilityStatus availability, string? availabilityNote)
    {
        FullName = fullName;
        Headline = headline;
        Bio = bio;
        Avatar = avatar;
        Location = location;
        Availability = availability;
        AvailabilityNote = availabilityNote;
    }

    public string FullName { get; }
    public string? Headline { get; }
    public string? Bio { get; }
    public MediaId? Avatar { get; }
    public string? Location { get; }
    public AvailabilityStatus Availability { get; }
    public string? AvailabilityNote { get; }

    public bool IsComplete => !string.IsNullOrWhiteSpace(Headline);

    public static Result<Profile> Create(
        string fullName, string? headline = null, string? bio = null,
        MediaId? avatar = null, string? location = null,
        AvailabilityStatus availability = AvailabilityStatus.OpenToWork, string? availabilityNote = null)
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
        return Result<Profile>.Ok(new Profile(
            fullName.Trim(), headline?.Trim(), bio?.Trim(), avatar,
            location?.Trim(), availability, availabilityNote?.Trim()));
    }
}
