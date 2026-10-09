using Folio.Domain.Common;

namespace Folio.Application.Common;

/// <summary>Errors raised by orchestration rather than by a domain invariant.</summary>
public static class ApplicationErrors
{
    public static readonly Error PortfolioNotFound = new("portfolio.not_found", "Portfolio not found.");
    public static readonly Error PortfolioForbidden = new("portfolio.forbidden", "Only the owner can modify this portfolio.");
    /// <summary>A collaborator on a piece that is not a draft: only the owner changes what is published (docs/ROLES.md).</summary>
    public static readonly Error WorkDraftsOnly = new("work.forbidden", "A collaborator works on drafts; only the owner changes a piece that is published, scheduled or archived.");
    public static readonly Error WorkNotFound = new("work.not_found", "Work item not found.");

    /// <summary>
    /// SPEC 10.3: 410 for what was taken down, 404 for what was never up. A slug the public once
    /// knew and that now leads to the bin or the archive answers this, so a crawler drops the
    /// page and a reader is told it existed; a draft answers not-found, because to a visitor it
    /// never did.
    /// </summary>
    public static readonly Error WorkGone = new("work.gone", "This work item has been taken down.");
    public static readonly Error FeedbackNotFound = new("feedback.not_found", "Feedback not found.");
    public static readonly Error ShareLinkNotFound = new("sharelink.not_found", "Share link not found.");
    public static readonly Error MediaNotFound = new("media.not_found", "Media asset not found.");
    public static readonly Error TechnologyNotFound = new("technology.not_found", "Technology not found.");
    public static readonly Error DisciplineNotFound = new("discipline.not_found", "Discipline not found.");
    public static readonly Error ThreadNotFound = new("thread.not_found", "Thread not found.");
    public static readonly Error SnapshotNotFound = new("snapshot.not_found", "Snapshot not found.");
    public static readonly Error RedirectNotFound = new("redirect.not_found", "Redirect not found.");
    public static readonly Error PresetNotFound = new("preset.not_found", "Preset not found.");
    public static readonly Error ConversationNotFound = new("conversation.not_found", "Conversation not found.");
    public static readonly Error PageNotFound = new("page.not_found", "Page not found.");
    public static readonly Error CollectionNotFound = new("collection.not_found", "Collection not found.");
    public static readonly Error TaxonomySlugTaken = new("taxonomy.slug_taken", "That slug is already used.");
    public static readonly Error ToolNotFound = new("tool.not_found", "Tool not found.");
    public static readonly Error TagNotFound = new("tag.not_found", "Tag not found.");
    public static readonly Error ThemeNotFound = new("theme.not_found", "Theme not found.");
    public static readonly Error UserNotFound = new("user.not_found", "User not found.");

    public static readonly Error PortfolioSlugTaken = new("portfolio.slug_taken", "This slug is already in use.");
    public static readonly Error WorkSlugTaken = new("work.slug_taken", "This slug is already used in the portfolio.");
    public static readonly Error ThreadSlugTaken = new("thread.slug_taken", "This slug is already used by another thread.");
    public static readonly Error EmailTaken = new("user.email_taken", "This email is already registered.");
    public static readonly Error AuthRequired = new("auth.required", "This action requires an authenticated owner.");
    public static readonly Error UserForbidden = new("user.forbidden", "Only an active owner can manage accounts.");
    public static readonly Error UserSuspended = new("user.suspended", "This account is suspended.");

    public static Error InUse(string resource, int count) =>
        new($"{resource}.in_use",
            $"This {resource} is still referenced by {count} item(s). Detach it before deleting.");

    public static readonly Error TaxonomyNameTaken = new("taxonomy.name_taken", "An entry with this name already exists.");
}
