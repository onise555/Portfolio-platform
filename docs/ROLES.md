# Who may do what

Three roles (`UserRole`), two kinds of authority, kept apart on purpose:

- **Administrator** runs the instance: accounts, the shared vocabulary (disciplines, technologies,
  tools, tags), the outbox, the audit trail, integrations. The first account is one.
- **Owner** owns portfolios and nothing beyond them. Everything about a portfolio is theirs.
- **Collaborator** helps on a portfolio someone else owns, as its owner allows: they are added to
  that portfolio by its owner (`Portfolio.Collaborators`), and a Collaborator owns no portfolio.

## The Collaborator, decided by the owner on 2026-10-09

**Drafts only.** A Collaborator creates pieces and edits pieces that are drafts - never published
ones - and cannot publish, schedule, take down, archive, bin or restore. When a draft is ready they
mark it ready (`POST /api/v1/work/{id}/ready`); the owner sees it in Overview's "Needs you" and
publishes it, or sends it back.

**No visitors' data.** Not the Inbox (feedback carries names and emails), not Visits, not share
links (who opened what), not Conversations, not the notification settings.

**Not the owner's portfolio itself.** Not the profile, history, faces, translations of the
profile, layout, look, site settings, redirects, CV settings, export or deletion; not the owner's
account. Their own account (password, two-factor, passkeys, preferences, where they are signed in,
their address) is theirs - and a sign-in to it from a new device is emailed to them directly, since
they have no notification settings of their own.

**The media library is shared with the owner.** A file a Collaborator uploads belongs to the
owner of the portfolio they work on - it is the portfolio's picture, not theirs - and they may
describe it (alt text, title, captions, poster). They may not delete or replace a file, or touch
collections: those reach published pages.

## The use cases a Collaborator may run

Every other owner-scoped use case answers a Collaborator as it answers a stranger. This list is
the whole of it, and `RoleRules` (Guardrails) holds the code to it: a handler that lets a
Collaborator in and is not named here fails the build, and so does a name here that no handler
uses.

| Use case | What it allows | Condition |
|---|---|---|
| `ListPortfoliosHandler` | The portfolios they work on, each marked with their role | - |
| `GetPortfolioByIdHandler` | Read the portfolio they work on (its faces and vocabulary for the editor) | a collaborator on it |
| `ListWorkItemsHandler` | The pieces, every state | a collaborator on it |
| `GetWorkItemByIdHandler` | One piece, read | a collaborator on its portfolio |
| `ListWorkTranslationsHandler` | Its translations, read | a collaborator on its portfolio |
| `CreateWorkItemHandler` | A new piece - always a draft | a collaborator on it |
| `DraftFromRepositoryHandler` | A draft read from a repository | a collaborator on it |
| `ConfirmRepositoryDraftHandler` | That draft saved | a collaborator on it |
| `DuplicateWorkItemHandler` | A copy - a new draft | a collaborator on its portfolio |
| `UpdateWorkItemBasicsHandler` | Title, summary, period, language | the piece is a draft |
| `UpdateWorkItemSeoHandler` | Its search words | the piece is a draft |
| `SetWorkItemCoverHandler` | Its cover | the piece is a draft |
| `ReplaceWorkItemTagsHandler` | Its tags | the piece is a draft |
| `SetWorkItemDisciplinesHandler` | Its practices | the piece is a draft |
| `ChangeWorkItemSlugHandler` | Its address | the piece is a draft |
| `SetWorkItemFacetHandler` | A facet (code, film, game, ...) | the piece is a draft |
| `RemoveWorkItemFacetHandler` | A facet removed | the piece is a draft |
| `AppendWorkItemBlockHandler` | A block added | the piece is a draft |
| `RemoveWorkItemBlockHandler` | A block removed | the piece is a draft |
| `ReplaceWorkItemBlocksHandler` | The blocks in order | the piece is a draft |
| `SetWorkItemLayoutHandler` | Its layout | the piece is a draft |
| `SetWorkItemBlockTranslationHandler` | A block in another language | the piece is a draft |
| `RemoveWorkItemBlockTranslationHandler` | That translation removed | the piece is a draft |
| `SetTranslationHandler` | Title and summary in another language | the piece is a draft |
| `RemoveTranslationHandler` | That translation removed | the piece is a draft |
| `ReplaceWorkItemAwardsHandler` | Its awards | the piece is a draft |
| `CreateDraftPreviewHandler` | A private preview link of the draft | the piece is a draft |
| `MarkWorkItemReadyHandler` | "Ready for the owner" | the piece is a draft |
| `ClearWorkItemReadyHandler` | The hand-over taken back - by the owner ("send it back") or by whoever marked it | the piece is a draft |
| `ListMediaAssetsHandler` | The owner's library | a collaborator on one of the owner's portfolios |
| `GetMediaSummaryHandler` | The library's counts and its room | the same |
| `GetMediaAssetHandler` | One file | the same |
| `ListMediaUsagesHandler` | Where a file is used | the same |
| `UploadMediaAssetHandler` | A new file, owned by the portfolio's owner - a large one sent in parts lands here too when its parts are complete | the same |
| `BeginMediaUploadHandler` | A large file begun in parts, weighed against the owner's library before the first part | the same |
| `UpdateMediaAssetHandler` | Alt text and title | the same |
| `AddMediaCaptionsHandler` | Captions on a video | the same |
| `RemoveMediaCaptionsHandler` | Those captions removed | the same |
| `SetMediaPosterHandler` | A video's poster | the same |
| `SuggestAltTextHandler` | An alt text suggested | the same |

The owner decides who helps: `POST /api/v1/portfolios/{id}/collaborators` (an existing account
whose role is Collaborator) and `DELETE /api/v1/portfolios/{id}/collaborators/{userId}` - owner
only. A Collaborator cannot create a portfolio of their own.
