using Folio.Domain.Common;

namespace Folio.Application.Common;

/// <summary>Errors raised by orchestration rather than by a domain invariant.</summary>
public static class ApplicationErrors
{
    public static readonly Error PortfolioNotFound = new("portfolio.not_found", "There is no portfolio with that id or address; check it, or open one from your list.");
    public static readonly Error PortfolioForbidden = new("portfolio.forbidden", "This portfolio is another account's; sign in as its owner to see or change it.");
    /// <summary>A collaborator on a piece that is not a draft: only the owner changes what is published (docs/ROLES.md).</summary>
    public static readonly Error WorkDraftsOnly = new("work.forbidden", "A collaborator works on drafts; only the owner changes a piece that is published, scheduled or archived.");
    public static readonly Error WorkNotFound = new("work.not_found", "There is no piece with that id or address; it may have been deleted or moved, so reload the list.");

    /// <summary>
    /// SPEC 10.3: 410 for what was taken down, 404 for what was never up. A slug the public once
    /// knew and that now leads to the bin or the archive answers this, so a crawler drops the
    /// page and a reader is told it existed; a draft answers not-found, because to a visitor it
    /// never did.
    /// </summary>
    public static readonly Error WorkGone = new("work.gone", "This work item has been taken down.");
    public static readonly Error FeedbackNotFound = new("feedback.not_found", "There is no message with that id; it may have been deleted, so reload the Inbox.");
    public static readonly Error ShareLinkNotFound = new("sharelink.not_found", "There is no share link with that id or token; ask whoever sent it for a new one.");
    public static readonly Error MediaNotFound = new("media.not_found", "There is no file with that id in the library; it may have been deleted, so reload the library.");
    public static readonly Error TechnologyNotFound = new("technology.not_found", "There is no technology with that id; it may have been merged or deleted, so reload the list.");
    public static readonly Error DisciplineNotFound = new("discipline.not_found", "There is no practice with that id; it may have been merged or deleted, so reload the list.");
    public static readonly Error ThreadNotFound = new("thread.not_found", "There is no throughline with that id or address; it may have been deleted, so reload the list.");
    public static readonly Error SnapshotNotFound = new("snapshot.not_found", "There is no saved version with that id; reload the history and pick one from it.");
    public static readonly Error RedirectNotFound = new("redirect.not_found", "There is no redirect from that address; check the path, or add one.");
    public static readonly Error PresetNotFound = new("preset.not_found", "There is no preset with that id; it may have been deleted, so reload the list.");
    public static readonly Error ConversationNotFound = new("conversation.not_found", "There is no conversation with that id for this visit; start a new one.");
    public static readonly Error PageNotFound = new("page.not_found", "There is no page with that id or address; it may have been deleted, so reload the list.");
    public static readonly Error CollectionNotFound = new("collection.not_found", "There is no collection with that id; it may have been deleted, so reload the list.");
    public static readonly Error TaxonomySlugTaken = new("taxonomy.slug_taken", "That slug is already used.");
    public static readonly Error ToolNotFound = new("tool.not_found", "There is no tool with that id; it may have been merged or deleted, so reload the list.");
    public static readonly Error TagNotFound = new("tag.not_found", "There is no tag with that id; it may have been merged or deleted, so reload the list.");
    public static readonly Error ThemeNotFound = new("theme.not_found", "There is no theme with that id; it may have been deleted, so pick one from the list.");
    public static readonly Error UserNotFound = new("user.not_found", "There is no account with that id; it may have been deleted, so reload the list.");

    public static readonly Error PortfolioSlugTaken = new("portfolio.slug_taken", "This slug is already in use.");
    public static readonly Error WorkSlugTaken = new("work.slug_taken", "This slug is already used in the portfolio.");
    public static readonly Error ThreadSlugTaken = new("thread.slug_taken", "This slug is already used by another thread.");
    public static readonly Error EmailTaken = new("user.email_taken", "This email is already registered.");
    public static readonly Error AuthRequired = new("auth.required", "This needs a signed-in account; sign in and try again.");
    public static readonly Error UserForbidden = new("user.forbidden", "Only an administrator can do this; ask whoever runs this site.");

    /// <summary>
    /// A session whose account was deleted after it signed in. Not user.forbidden, which named the
    /// wrong cause ("only an administrator can do this") to somebody who had no account at all;
    /// 401, so the admin sends the reader to the sign-in page as it does for an expired session.
    /// </summary>
    public static readonly Error AccountGone = new("auth.account_gone",
        "The account this session belongs to no longer exists; sign in with an account that does.");

    /// <summary>A collaborator outside the doors docs/ROLES.md opens: drafts, the library, their own account.</summary>
    public static readonly Error CollaboratorForbidden = new("user.collaborator_forbidden",
        "A collaborator works on drafts and the media library; ask the portfolio's owner to do this.");
    public static readonly Error UserSuspended = new("user.suspended", "This account is suspended; ask the administrator of this site to let it back in.");

    /// <summary>
    /// Shared taxonomy or media that something still uses (409 with the count). The code is named
    /// at the call site, whole, so the catalogue can read it there; the noun is its module.
    /// </summary>
    public static Error InUse(string code, int count) =>
        new(code, $"This {code[..code.IndexOf('.', StringComparison.Ordinal)]} is still used in {count} "
                  + (count == 1 ? "place; take it out of it first, then delete it." : "places; take it out of them first, then delete it."));

    public static readonly Error TaxonomyNameTaken = new("taxonomy.name_taken", "An entry with this name already exists.");
}
