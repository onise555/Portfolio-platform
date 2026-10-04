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
        @if (v.series.length) {
          <section class="panel">
            <h2 class="panel__title">The last {{ v.days }} days</h2>
            <svg class="spark" [attr.viewBox]="'0 0 ' + v.series.length * 10 + ' 40'" preserveAspectRatio="none" role="img" [attr.aria-label]="v.visits + ' visits over ' + v.days + ' days'">
              @for (d of v.series; track $index; let i = $index) {
                <rect [attr.x]="i * 10 + 1" [attr.width]="8" [attr.y]="40 - bar(d.visits)" [attr.height]="bar(d.visits)" rx="1" />
              }
            </svg>
            <div class="row row--3">
              <div><p class="field__label">Pages</p>@for (e of v.topPages.slice(0, 5); track e.key) { <p class="note">{{ e.key }} · {{ e.count }}</p> } @empty { <p class="empty">None yet.</p> }</div>
              <div><p class="field__label">From</p>@for (e of v.topReferrers.slice(0, 5); track e.key) { <p class="note">{{ e.key }} · {{ e.count }}</p> } @empty { <p class="empty">None yet.</p> }</div>
              <div><p class="field__label">Countries</p>@for (e of v.countries.slice(0, 5); track e.key) { <p class="note">{{ e.key }} · {{ e.count }}</p> } @empty { <p class="empty">None yet.</p> }</div>
            </div>
          </section>
        }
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
    .spark { inline-size: 100%; block-size: 64px; }
    .spark rect { fill: color-mix(in oklab, var(--folio-text) 70%, transparent); }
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
  private readonly peak = computed(() => Math.max(1, ...(this.visits()?.series ?? []).map(d => d.visits)));
  readonly dwell = computed(() => {
    const ms = this.visits()?.avgDwellMs ?? 0;
    return ms ? `${Math.round(ms / 1000)} s on average` : 'no dwell yet';
  });

  constructor() { void this.load(); }

  bar(visits: number): number { return Math.max(1, Math.round((visits / this.peak()) * 38)); }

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
