import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { AudienceApi, FeedbackAdmin, FeedbackPolicy, FeedbackStatus } from './audience-api';
import { FeedbackActions } from './feedback-actions';
import { RemoteState, remote } from './remote';
import { WorkNames } from './work-names';

const STATUSES: FeedbackStatus[] = ['Pending', 'Published', 'Rejected'];

/**
 * The moderation queue. Three tabs for the three statuses, the pending one first because it
 * is the one with work in it. Each row says who wrote, what kind of thing it is, which piece it
 * is about, where it came from and what the model made of it; the actions sit on the row and
 * the API's refusal beside them. The policy that decides where new feedback lands is at the
 * foot, with the ways to bring in a testimonial from elsewhere and to answer an author's data
 * request.
 */
@Component({
  selector: 'folio-admin-feedback-list',
  imports: [RouterLink, DatePipe, FeedbackActions, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Feedback</h1>
          <p class="screen__lead">What visitors wrote, what the assistant passed on, and what was brought in. Nothing reaches the site until it is approved.</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/feedback/authors">Authors</a>
          <a class="button" routerLink="/admin/feedback/import">Import a testimonial</a>
        </div>
      </header>

      <nav class="tabs" aria-label="Status">
        @for (s of statuses; track s) {
          <a class="tabs__tab" [class.tabs__tab--on]="status() === s" [routerLink]="[]" [queryParams]="{ status: s }" [attr.aria-current]="status() === s ? 'page' : null">{{ s }}</a>
        }
      </nav>

      @let r = page.value();
      @switch (r.state) {
        @case ('ready') {
          @if (r.value.items.length) {
            <table class="table">
              <thead>
                <tr><th>Author</th><th>Kind</th><th>About</th><th>From</th><th>Screening</th><th>Submitted</th><th></th></tr>
              </thead>
              <tbody>
                @for (f of r.value.items; track f.content.id) {
                  <tr>
                    <td>
                      <a [routerLink]="['/admin/feedback', f.content.id]">{{ f.content.authorName }}</a>
                      @if (f.content.authorContext) { <br /><small class="note">{{ f.content.authorContext }}</small> }
                      @if (f.authorEmail) { <br /><small class="note">{{ f.authorEmail }}</small> }
                    </td>
                    <td>
                      {{ f.content.kind }}
                      @if (f.content.rating != null) { <br /><small class="note">{{ f.content.rating }} of 5</small> }
                      <br /><small class="note">{{ f.source }}</small>
                    </td>
                    <td>{{ names.title(f.content.workItemId) || (f.content.workItemId ? 'A piece no longer listed' : 'The site') }}</td>
                    <td>
                      <span>{{ f.country || '—' }}</span>
                      @if (f.referrerHost) { <br /><small class="note">via {{ f.referrerHost }}</small> }
                      @if (f.page) { <br /><small class="note">on {{ f.page }}</small> }
                    </td>
                    <td>
                      @if (f.screening) {
                        <span class="state" [class.state--published]="f.screening === 'Published'">{{ f.screening }}</span>
                        @if (f.screeningNote) { <br /><small class="note">{{ f.screeningNote }}</small> }
                      } @else { <span class="note">not screened</span> }
                      @if (f.rejectionReason) { <br /><small class="note note--bad">{{ f.rejectionReason }}</small> }
                      @if (f.content.reply) { <br /><small class="note note--ok">replied</small> }
                    </td>
                    <td>
                      {{ f.content.submittedAt | date: 'd MMM yyyy' }}
                      @if (!f.consentedAt) { <br /><small class="note note--bad">no consent</small> }
                    </td>
                    <td class="cell-actions">
                      <folio-feedback-actions [item]="f" (changed)="page.reload()" (deleted)="page.reload()" />
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            @if (r.value.totalPages > 1) {
              <div class="actions">
                <button class="button button--quiet" type="button" (click)="go(-1)" [disabled]="!r.value.hasPrevious">Previous</button>
                <span class="note">Page {{ r.value.pageNumber }} of {{ r.value.totalPages }}</span>
                <button class="button button--quiet" type="button" (click)="go(1)" [disabled]="!r.value.hasNext">Next</button>
              </div>
            }
          } @else {
            <p class="empty">Nothing {{ status() === 'Pending' ? 'waiting' : status().toLowerCase() }}.</p>
          }
        }
        @case ('error') { <folio-remote-state [problem]="r.problem" (retry)="page.reload()" /> }
        @default { <folio-remote-state /> }
      }

      <section class="panel">
        <h2 class="panel__title">Policy</h2>
        <p class="note">Where new feedback lands and who may send it. Published straight away means no queue; the rest wait here.</p>
        @let pr = policyRemote.value();
        @switch (pr.state) {
          @case ('ready') {
            <form class="policy" (submit)="$event.preventDefault(); savePolicy()">
              <label class="check"><input type="checkbox" [checked]="policy().acceptsFeedback" (change)="setPolicy('acceptsFeedback', $event)" /> Accept feedback from the site</label>
              <label class="check"><input type="checkbox" [checked]="policy().requiresApproval" (change)="setPolicy('requiresApproval', $event)" /> Hold it here until approved</label>
              <label class="check"><input type="checkbox" [checked]="policy().allowsAnonymous" (change)="setPolicy('allowsAnonymous', $event)" /> Allow anonymous authors</label>
              <label class="check"><input type="checkbox" [checked]="policy().requiresRating" (change)="setPolicy('requiresRating', $event)" /> Require a rating</label>
              <div class="actions">
                <button class="button" type="submit" [disabled]="policyBusy()">Save policy</button>
                @if (policyNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
              </div>
            </form>
          }
          @case ('error') { <folio-remote-state [problem]="pr.problem" (retry)="policyRemote.reload()" /> }
          @default { <folio-remote-state /> }
        }
      </section>
    </div>
  `,
  styles: `
    .tabs { display: flex; gap: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .tabs__tab { display: inline-flex; align-items: center; min-block-size: 44px; padding: 0 var(--folio-space-3); text-decoration: none; color: var(--folio-text-muted); border-block-end: 2px solid transparent; margin-block-end: -1px; }
    .tabs__tab:hover { color: var(--folio-text); }
    .tabs__tab--on { color: var(--folio-text); border-block-end-color: var(--folio-text); font-weight: 500; }
    .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    .table td { vertical-align: top; }
    .cell-actions { min-inline-size: 16rem; }
    .policy { display: grid; gap: var(--folio-space-2); }
    .check { min-block-size: 44px; }
  `
})
export class FeedbackList {
  private readonly api = inject(AudienceApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly names = inject(WorkNames);

  readonly statuses = STATUSES;
  private readonly query = toSignal(this.route.queryParamMap.pipe(map(q => ({ status: q.get('status'), page: Number(q.get('page') ?? 1) || 1 }))), { initialValue: { status: null as string | null, page: 1 } });
  readonly status = computed<FeedbackStatus>(() => (STATUSES as string[]).includes(this.query().status ?? '') ? (this.query().status as FeedbackStatus) : 'Pending');
  readonly pageNumber = computed(() => this.query().page);

  readonly page = remote(
    () => ({ id: this.session.portfolio()?.id, status: this.status(), page: this.pageNumber() }),
    ({ id, status, page }) => (id ? this.api.feedback(id, status, page) : null)
  );

  readonly policyRemote = remote(() => this.session.portfolio()?.id, id => (id ? this.admin.portfolio(id).pipe(map(p => p.feedbackPolicy)) : null));
  readonly policy = signal<FeedbackPolicy>({ acceptsFeedback: true, requiresApproval: true, allowsAnonymous: false, requiresRating: false });
  readonly policyBusy = signal(false);
  readonly policyNote = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    // The form starts from what the server has, each time it is read.
    effect(() => { const v = this.policyRemote.value(); if (v.state === 'ready' && v.value) this.policy.set(v.value); });
  }

  go(delta: number): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { page: this.pageNumber() + delta }, queryParamsHandling: 'merge' });
  }

  setPolicy(key: keyof FeedbackPolicy, e: Event): void {
    const on = (e.target as HTMLInputElement).checked;
    this.policy.update(p => ({ ...p, [key]: on }));
  }

  async savePolicy(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    this.policyBusy.set(true); this.policyNote.set(null);
    try {
      await firstValueFrom(this.api.updateFeedbackPolicy(id, this.policy()));
      this.policyNote.set({ text: 'Saved.', bad: false });
    } catch (e) {
      const p = e as ApiProblem;
      this.policyNote.set({ text: p.detail || p.title, bad: true });
    } finally { this.policyBusy.set(false); }
  }
}
