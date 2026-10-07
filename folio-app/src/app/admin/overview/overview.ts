import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { catchError, firstValueFrom, of } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { Page, WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';

type Schemas = components['schemas'];
type VisitSummary = Schemas['VisitSummaryDto'];
type ShareLink = Schemas['ShareLinkDto'];
type Feedback = Schemas['FeedbackAdminDto'];

/**
 * Where the owner lands: what needs them, and what happened since they last looked.
 *
 * Four answers, each from the API and each a link to the screen that acts on it: the visits of
 * the last thirty days with their shape by day, the notes waiting for a yes or no, the links
 * that were opened and when, and the pieces still in draft. Nothing here is edited - it is a
 * front page for the workroom, not a second copy of its screens. A part whose call fails says
 * so and the rest still stand.
 */
@Component({
  selector: 'folio-admin-overview',
  imports: [RouterLink, DatePipe, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Overview</h1>
          <p class="screen__lead">What needs you, and what happened in the last thirty days.</p>
        </div>
        @if (session.portfolio(); as p) {
          <a class="button button--quiet" [href]="'/'" target="_blank" rel="noopener">Open the site</a>
        }
      </header>

      <div class="tiles">
        <a class="tile" routerLink="/admin/visits">
          <span class="tile__label">Visits</span>
          <span class="tile__value">@if (visits(); as v) { {{ v.visits | number }} } @else { – }</span>
          <span class="tile__note">{{ (visits()?.uniqueSessions ?? 0) | number }} sessions · {{ dwell() }}</span>
        </a>
        <a class="tile" routerLink="/admin/feedback" [queryParams]="{ status: 'Pending' }">
          <span class="tile__label">Waiting for you</span>
          <span class="tile__value" [class.tile__value--hot]="(pending()?.totalCount ?? 0) > 0">{{ pending()?.totalCount ?? '–' }}</span>
          <span class="tile__note">notes to approve or reject</span>
        </a>
        <a class="tile" routerLink="/admin/share-links">
          <span class="tile__label">Share links opened</span>
          <span class="tile__value">{{ opened() | number }}</span>
          <span class="tile__note">{{ activeLinks() }} active of {{ links()?.length ?? 0 }}</span>
        </a>
        <a class="tile" routerLink="/admin/work">
          <span class="tile__label">Drafts</span>
          <span class="tile__value">{{ drafts().length }}</span>
          <span class="tile__note">of {{ work()?.totalCount ?? 0 }} pieces</span>
        </a>
      </div>

      @if (visits(); as v) {
          <section class="panel">
            <div class="chart__head">
              <h2 class="panel__title">The last {{ v.days }} days</h2>
              <p class="note">{{ v.visits | number }} visits · peak {{ peak() | number }} a day@if (v.cvDownloads) { · {{ v.cvDownloads }} CV {{ v.cvDownloads === 1 ? 'download' : 'downloads' }}}</p>
            </div>
            <!-- One bar per calendar day, zeros included: the API sends only the days that had a
                 visit, and drawn as they came a single busy day filled the whole width. -->
            <div class="chart" role="img" [attr.aria-label]="v.visits + ' visits over ' + v.days + ' days'">
              @for (d of calendar(); track d.date) {
                <span class="chart__day" [class.chart__day--zero]="!d.visits" [style.--h]="share(d.visits)"
                      [attr.title]="(d.date | date: 'd MMM') + ': ' + d.visits + (d.visits === 1 ? ' visit' : ' visits')"></span>
              }
            </div>
            <div class="chart__axis"><span>{{ v.from | date: 'd MMM' }}</span><span>{{ v.to | date: 'd MMM' }}</span></div>
            @if (!v.visits) { <p class="empty">No visits in this window yet.</p> }
            <div class="row row--3">
              <div><p class="field__label">Pages</p>@for (e of v.topPages.slice(0, 5); track e.key) { <p class="note">{{ e.key }} · {{ e.count }}</p> } @empty { <p class="empty">None yet.</p> }</div>
              <div><p class="field__label">From</p>@for (e of v.topReferrers.slice(0, 5); track e.key) { <p class="note">{{ e.key }} · {{ e.count }}</p> } @empty { <p class="empty">None yet.</p> }</div>
              <div><p class="field__label">Countries</p>@for (e of v.countries.slice(0, 5); track e.key) { <p class="note">{{ e.key }} · {{ e.count }}</p> } @empty { <p class="empty">None yet.</p> }</div>
            </div>
          </section>
      } @else if (failed().visits) {
        <p class="note note--bad">The visits could not be read.</p>
      }

      <div class="row row--2">
        <section class="panel">
          <h2 class="panel__title">Notes waiting</h2>
          @for (f of (pending()?.items ?? []).slice(0, 5); track f.content.id) {
            <a class="line" [routerLink]="['/admin/feedback', f.content.id]">
              <span class="line__main">{{ f.content.authorName || 'Someone' }}<span class="line__muted"> · {{ f.content.kind }}</span></span>
              <span class="line__muted">{{ f.content.submittedAt | date: 'd MMM' }}</span>
            </a>
          } @empty {
            <p class="empty">{{ failed().feedback ? 'The inbox could not be read.' : 'Nothing waiting.' }}</p>
          }
        </section>

        <section class="panel">
          <h2 class="panel__title">Links lately opened</h2>
          @for (l of recentLinks(); track l.id) {
            <a class="line" [routerLink]="['/admin/share-links', l.id]">
              <span class="line__main">{{ l.label }}<span class="line__muted"> · {{ l.viewCount }} {{ l.viewCount === 1 ? 'view' : 'views' }}</span></span>
              <span class="line__muted">{{ l.lastViewedAt | date: 'd MMM, HH:mm' }}</span>
            </a>
          } @empty {
            <p class="empty">{{ failed().links ? 'The links could not be read.' : 'No link has been opened yet.' }}</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    .tiles { display: grid; gap: var(--folio-space-2); grid-template-columns: repeat(auto-fill, minmax(min(13rem, 100%), 1fr)); }
    .tile { display: grid; gap: 2px; padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); text-decoration: none; color: var(--folio-text); transition: border-color var(--folio-duration-small) var(--folio-ease); }
    .tile:hover { border-color: var(--folio-text); }
    .tile__label { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .tile__value { font-family: var(--folio-font-display); font-size: var(--folio-step-3); font-weight: 600; line-height: 1.1; font-variant-numeric: tabular-nums; }
    .tile__value--hot { color: var(--folio-accent); }
    .tile__note { font-size: 12px; color: var(--folio-text-muted); }
    .chart__head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: var(--folio-space-2); }
    .chart { display: flex; align-items: flex-end; gap: 3px; block-size: 96px; padding-block-end: 1px; border-block-end: 1px solid var(--folio-border); }
    .chart__day {
      flex: 1 1 0; min-inline-size: 2px;
      block-size: calc(var(--h) * 100%);
      min-block-size: 3px;
      border-radius: 3px 3px 0 0;
      background: color-mix(in oklab, var(--folio-text) 72%, transparent);
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .chart__day:hover { background: var(--folio-accent); }
    .chart__day--zero { background: color-mix(in oklab, var(--folio-text) 12%, transparent); }
    .chart__axis { display: flex; justify-content: space-between; font-size: 12px; color: var(--folio-text-muted); margin-block-start: calc(-1 * var(--folio-space-2)); }
    .line { display: flex; justify-content: space-between; gap: var(--folio-space-3); padding-block: var(--folio-space-2); border-block-end: 1px solid var(--folio-border); text-decoration: none; color: var(--folio-text); font-size: var(--folio-step--1); }
    .line:last-child { border-block-end: 0; }
    .line:hover .line__main { text-decoration: underline; }
    .line__main { font-weight: 500; min-inline-size: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .line__muted { color: var(--folio-text-muted); font-weight: 400; white-space: nowrap; }
  `
})
export class AdminOverview {
  readonly session = inject(AdminSession);
  private readonly api = inject(AdminApi);
  private readonly http = inject(HttpClient);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1`;

  readonly visits = signal<VisitSummary | null>(null);
  readonly pending = signal<Page<Feedback> | null>(null);
  readonly links = signal<ShareLink[] | null>(null);
  readonly work = signal<Page<WorkItemSummary> | null>(null);
  readonly failed = signal({ visits: false, feedback: false, links: false });

  readonly drafts = computed(() => (this.work()?.items ?? []).filter(w => w.state !== 'Published'));
  readonly opened = computed(() => (this.links() ?? []).reduce((n, l) => n + l.viewCount, 0));
  readonly activeLinks = computed(() => (this.links() ?? []).filter(l => l.isActive).length);
  readonly recentLinks = computed(() =>
    (this.links() ?? []).filter(l => l.lastViewedAt).sort((a, b) => (b.lastViewedAt ?? '').localeCompare(a.lastViewedAt ?? '')).slice(0, 5));
  /** Every day of the window, oldest first, a day without a row counted as nought. */
  readonly calendar = computed(() => {
    const v = this.visits();
    if (!v) return [];
    const byDate = new Map(v.series.map(d => [d.date, d.visits]));
    const out: { date: string; visits: number }[] = [];
    const day = new Date(v.from + 'T00:00:00Z');
    const end = new Date(v.to + 'T00:00:00Z');
    while (day <= end && out.length < 400) {
      const key = day.toISOString().slice(0, 10);
      out.push({ date: key, visits: byDate.get(key) ?? 0 });
      day.setUTCDate(day.getUTCDate() + 1);
    }
    return out;
  });
  readonly peak = computed(() => Math.max(0, ...this.calendar().map(d => d.visits)));
  readonly dwell = computed(() => {
    const ms = this.visits()?.avgDwellMs ?? 0;
    return ms ? `${Math.round(ms / 1000)} s on average` : 'no dwell yet';
  });

  constructor() { void this.load(); }

  /** A day's height as a share of the busiest day's. */
  share(visits: number): number { return this.peak() ? visits / this.peak() : 0; }

  private async load(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const fail = (k: 'visits' | 'feedback' | 'links') => { this.failed.update(f => ({ ...f, [k]: true })); return of(null); };
    const [visits, pending, links, work] = await Promise.all([
      firstValueFrom(this.http.get<VisitSummary>(`${this.base}/portfolios/${id}/visits/summary`, { params: new HttpParams().set('days', 30) }).pipe(catchError(() => fail('visits')))),
      firstValueFrom(this.http.get<Page<Feedback>>(`${this.base}/portfolios/${id}/feedback`, { params: new HttpParams().set('status', 'Pending').set('size', 5) }).pipe(catchError(() => fail('feedback')))),
      firstValueFrom(this.http.get<ShareLink[]>(`${this.base}/portfolios/${id}/share-links`).pipe(catchError(() => fail('links')))),
      firstValueFrom(this.api.work(id).pipe(catchError(() => of(null))))
    ]);
    this.visits.set(visits);
    this.pending.set(pending);
    this.links.set(links);
    this.work.set(work);
  }
}
