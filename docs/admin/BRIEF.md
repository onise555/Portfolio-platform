# Folio admin — shared brief for every area agent

Repo: C:\Users\tsots\Desktop\folio-platform (git, branch main). Frontend: folio-app/ (Angular 20, standalone,
zoneless, signals, OnPush). Backend: folio/ (ASP.NET Core 8). The admin lives in folio-app/src/app/admin/.

## Your job
Build the owner-facing admin screens for ONE area (named in your task) so that every owner endpoint of that
area listed in your task is reachable from the UI, with real loading / empty / error / success states.
"Everything from the backend": no hardcoded data; every value shown comes from the API; every field the
request DTO accepts is editable.

## Hard rules
1. Put ALL your files in folio-app/src/app/admin/<area>/ (the folder named in your task). Create:
   - `<area>-api.ts` — an `@Injectable({ providedIn: 'root' })` client for your endpoints, same pattern as
     admin/admin-api.ts: `private readonly origin = inject(API_ORIGIN).replace(/\/$/, '')`,
     `base = \`${origin}/api/v1\``, every call `.pipe(catchError(toProblem))` with
     `import { toProblem } from '../admin-api'`. Types come from
     `import type { components } from '../../core/api/schema'` (schema.ts is generated from the live API and is
     current). Do not hand-write DTO shapes that exist in schema.ts.
   - one or more screen components (standalone, `changeDetection: OnPush`, `styleUrl: '../admin.css'`, plus a
     small `styles` block for anything screen-specific).
2. DO NOT edit any file outside your folder. In particular not admin-api.ts, admin.routes.ts,
   admin-shell.ts, admin.css, admin-session.ts, schema.ts, models.ts, the public site, or the backend.
   If you need a route, a nav entry or a backend change, put it in your final report instead.
3. Portfolio id: `inject(AdminSession).portfolio()?.id` (admin/admin-session.ts). The current user:
   `inject(AdminSession).user()`.
4. Shared pieces you may import: `MediaPicker` from '../shared/media-picker' (selector `folio-media-picker`,
   input `[value]` media id | null, input `label`, output `(picked)` MediaAsset | null) for any media-id field;
   `AdminApi` from '../admin-api' (media list, upload, mediaUrl(storageKey), portfolio(id) → PortfolioAdminDto);
   `Brand, brandKeyOf, Icon` from 'design' (folio-brand shows a technology/brand mark from a key).
5. Style: use the classes in admin/admin.css — `.screen .screen__head .screen__title .screen__lead .field
   .field__label .field__help .input .input--area .input--mono .row .row--2 .row--3 .check .button
   .button--quiet .button--danger .actions .panel .panel__title .table .state .state--published .note
   .note--ok .note--bad .empty`. Read admin/profile-editor.ts and admin/work-list.ts first and match them.
   Dense, quiet, no decoration. Destructive actions (delete, revoke, erase) need an explicit confirm step in
   the UI (a second "Yes, delete" button), not `window.confirm`.
6. Errors: the API answers `ApiProblem` (`code`, `title`, `detail`, `errors`); show `detail || title` near the
   control that failed; branch on `code` only when the screen must behave differently.
7. Antiforgery and cookies are handled by Angular's interceptor already; just use HttpClient.
8. Read the backend to understand semantics before building: folio/src/Folio.Api/Endpoints/*.cs (route, request
   type, what it returns), folio/src/Folio.Api/Requests/Requests.cs, and the domain rules/limits in
   folio/src/Folio.Domain (max lengths, enums) so the form validates the same way. docs/api-surface.txt lists
   every operation.
9. Doc comments in the house style: a short prose paragraph per component saying what the screen is for and
   why it behaves as it does (see existing admin files). No banners, no emoji.
10. Done means: `cd folio-app && npx tsc --noEmit -p tsconfig.app.json` exits 0 with your files in place.
    Do not start dev servers, do not run the backend, do not commit, do not push.

## Final report (your last message)
- Files created.
- Routes to add, exactly: `{ path: '...', loadComponent: () => import('./<area>/<file>').then(m => m.<Class>), title: '...' }`
- Sidebar entries: label → path, and which group (Content / Audience / Site / Settings).
- Every endpoint of your area and where in the UI it is reachable; any endpoint you could not wire, and why.
- Any backend gap you found (a field the UI needs that the API does not give), as one line each.
