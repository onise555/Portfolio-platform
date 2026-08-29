using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed record Author
{
    private Author(string displayName, EmailAddress? email, UserId? userId, string? context)
    {
        DisplayName = displayName;
        Email = email;
        UserId = userId;
        Context = context;
    }

    public string DisplayName { get; }
    public EmailAddress? Email { get; }
    public UserId? UserId { get; }
    public string? Context { get; }

    public bool IsAnonymous => Email is null && UserId is null;

    public static Result<Author> Create(
        string? displayName, EmailAddress? email = null, UserId? userId = null, string? context = null)
    {
        var name = string.IsNullOrWhiteSpace(displayName) ? "Anonymous" : displayName.Trim();
        if (name.Length > 80)
            return Result<Author>.Fail(new Error("feedback.author_name", "Display name exceeds 80 characters."));
        if (context is { Length: > 120 })
            return Result<Author>.Fail(new Error("feedback.author_context", "Author context exceeds 120 characters."));
        return Result<Author>.Ok(new Author(name, email, userId, context?.Trim()));
    }
}
