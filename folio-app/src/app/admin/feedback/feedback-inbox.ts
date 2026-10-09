import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink, ActivatedRoute } from '@angular/router';
import { Icon } from 'design';
import { SystemApi } from '../system/system-api';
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
  imports: [RouterLink, DatePipe, FeedbackAuthorRights, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Inbox</h1>
          <p class="screen__lead">References, questions and private notes people left - in one list. @if (result()?.page; as p) { {{ summary(p.totalCount) }} }</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/feedback/import">Import</a>
          <button class="button button--quiet" type="button" (click)="openRights()">Their data…</button>
        </div>
      </header>

      <nav class="tabs ib__tabs" aria-label="Which items">
        @for (s of tabs; track s.key) {
          <button type="button" class="tabs__tab" [class.on]="status() === s.key" [attr.aria-current]="status() === s.key ? 'true' : null" (click)="setStatusTo(s.key)">
            {{ s.label }}@if (statusCount()[s.key]; as n) { <small>{{ n }}</small> }
          </button>
        }
      </nav>

      <div class="bar">
        <select class="input" aria-label="Kind" (change)="kind.set(asSelect($event).value); page.set(1)">
          <option value="" [selected]="!kind()">Every kind</option>
          @for (k of kinds; track k) { <option [value]="k" [selected]="kind() === k">{{ label(k) }}</option> }
        </select>
        @if (loading()) { <span class="meta" role="status">Reading…</span> }
      </div>

      @if (fresh() > 0) {
        <div class="fresh" role="status">
          <span>{{ count(fresh(), 'new item') }} arrived since this list was read.</span>
          <button class="button button--quiet button--small" type="button" (click)="showFresh()">Show</button>
        </div>
      }

      @if (lastDone(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }

      @if (result(); as r) {
        @if (r.page === null) {
          <p class="note note--bad" role="alert">{{ r.error }} <button class="button button--quiet button--small" type="button" (click)="refresh()">Try again</button></p>
        } @else if (rows().length) {
          <div class="ib" [class.ib--open]="!!chosen()">
            <div class="ib__list" role="list">
              @for (f of rows(); track f.content.id) {
                <div class="ib__row" role="listitem" [class.ib__row--on]="chosen()?.content?.id === f.content.id">
                  <a class="ib__go" [routerLink]="['/admin/feedback', f.content.id]" (click)="open(f, $event)">
                    <span class="ib__top">
                      <span [class]="'state ' + kindClass(f)">{{ label(f.content.kind) }}</span>
                      <span class="meta">{{ about(f) }}</span>
                    </span>
                    <b class="ib__who">{{ f.content.authorName }}@if (f.content.authorContext) { · {{ f.content.authorContext }} }</b>
                    <span class="ib__quote">“{{ excerpt(f.content.body) }}”</span>
                  </a>
                  <span class="meta ib__age">{{ age(f.content.submittedAt) }}</span>
                  @if (rowNote()[f.content.id]; as n) { <span class="note ib__note" [class.note--bad]="n.bad" role="status">{{ n.text }}</span> }
                </div>
              }
              @if (r.page && (r.page.hasPrevious || r.page.hasNext)) {
                <div class="actions ib__pager">
                  <button class="button button--quiet button--small" type="button" [disabled]="!r.page.hasPrevious" (click)="page.set(page() - 1)">Newer</button>
                  <span class="note">Page {{ r.page.pageNumber }} of {{ r.page.totalPages }}</span>
                  <button class="button button--quiet button--small" type="button" [disabled]="!r.page.hasNext" (click)="page.set(page() + 1)">Older</button>
                </div>
              }
            </div>

            @if (chosen(); as f) {
              <aside class="panel ib__panel" aria-label="The chosen item">
                <div class="ib__ph">
                  <h2 class="panel__title">{{ label(f.content.kind) }} · {{ about(f) || 'about the portfolio' }}</h2>
                  <span [class]="'state ' + stateClass(f)">{{ stateOf(f) }}</span>
                </div>
                <div class="ib__card">
                  <p class="meta">{{ f.content.authorName }}@if (f.content.authorContext) { · {{ f.content.authorContext }} } · {{ age(f.content.submittedAt) }} ago
                    @if (f.content.rating != null) { · <span class="ib__stars" [attr.aria-label]="f.content.rating + ' of 5'">{{ stars(f.content.rating) }}</span> }</p>
                  <p class="ib__body">{{ f.content.body }}</p>
                </div>

                @switch (f.status) {
                  @case ('Pending') {
                    @if (f.content.kind === 'PrivateNote') {
                      <div class="actions"><button class="button button--small" type="button" (click)="handled(f)" [disabled]="rowBusy() === f.content.id">Mark handled</button></div>
                    } @else if (rejecting() === f.content.id) {
                      <form class="ib__decline" (submit)="$event.preventDefault(); reject(f)">
                        <label class="field"><span class="field__label">The note <em>kept with the record; the author is not told</em></span>
                          <input class="input" [value]="rejectReason()" (input)="rejectReason.set(asInput($event).value)" maxlength="500" /></label>
                        <div class="actions">
                          <button class="button button--danger button--small" type="submit" [disabled]="rowBusy() === f.content.id || !rejectReason().trim()">Decline</button>
                          <button class="button button--quiet button--small" type="button" (click)="rejecting.set(null)">Cancel</button>
                        </div>
                      </form>
                    } @else {
                      <div class="actions">
                        <button class="button button--small" type="button" (click)="approve(f)" [disabled]="rowBusy() === f.content.id || needsConsent(f)">Publish on the site</button>
                        <button class="button button--quiet button--small" type="button" (click)="startReject(f.content.id)" [disabled]="rowBusy() === f.content.id">Decline with a note</button>
                        @if (f.content.kind === 'Question') { <button class="button button--quiet button--small" type="button" (click)="handled(f)" [disabled]="rowBusy() === f.content.id">Mark handled</button> }
                      </div>
                      @if (needsConsent(f)) { <p class="ib__hint">A testimonial goes on the site only after its author consents. <a [routerLink]="['/admin/feedback', f.content.id]">Record their yes</a> on its page.</p> }
                    }
                  }
                  @case ('Handled') {
                    <div class="actions"><button class="button button--quiet button--small" type="button" (click)="reopen(f)" [disabled]="rowBusy() === f.content.id">Reopen</button></div>
                  }
                  @case ('Published') {
                    <p class="ib__hint">On the site. To take it off, or to reply under it, open its page.</p>
                  }
                  @default {
                    <p class="ib__hint">{{ f.rejectionReason ? 'Note: ' + f.rejectionReason : stateOf(f) + '.' }}</p>
                  }
                }

                @if (f.authorEmail) {
                  <div class="field">
                    <label class="field__label" for="ib-answer">Your answer <em>{{ emailReady() ? 'goes by email · kept here' : 'opens in your mail app' }}</em></label>
                    <textarea id="ib-answer" class="input input--area" rows="4" [value]="answer()" (input)="answer.set(asArea($event).value)" maxlength="5000"></textarea>
                    <div class="actions">
                      @if (emailReady()) {
                        <button class="button button--quiet button--small" type="button" (click)="send(f)" [disabled]="rowBusy() === f.content.id || !answer().trim()"><folio-icon name="mail" />Send the answer</button>
                      } @else {
                        <a class="button button--quiet button--small" [class.is-off]="!answer().trim()" [href]="mailto(f)"><folio-icon name="mail" />Open in your mail app</a>
                      }
                    </div>
                    @if (f.answeredAt) { <p class="meta">Sent once · {{ f.answeredAt | date: 'd MMM HH:mm' }}</p> }
                  </div>
                  <div class="ib__author">
                    <span class="ib__t" aria-hidden="true"><folio-icon name="user" /></span>
                    <div class="ib__w"><b>{{ f.authorEmail }}</b><span>export or delete what is held about them</span></div>
                    <button class="lnk" type="button" (click)="openRights()">Their data <folio-icon name="arrow" /></button>
                  </div>
                }
                <a class="lnk" [routerLink]="['/admin/feedback', f.content.id]">Everything about it <folio-icon name="arrow" /></a>
              </aside>
            }
          </div>
        } @else if (kind()) {
          <p class="empty">Nothing of that kind{{ status() ? ' (' + filterLabel(status()).toLowerCase() + ')' : '' }}.</p>
        } @else if (status() === 'Pending') {
          <p class="empty"><b>Nothing waits for you</b><span>New feedback lands here, and this list looks again every minute.</span></p>
        } @else {
          <p class="empty">{{ status() ? 'Nothing here yet.' : 'No feedback yet. When a visitor writes, it lands here.' }}</p>
        }
      } @else {
        <p class="empty" role="status">Reading the inbox…</p>
      }

      <details class="panel settings" [open]="policyDirty()">
        <summary class="panel__title">Form settings <em>what the feedback form on the site accepts</em></summary>
        @if (policy(); as p) {
          <form class="policy" (submit)="$event.preventDefault(); savePolicy()">
            <label class="check"><input type="checkbox" [checked]="p.acceptsFeedback" (change)="setPolicy('acceptsFeedback', $event)" /> Accept feedback <em>the form is closed when this is off</em></label>
            <label class="check"><input type="checkbox" [checked]="p.requiresApproval" (change)="setPolicy('requiresApproval', $event)" /> Hold for approval <em>off: testimonials and questions go on the site as they arrive; private notes never do</em></label>
            <label class="check"><input type="checkbox" [checked]="p.allowsAnonymous" (change)="setPolicy('allowsAnonymous', $event)" /> Allow anonymous <em>without an email address</em></label>
            <label class="check"><input type="checkbox" [checked]="p.requiresRating" (change)="setPolicy('requiresRating', $event)" /> Require a rating <em>1 to 5</em></label>
            <div class="actions">
              <button class="button button--small" type="submit" [disabled]="policyBusy() || !policyDirty()">Save the form settings</button>
              @if (policyNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </form>
        } @else if (policyNote(); as n) {
          <p class="note note--bad" role="status">{{ n.text }} <button class="button button--quiet button--small" type="button" (click)="retryPolicy()">Try again</button></p>
        } @else {
          <p class="empty" role="status">Reading…</p>
        }
      </details>

      <details class="panel settings" id="their-data" [open]="rightsOpen()" (toggle)="rightsOpen.set(asDetails($event).open)">
        <summary class="panel__title">Their data <em>a copy of what is held about someone, or its erasure</em></summary>
        <folio-admin-feedback-author-rights [framed]="false" [heading]="null" />
      </details>
    </div>
  `,
  styles: `
    .ib__tabs { display: flex; flex-wrap: wrap; gap: 2px; border-block-end: 1px solid var(--folio-border); }
    .ib__tabs .tabs__tab {
      position: relative; display: inline-flex; align-items: center; gap: 6px; block-size: 40px; padding: 0 12px;
      border: 0; background: none; font: inherit; color: var(--folio-text-muted); font-size: 14px; font-weight: 500; cursor: pointer; white-space: nowrap;
    }
    .ib__tabs .tabs__tab:first-child { padding-inline-start: 8px; }
    .ib__tabs .tabs__tab small { font-family: var(--folio-font-mono); font-size: 11px; color: var(--folio-text-faint); }
    .ib__tabs .tabs__tab:hover, .ib__tabs .tabs__tab.on { color: var(--folio-text-title); }
    .ib__tabs .tabs__tab.on::after { content: ""; position: absolute; inset-inline: 10px; inset-block-end: -1px; block-size: 2px; border-radius: 2px; background: var(--folio-text-title); }
    .ib__tabs .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: 6px; }
    .meta { font-family: var(--folio-font-mono); font-size: 11.5px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }

    /* The list beside the chosen item: 7/12 and 5/12 when there is room. */
    .ib { display: grid; gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .ib--open { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); } }
    .ib__list { display: grid; padding: 4px 16px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); min-inline-size: 0; }
    .ib__row { position: relative; display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 4px 12px; padding-block: 12px; border-block-start: 1px solid var(--folio-border); }
    .ib__row:first-child { border-block-start: 0; }
    .ib__row--on::before { content: ""; position: absolute; inset-block: 6px; inset-inline-start: -16px; inline-size: 3px; border-radius: 0 3px 3px 0; background: var(--folio-accent); }
    .ib__go { display: grid; gap: 4px; min-inline-size: 0; color: inherit; text-decoration: none; border-radius: 6px; }
    .ib__go:hover .ib__who { color: var(--folio-accent); }
    .ib__go:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 3px; }
    .ib__top { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 8px; }
    .ib__who { font-size: 14px; font-weight: 600; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .ib__quote { font-size: 13.5px; line-height: 1.45; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .ib__age { align-self: start; padding-block-start: 4px; white-space: nowrap; }
    .ib__note { grid-column: 1 / -1; }
    .ib__pager { justify-content: center; padding-block: 10px 6px; border-block-start: 1px solid var(--folio-border); }
    .state--kind-testimonial { background: var(--folio-accent-soft); color: var(--folio-accent); }
    .state--kind-question { background: var(--admin-warn-soft); color: var(--admin-warn); }

    .ib__panel { gap: 14px; }
    @container admin-screen (min-width: 900px) { .ib__panel { position: sticky; inset-block-start: 76px; } }
    .ib__ph { display: flex; flex-wrap: wrap; align-items: flex-start; justify-content: space-between; gap: 8px 12px; }
    .ib__ph .panel__title { max-inline-size: 16rem; }
    .ib__card { display: grid; gap: 8px; padding: 14px 16px; border-radius: 12px; background: var(--folio-ground); }
    .ib__card .meta { margin: 0; line-height: 1.5; }
    .ib__stars { letter-spacing: 0.08em; color: var(--folio-text-title); }
    .ib__body { margin: 0; font-size: 14.5px; line-height: 1.6; color: var(--folio-text-title); white-space: pre-wrap; overflow-wrap: anywhere; }
    .ib__hint { margin: 0; font-size: 13px; line-height: 1.45; color: var(--folio-text-muted); }
    .ib__decline { display: grid; gap: 10px; }
    .ib__author { display: grid; grid-template-columns: 32px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding-block-start: 12px; border-block-start: 1px solid var(--folio-border); }
    .ib__t { display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px; border: 1px solid var(--folio-edge); border-radius: 8px; font-size: 15px; color: var(--folio-text-title); }
    .ib__w { display: grid; min-inline-size: 0; }
    .ib__w b { font-size: 13.5px; font-weight: 600; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .ib__w span { font-size: 12.5px; color: var(--folio-text-muted); }
    .lnk { display: inline-flex; align-items: center; gap: 4px; justify-self: start; min-block-size: 24px; padding: 0; border: 0; background: none; font: inherit; font-size: 13.5px; font-weight: 600; color: var(--folio-accent); text-decoration: none; cursor: pointer; white-space: nowrap; }
    .lnk folio-icon { font-size: 14px; }
    .lnk:hover { color: var(--folio-text-title); }
    .lnk:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: 4px; }
    .is-off { opacity: 0.45; pointer-events: none; }

    .settings > summary { cursor: pointer; list-style-position: inside; }
    .settings > summary em { font-style: normal; font-weight: 400; font-size: 13px; color: var(--folio-text-muted); margin-inline-start: 8px; }
    .policy { display: grid; gap: 4px; }
    .policy em { font-style: normal; color: var(--folio-text-muted); }
    .fresh { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px; padding: 8px 8px 8px 16px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-ground); font-size: 14px; }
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
  /** The item open beside the list; a wide screen opens the first of the queue. */
  private readonly chosenId = signal<string | null>(null);
  readonly chosen = computed(() => this.rows().find(f => f.content.id === this.chosenId()) ?? null);
  readonly answer = signal('');
  readonly emailReady = signal<boolean | null>(null);
  readonly rightsOpen = signal(false);
  /** How many items each tab holds, read once per refresh. */
  readonly statusCount = signal<Record<string, number>>({});
  readonly tabs = [
    { key: 'Pending', label: 'Waiting' }, { key: 'Published', label: 'Published' }, { key: 'Handled', label: 'Handled' },
    { key: 'Rejected', label: 'Declined' }, { key: '', label: 'All' }
  ];
  private readonly system = inject(SystemApi);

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
      if (p) { void this.loadPolicy(p.id); void this.loadCounts(); }
    });
    // A wide screen opens the first item of the list it shows, as the sheet does.
    effect(() => {
      const list = this.rows();
      if (!list.length || list.some(f => f.content.id === this.chosenId())) return;
      if (typeof window !== 'undefined' && window.matchMedia('(min-width: 1100px)').matches) this.pick(list[0]);
    });
    firstValueFrom(this.system.integrations()).then(
      i => this.emailReady.set(i.channels.find(c => c.channel === 'Email')?.configured ?? false),
      () => this.emailReady.set(false));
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

  refresh(): void { this.n.update(n => n + 1); void this.loadCounts(); }

  setStatusTo(status: string): void {
    this.status.set(status);
    this.page.set(1);
    this.chosenId.set(null);
  }

  /** A wide screen opens the item beside the list; a narrow one follows the link to its page. */
  open(f: FeedbackAdmin, e: Event): void {
    if (typeof window === 'undefined' || !window.matchMedia('(min-width: 1100px)').matches) return;
    e.preventDefault();
    this.pick(f);
  }

  private pick(f: FeedbackAdmin): void {
    if (this.chosenId() !== f.content.id) { this.answer.set(''); this.rejecting.set(null); }
    this.chosenId.set(f.content.id);
  }

  async handled(f: FeedbackAdmin): Promise<void> { await this.decide(f, () => this.api.handled(f.content.id), 'is marked handled.'); }
  async reopen(f: FeedbackAdmin): Promise<void> { await this.decide(f, () => this.api.reopen(f.content.id), 'is open again.'); }

  /** The answer, mailed from the site's own address and kept with the record. */
  async send(f: FeedbackAdmin): Promise<void> {
    const text = this.answer().trim();
    if (!text) return;
    await this.decide(f, () => this.api.answer(f.content.id, text), 'is answered by email.');
    if (!this.rowNote()[f.content.id]) this.answer.set('');
  }

  mailto(f: FeedbackAdmin): string {
    return `mailto:${encodeURIComponent(f.authorEmail ?? '')}?body=${encodeURIComponent(this.answer())}`;
  }

  openRights(): void {
    this.rightsOpen.set(true);
    setTimeout(() => document.getElementById('their-data')?.scrollIntoView({ behavior: 'smooth', block: 'start' }));
  }

  /** What it is about: a piece by its title, else where it came from. */
  about(f: FeedbackAdmin): string {
    if (f.workTitle) return `About ${f.workTitle}`;
    // A note from the Contact form names the face it is about.
    if (f.faceTitle) return `About ${f.faceTitle}`;
    return f.source !== 'Visitor' ? sourceLabel(f.source) : '';
  }

  kindClass(f: FeedbackAdmin): string {
    return f.content.kind === 'Testimonial' ? 'state--kind-testimonial' : f.content.kind === 'Question' ? 'state--kind-question' : '';
  }

  stateClass(f: FeedbackAdmin): string {
    return f.status === 'Published' ? 'state--published' : f.status === 'Pending' ? 'state--scheduled' : f.status === 'Rejected' ? 'state--archived' : '';
  }

  stars(n: number): string { return '★'.repeat(Math.max(0, Math.min(5, n))) + '☆'.repeat(Math.max(0, 5 - n)); }

  /** "2 h", "5 d": how long ago it arrived. */
  age(at: string): string {
    const s = Math.max(0, (Date.now() - Date.parse(at)) / 1000);
    if (s < 3600) return `${Math.max(1, Math.floor(s / 60))} min`;
    if (s < 86400) return `${Math.floor(s / 3600)} h`;
    if (s < 86400 * 60) return `${Math.floor(s / 86400)} d`;
    return new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
  asDetails(e: Event): HTMLDetailsElement { return e.target as HTMLDetailsElement; }

  /** One small read per tab for the numbers beside them. */
  private async loadCounts(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const out: Record<string, number> = {};
    await Promise.all(this.tabs.map(t => firstValueFrom(this.api.list(id, t.key || null, 1, 1, this.kind() || null))
      .then(p => { out[t.key] = p.totalCount; }, () => { /* the tab goes without its number */ })));
    this.statusCount.set(out);
  }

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

  /** The first words of what they wrote, cut at a word, for the list; the panel shows it whole. */
  excerpt(body: string): string {
    if (body.length <= 140) return body;
    const cut = body.slice(0, 140);
    return `${cut.slice(0, cut.lastIndexOf(' ') > 80 ? cut.lastIndexOf(' ') : 140).trimEnd()}…`;
  }

  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}

function keyOf(q: Query): string { return `${q.id}|${q.status}|${q.kind}|${q.page}|${q.n}`; }
