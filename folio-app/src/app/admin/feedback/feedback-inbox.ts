import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink, ActivatedRoute } from '@angular/router';
import { catchError, firstValueFrom, map, of, switchMap } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { whileWatched } from '../audience/live';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { FeedbackAuthorRights } from './feedback-author-rights';
import {
  FEEDBACK_KINDS, FEEDBACK_STATUSES, FeedbackAdmin, FeedbackApi, FeedbackPage, FeedbackPolicy,
  kindLabel, screeningLabel, sourceLabel, statusFilterLabel, statusLabel
} from './feedback-api';
import { AdminEnums } from '../shared/enums';

type Query = { id: string | undefined; status: string; kind: string; page: number; n: number };
type Loaded = { key: string; page: FeedbackPage; error: null } | { key: string; page: null; error: string };
type Note = { text: string; bad: boolean };

/**
 * Everything visitors wrote, newest first, and the quick decisions that do not need the whole
 * item open.
 *
 * The inbox is filtered by state and kind on the server (Waiting is the queue the owner works
 * through) and paged the way the API pages. A waiting testimonial or question can be approved
 * or rejected from its row - a rejection still asks for its reason, which the domain keeps -
 * while a private note, which is never published, opens to be answered. The screen looks again
 * every minute and when the owner comes back to the tab; what arrived meanwhile is announced
 * above the list rather than pushed into it under the cursor.
 *
 * The form's own rules (open or closed, held for approval, anonymous, rating) are settings, not
 * inbox work, so they sit folded away under "Form settings".
 */
@Component({
  selector: 'folio-admin-feedback-inbox',
  imports: [RouterLink, DatePipe, FeedbackAuthorRights],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Feedback</h1>
          <p class="screen__lead">
            @if (result()?.page; as p) { {{ summary(p.totalCount) }} } What visitors wrote, and what was decided about it.
          </p>
        </div>
        <a class="button" routerLink="/admin/feedback/import">Import a testimonial</a>
      </header>

      <details class="panel settings" [open]="policyDirty()">
        <summary class="panel__title">Form settings <em class="note">what the feedback form on the site accepts</em></summary>
        @if (policy(); as p) {
          <form class="policy" (submit)="$event.preventDefault(); savePolicy()">
            <label class="check"><input type="checkbox" [checked]="p.acceptsFeedback" (change)="setPolicy('acceptsFeedback', $event)" /> Accept feedback <em>the form is closed when this is off</em></label>
            <label class="check"><input type="checkbox" [checked]="p.requiresApproval" (change)="setPolicy('requiresApproval', $event)" /> Hold for approval <em>off: testimonials and questions go on the site as they arrive; private notes never do</em></label>
            <label class="check"><input type="checkbox" [checked]="p.allowsAnonymous" (change)="setPolicy('allowsAnonymous', $event)" /> Allow anonymous <em>without an email address</em></label>
            <label class="check"><input type="checkbox" [checked]="p.requiresRating" (change)="setPolicy('requiresRating', $event)" /> Require a rating <em>1 to 5</em></label>
            <div class="actions">
              <button class="button" type="submit" [disabled]="policyBusy() || !policyDirty()">Save the form settings</button>
              @if (policyNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </form>
        } @else if (policyNote(); as n) {
          <p class="note note--bad" role="status">{{ n.text }} <button class="button button--quiet" type="button" (click)="retryPolicy()">Try again</button></p>
        } @else {
          <p class="empty">Loading…</p>
        }
      </details>

      <div class="actions">
        <label class="field filter"><span class="field__label">State</span>
          <select class="input" (change)="setStatus($event)">
            <option value="" [selected]="!status()">All</option>
            @for (s of statuses; track s) { <option [value]="s" [selected]="status() === s">{{ filterLabel(s) }}</option> }
          </select></label>
        <label class="field filter"><span class="field__label">Kind</span>
          <select class="input" (change)="kind.set(asSelect($event).value); page.set(1)">
            <option value="" [selected]="!kind()">All</option>
            @for (k of kinds; track k) { <option [value]="k" [selected]="kind() === k">{{ label(k) }}</option> }
          </select></label>
        @if (loading()) { <span class="note" role="status">Loading…</span> }
      </div>

      @if (fresh() > 0) {
        <div class="fresh" role="status">
          <span>{{ count(fresh(), 'new item') }} arrived since this list was read.</span>
          <button class="button button--quiet" type="button" (click)="showFresh()">Show</button>
        </div>
      }

      @if (lastDone(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }

      @if (result(); as r) {
        @if (r.page === null) {
          <p class="note note--bad" role="alert">{{ r.error }} <button class="button button--quiet" type="button" (click)="refresh()">Try again</button></p>
        } @else if (rows().length) {
          <div class="scroll">
            <table class="table">
              <thead>
                <tr><th>Author</th><th>Kind</th><th>What they wrote</th><th>Received</th><th>State</th><th>Auto-check</th><th><span class="visually-hidden">Decide</span></th></tr>
              </thead>
              <tbody>
                @for (f of rows(); track f.content.id) {
                  <tr>
                    <td>
                      {{ f.content.authorName }}
                      @if (f.authorEmail) { <br /><small class="note">{{ f.authorEmail }}</small> }
                      @if (f.content.authorContext) { <br /><small class="note">{{ f.content.authorContext }}</small> }
                    </td>
                    <td>{{ label(f.content.kind) }}@if (f.content.rating != null) { <br /><small class="note">{{ f.content.rating }} of 5</small> }</td>
                    <td class="excerpt">
                      <a [routerLink]="['/admin/feedback', f.content.id]">{{ excerpt(f.content.body) }}</a>
                      @if (f.workTitle) { <br /><small class="note">About {{ f.workTitle }}</small> }
                    </td>
                    <td>{{ f.content.submittedAt | date: 'd MMM yyyy' }}</td>
                    <td>
                      <span class="state" [class.state--published]="f.status === 'Published'">{{ stateOf(f) }}</span>
                      @if (f.publishedAt) { <br /><small class="note">Published {{ f.publishedAt | date: 'd MMM yyyy' }}</small> }
                      @else if (f.moderatedAt) { <br /><small class="note">Decided {{ f.moderatedAt | date: 'd MMM yyyy' }}</small> }
                      @if (f.source !== 'Visitor') { <br /><small class="note">{{ source(f.source) }}</small> }
                    </td>
                    <td>
                      {{ screening(f.screening) }}
                      @if (f.screeningNote) { <br /><small class="note">{{ f.screeningNote }}</small> }
                    </td>
                    <td class="decide">
                      @if (f.status === 'Pending') {
                        @if (f.content.kind === 'PrivateNote') {
                          <a class="button button--quiet" [routerLink]="['/admin/feedback', f.content.id]">Open</a>
                        } @else if (rejecting() !== f.content.id) {
                          <div class="actions">
                            <button class="button" type="button" (click)="approve(f)" [disabled]="rowBusy() === f.content.id || needsConsent(f)"
                              [attr.title]="needsConsent(f) ? 'A testimonial goes on the site only after its author consents. Open it to record their yes.' : null">Approve</button>
                            <button class="button button--quiet" type="button" (click)="startReject(f.content.id)" [disabled]="rowBusy() === f.content.id">Reject</button>
                          </div>
                          @if (needsConsent(f)) { <small class="note">Needs consent first</small> }
                        }
                      }
                      @if (rowNote()[f.content.id]; as n) { <small class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</small> }
                    </td>
                  </tr>
                  @if (rejecting() === f.content.id) {
                    <tr class="reject">
                      <td colspan="7">
                        <form class="reject__form" (submit)="$event.preventDefault(); reject(f)">
                          <label class="field"><span class="field__label">Why reject it <em>kept with the record; the author is not told</em></span>
                            <input class="input" [value]="rejectReason()" (input)="rejectReason.set(asInput($event).value)" maxlength="500" /></label>
                          <div class="actions">
                            <button class="button button--danger" type="submit" [disabled]="rowBusy() === f.content.id || !rejectReason().trim()">Reject</button>
                            <button class="button button--quiet" type="button" (click)="rejecting.set(null)">Cancel</button>
                          </div>
                        </form>
                      </td>
                    </tr>
                  }
                }
              </tbody>
            </table>
          </div>
        } @else if (kind()) {
          <p class="empty">Nothing of that kind{{ status() ? ' (' + filterLabel(status()).toLowerCase() + ')' : '' }}.</p>
        } @else if (status() === 'Pending') {
          <p class="empty">Nothing is waiting for you. New feedback lands here, and this list looks again every minute.</p>
        } @else {
          <p class="empty">{{ status() ? 'Nothing here yet.' : 'No feedback yet. When a visitor writes, it lands here.' }}</p>
        }
        @if (r.page && (r.page.hasPrevious || r.page.hasNext)) {
          <div class="actions">
            <button class="button button--quiet" type="button" [disabled]="!r.page.hasPrevious" (click)="page.set(page() - 1)">Newer</button>
            <span class="note">Page {{ r.page.pageNumber }} of {{ r.page.totalPages }}</span>
            <button class="button button--quiet" type="button" [disabled]="!r.page.hasNext" (click)="page.set(page() + 1)">Older</button>
          </div>
        }
      } @else {
        <p class="empty">Loading…</p>
      }

      <details class="panel settings">
        <summary class="panel__title">A request about someone’s data <em class="note">a copy of what is held, or erasure</em></summary>
        <folio-admin-feedback-author-rights [framed]="false" [heading]="null" />
      </details>
    </div>
  `,
  styles: `
    .settings > summary { cursor: pointer; list-style-position: inside; }
    .settings > summary em { font-style: normal; font-weight: 400; font-size: var(--folio-step--1); margin-inline-start: var(--folio-space-2); }
    .policy { display: grid; gap: var(--folio-space-1); }
    .policy em { font-style: normal; color: var(--folio-text-muted); }
    .filter { inline-size: 14rem; }
    .scroll { overflow-x: auto; }
    .excerpt { max-inline-size: 28rem; }
    .decide { white-space: nowrap; }
    .decide small { display: block; margin-block-start: var(--folio-space-1); }
    .reject td { border-block-start: 0; }
    .reject__form { display: grid; gap: var(--folio-space-2); max-inline-size: 36rem; }
    .fresh { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--folio-space-2); padding: var(--folio-space-2) var(--folio-space-3); border: 1px solid var(--folio-text); border-radius: var(--folio-radius-2); font-size: var(--folio-step--1); }
    .visually-hidden { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
  `
})
export class FeedbackInbox {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(FeedbackApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);

  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get statuses() { return this.enums.values('ModerationStatus', FEEDBACK_STATUSES); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('FeedbackKind', FEEDBACK_KINDS); }
  readonly label = kindLabel;
  readonly stateOf = statusLabel;
  readonly filterLabel = statusFilterLabel;
  readonly screening = screeningLabel;
  readonly source = sourceLabel;
  readonly count = count;

  /** The queue by default; a link may name another state with `?status=`. */
  readonly status = signal(this.initialStatus());
  readonly kind = signal('');
  readonly page = signal(1);
  private readonly n = signal(0);

  private readonly query = computed<Query>(() => ({ id: this.session.portfolio()?.id, status: this.status(), kind: this.kind(), page: this.page(), n: this.n() }));
  private readonly key = computed(() => keyOf(this.query()));

  readonly result = toSignal(
    toObservable(this.query).pipe(
      switchMap(q => q.id
        ? this.api.list(q.id, q.status || null, q.page, 20, q.kind || null).pipe(
            map((p): Loaded => ({ key: keyOf(q), page: p, error: null })),
            catchError((e: ApiProblem) => of<Loaded>({ key: keyOf(q), page: null, error: e.detail || e.title })))
        : of(null))
    ),
    { initialValue: null }
  );

  readonly rows = computed<FeedbackAdmin[]>(() => this.result()?.page?.items ?? []);
  /** A filter or page was changed and its answer has not arrived: the old rows stay, marked as such. */
  readonly loading = computed(() => { const r = this.result(); return !!r && r.key !== this.key(); });
  /** How many items arrived since the list was read (first page only; later pages are history). */
  readonly fresh = signal(0);

  readonly rowBusy = signal<string | null>(null);
  readonly rowNote = signal<Record<string, Note>>({});
  readonly rejecting = signal<string | null>(null);
  readonly rejectReason = signal('');
  readonly lastDone = signal<string | null>(null);

  readonly policy = signal<FeedbackPolicy | null>(null);
  private readonly savedPolicy = signal<FeedbackPolicy | null>(null);
  readonly policyBusy = signal(false);
  readonly policyNote = signal<Note | null>(null);
  readonly policyDirty = computed(() => JSON.stringify(this.policy()) !== JSON.stringify(this.savedPolicy()));

  private readonly guard = unsavedGuard(() => this.policyDirty() || !!this.rejectReason().trim(), 'the unsaved form settings or rejection reason');
  askLeave() { return this.guard.ask(); }

  private initialStatus(): string {
    const asked = this.route.snapshot.queryParamMap.get('status');
    if (asked === null) return 'Pending';
    return asked === '' || (FEEDBACK_STATUSES as readonly string[]).includes(asked) ? asked : 'Pending';
  }

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.loadPolicy(p.id);
    });
    // A new answer resets the "new since" count: what is shown is what was just read.
    effect(() => { this.result(); this.fresh.set(0); });
    whileWatched(() => void this.look());
  }

  summary(total: number): string {
    const s = this.status();
    if (s === 'Pending') return `${count(total, 'item')} waiting.`;
    if (!s) return `${count(total, 'item')} in all.`;
    return `${count(total, 'item')} ${statusFilterLabel(s).toLowerCase()}.`;
  }

  refresh(): void { this.n.update(n => n + 1); }

  showFresh(): void {
    this.page.set(1);
    this.refresh();
  }

  /** Asks whether anything arrived, without touching the rows the owner is reading. */
  private async look(): Promise<void> {
    const q = this.query();
    const shown = this.result()?.page;
    if (!q.id || !shown || q.page !== 1) return;
    try {
      const now = await firstValueFrom(this.api.list(q.id, q.status || null, 1, 20, q.kind || null));
      if (keyOf(this.query()) !== keyOf(q)) return;
      const seen = new Set(shown.items.map(f => f.content.id));
      const newest = shown.items[0]?.content.submittedAt ?? '';
      this.fresh.set(now.items.filter(f => !seen.has(f.content.id) && f.content.submittedAt >= newest).length);
    } catch { /* the next look asks again */ }
  }

  needsConsent(f: FeedbackAdmin): boolean { return f.content.kind === 'Testimonial' && !f.consentedAt; }

  async approve(f: FeedbackAdmin): Promise<void> {
    await this.decide(f, () => this.api.moderate(f.content.id, { approve: true, rejectionReason: null }),
      f.content.kind === 'Testimonial' ? 'is approved and on the site.' : 'is approved.');
  }

  startReject(id: string): void {
    this.rejectReason.set('');
    this.rejecting.set(id);
  }

  async reject(f: FeedbackAdmin): Promise<void> {
    const reason = this.rejectReason().trim();
    if (!reason) return;
    await this.decide(f, () => this.api.moderate(f.content.id, { approve: false, rejectionReason: reason }), 'is rejected.');
  }

  /**
   * One quick decision: its row is busy while it runs, then the list is read again. On the
   * Waiting filter a decided row leaves the list, so the outcome is said above it, by name; a
   * refusal stays on the row that was refused.
   */
  private async decide(f: FeedbackAdmin, call: () => ReturnType<FeedbackApi['moderate']>, done: string): Promise<void> {
    const id = f.content.id;
    this.rowBusy.set(id);
    this.lastDone.set(null);
    this.rowNote.update(n => { const { [id]: _, ...rest } = n; return rest; });
    try {
      await firstValueFrom(call());
      this.rejecting.set(null);
      this.rejectReason.set('');
      this.lastDone.set(`${f.content.authorName}’s ${kindLabel(f.content.kind).toLowerCase()} ${done}`);
      this.refresh();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.rowNote.update(n => ({ ...n, [id]: { text: p.detail || p.title || 'That did not go through.', bad: true } }));
    } finally {
      this.rowBusy.set(null);
    }
  }

  retryPolicy(): void {
    const id = this.session.portfolio()?.id;
    this.policyNote.set(null);
    if (id) void this.loadPolicy(id);
  }

  private async loadPolicy(id: string): Promise<void> {
    try {
      const admin = await firstValueFrom(this.admin.portfolio(id));
      this.policy.set({ ...admin.feedbackPolicy });
      this.savedPolicy.set({ ...admin.feedbackPolicy });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.policyNote.set({ text: p.detail || p.title || 'The form settings could not be read.', bad: true });
    }
  }

  setPolicy(key: keyof FeedbackPolicy, e: Event): void {
    const checked = (e.target as HTMLInputElement).checked;
    this.policy.update(p => (p ? { ...p, [key]: checked } : p));
    this.policyNote.set(null);
  }

  async savePolicy(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const p = this.policy();
    if (!id || !p) return;
    this.policyBusy.set(true);
    this.policyNote.set(null);
    try {
      await firstValueFrom(this.api.updatePolicy(id, p));
      this.savedPolicy.set({ ...p });
      this.policyNote.set({ text: 'The form settings are saved.', bad: false });
    } catch (e) {
      const x = e as Partial<ApiProblem>;
      this.policyNote.set({ text: x.detail || x.title || 'That did not go through.', bad: true });
    } finally {
      this.policyBusy.set(false);
    }
  }

  setStatus(e: Event): void {
    this.status.set(this.asSelect(e).value);
    this.page.set(1);
  }

  excerpt(body: string): string {
    return body.length > 140 ? `${body.slice(0, 140).trimEnd()}…` : body;
  }

  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}

function keyOf(q: Query): string { return `${q.id}|${q.status}|${q.kind}|${q.page}|${q.n}`; }
