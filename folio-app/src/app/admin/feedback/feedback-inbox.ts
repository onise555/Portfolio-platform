import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink, ActivatedRoute } from '@angular/router';
import { catchError, firstValueFrom, map, of, switchMap } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { FeedbackAuthorRights } from './feedback-author-rights';
import { FEEDBACK_KINDS, FEEDBACK_STATUSES, FeedbackAdmin, FeedbackApi, FeedbackPage, FeedbackPolicy, kindLabel } from './feedback-api';
import { AdminEnums } from '../shared/enums';

type Loaded = { page: FeedbackPage; error: null } | { page: null; error: string };

/**
 * Everything visitors wrote, newest first, with the rules for what they may write at the top.
 *
 * The policy panel is the portfolio's own four switches, read from the portfolio and saved as
 * one call. Below it the inbox, filtered by moderation state and by kind on the server (Pending
 * is the queue the owner works through) and paged the way the API pages. Each row says what the
 * automatic screening decided, when something screened it, so an escalated item reads
 * differently from one no model has seen. Deciding happens on the item itself.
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
            @if (result()?.page; as p) { {{ p.totalCount }} {{ statusLabel() }}. } What visitors wrote, and what was decided about it.
          </p>
        </div>
        <a class="button" routerLink="/admin/feedback/import">Import a testimonial</a>
      </header>

      <form class="panel" (submit)="$event.preventDefault(); savePolicy()">
        <h2 class="panel__title">What the site accepts</h2>
        @if (policy(); as p) {
          <div class="policy">
            <label class="check"><input type="checkbox" [checked]="p.acceptsFeedback" (change)="setPolicy('acceptsFeedback', $event)" /> Accept feedback <em>the form is closed when this is off</em></label>
            <label class="check"><input type="checkbox" [checked]="p.requiresApproval" (change)="setPolicy('requiresApproval', $event)" /> Hold for approval <em>off: testimonials and questions publish on arrival; private notes never do</em></label>
            <label class="check"><input type="checkbox" [checked]="p.allowsAnonymous" (change)="setPolicy('allowsAnonymous', $event)" /> Allow anonymous <em>without an email address</em></label>
            <label class="check"><input type="checkbox" [checked]="p.requiresRating" (change)="setPolicy('requiresRating', $event)" /> Require a rating <em>1 to 5</em></label>
          </div>
          <div class="actions">
            <button class="button" type="submit" [disabled]="policyBusy() || !policyDirty()">Save the rules</button>
            @if (policyNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        } @else if (policyNote(); as n) {
          <p class="note note--bad" role="status">{{ n.text }}</p>
        } @else {
          <p class="empty">Loading…</p>
        }
      </form>

      <div class="actions">
        <label class="field filter"><span class="field__label">State</span>
          <select class="input" (change)="setStatus($event)">
            <option value="" [selected]="!status()">All</option>
            @for (s of statuses; track s) { <option [value]="s" [selected]="status() === s">{{ s === 'Rejected' ? 'Rejected or withdrawn' : s }}</option> }
          </select></label>
        <label class="field filter"><span class="field__label">Kind</span>
          <select class="input" (change)="kind.set(asSelect($event).value); page.set(1)">
            <option value="" [selected]="!kind()">All</option>
            @for (k of kinds; track k) { <option [value]="k" [selected]="kind() === k">{{ label(k) }}</option> }
          </select></label>
      </div>

      @if (result(); as r) {
        @if (r.page === null) {
          <p class="note note--bad" role="status">{{ r.error }} <button class="button button--quiet" type="button" (click)="reload.set(reload() + 1)">Try again</button></p>
        } @else if (rows().length) {
          <table class="table">
            <thead>
              <tr><th>Author</th><th>Kind</th><th>Rating</th><th>What they wrote</th><th>Received</th><th>State</th><th>Screening</th></tr>
            </thead>
            <tbody>
              @for (f of rows(); track f.content.id) {
                <tr>
                  <td>
                    {{ f.content.authorName }}
                    @if (f.authorEmail) { <br /><small class="note">{{ f.authorEmail }}</small> }
                    @if (f.content.authorContext) { <br /><small class="note">{{ f.content.authorContext }}</small> }
                  </td>
                  <td>{{ label(f.content.kind) }}</td>
                  <td>{{ f.content.rating != null ? f.content.rating + '/5' : '—' }}</td>
                  <td class="excerpt">
                    <a [routerLink]="['/admin/feedback', f.content.id]">{{ excerpt(f.content.body) }}</a>
                    @if (f.workTitle) { <br /><small class="note">About {{ f.workTitle }}</small> }
                  </td>
                  <td>{{ f.content.submittedAt | date: 'd MMM yyyy' }}</td>
                  <td>
                    <span class="state" [class.state--published]="f.status === 'Published'">{{ f.withdrawn ? 'Withdrawn' : f.status }}</span>
                    @if (f.publishedAt) { <br /><small class="note">Published {{ f.publishedAt | date: 'd MMM yyyy' }}</small> }
                    @else if (f.moderatedAt) { <br /><small class="note">Decided {{ f.moderatedAt | date: 'd MMM yyyy' }}</small> }
                    @if (f.source !== 'Visitor') { <br /><small class="note">{{ f.source }}</small> }
                  </td>
                  <td>
                    @if (f.screening) { {{ f.screening }} @if (f.screeningNote) { <br /><small class="note">{{ f.screeningNote }}</small> } }
                    @else { <span class="note">—</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else if (kind()) {
          <p class="empty">Nothing of that kind{{ status() ? ', ' + status().toLowerCase() : '' }}.</p>
        } @else {
          <p class="empty">{{ status() ? 'Nothing ' + status().toLowerCase() + '.' : 'No feedback yet. When a visitor writes, it lands here.' }}</p>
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

      <folio-admin-feedback-author-rights />
    </div>
  `,
  styles: `
    .policy { display: grid; gap: var(--folio-space-1); }
    .policy em { font-style: normal; color: var(--folio-text-muted); }
    .filter { inline-size: 14rem; }
    .excerpt { max-inline-size: 28rem; }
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

  /** The moderation queue by default; a link may name another state with `?status=`. */
  readonly status = signal(this.initialStatus());
  readonly kind = signal('');
  readonly page = signal(1);
  readonly reload = signal(0);

  readonly result = toSignal(
    toObservable(computed(() => ({ id: this.session.portfolio()?.id, status: this.status(), kind: this.kind(), page: this.page(), n: this.reload() }))).pipe(
      switchMap(({ id, status, kind, page }) => id
        ? this.api.list(id, status || null, page, 20, kind || null).pipe(
            map((p): Loaded => ({ page: p, error: null })),
            catchError((e: ApiProblem) => of<Loaded>({ page: null, error: e.detail || e.title })))
        : of(null))
    ),
    { initialValue: null }
  );

  readonly rows = computed<FeedbackAdmin[]>(() => this.result()?.page?.items ?? []);

  readonly statusLabel = computed(() => (this.status() ? this.status().toLowerCase() : 'in all'));

  readonly policy = signal<FeedbackPolicy | null>(null);
  private readonly savedPolicy = signal<FeedbackPolicy | null>(null);
  readonly policyBusy = signal(false);
  readonly policyNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly policyDirty = computed(() => JSON.stringify(this.policy()) !== JSON.stringify(this.savedPolicy()));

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
  }

  private async loadPolicy(id: string): Promise<void> {
    try {
      const admin = await firstValueFrom(this.admin.portfolio(id));
      this.policy.set({ ...admin.feedbackPolicy });
      this.savedPolicy.set({ ...admin.feedbackPolicy });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.policyNote.set({ text: p.detail || p.title || 'The rules could not be read.', bad: true });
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
      this.policyNote.set({ text: 'The rules are saved.', bad: false });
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
}
