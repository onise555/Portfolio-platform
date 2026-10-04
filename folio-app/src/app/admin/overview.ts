import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Observable, catchError, forkJoin, map, of, switchMap } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { AdminApi, CopilotInsights, VisitSummary } from './admin-api';
import { AdminSession } from './admin-session';

type Overview = {
  insights: CopilotInsights | null;
  visits: VisitSummary | null;
  pending: number | null;
  pieces: { total: number; published: number } | null;
  problem: ApiProblem | null;
};

/**
 * The first screen after signing in: the week in one sentence, the numbers that changed, what
 * is waiting, and what the copilot thinks is worth a look. Four reads in parallel; a read that
 * fails leaves its tile empty rather than emptying the page.
 */
@Component({
  selector: 'folio-admin-overview',
  imports: [RouterLink, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Overview</h1>
          @if (data()?.insights?.digest; as d) {
            <p class="screen__lead">{{ d.sentence }}</p>
          } @else if (!data()) {
            <p class="screen__lead">Reading the week…</p>
          } @else {
            <p class="screen__lead">The week in numbers appears once the first visits are recorded.</p>
          }
        </div>
      </header>

      <div class="tiles">
        <a class="tile" routerLink="/admin/visitors">
          <span class="tile__label">Visits, 7 days</span>
          <span class="tile__value">{{ data()?.visits?.visits ?? '—' }}</span>
          <span class="tile__note">{{ data()?.visits?.uniqueSessions ?? 0 }} sessions · {{ data()?.visits?.cvDownloads ?? 0 }} CV downloads</span>
        </a>
        <a class="tile" routerLink="/admin/feedback">
          <span class="tile__label">Waiting for you</span>
          <span class="tile__value">{{ data()?.pending ?? '—' }}</span>
          <span class="tile__note">feedback in the moderation queue</span>
        </a>
        <a class="tile" routerLink="/admin/work">
          <span class="tile__label">Pieces</span>
          <span class="tile__value">{{ data()?.pieces?.published ?? '—' }}</span>
          <span class="tile__note">published of {{ data()?.pieces?.total ?? 0 }}</span>
        </a>
        <a class="tile" routerLink="/admin/visitors">
          <span class="tile__label">Average read</span>
          <span class="tile__value">{{ minutes() | number: '1.0-1' }} min</span>
          <span class="tile__note">dwell per session, 7 days</span>
        </a>
      </div>

      @if (data()?.insights?.insights; as items) {
        @if (items.length) {
          <section class="panel">
            <h2 class="panel__title">Worth a look</h2>
            <ul class="insights">
              @for (i of items; track i.text) {
                <li class="insight">
                  <span class="insight__kind">{{ kind(i.kind) }}</span>
                  <span>{{ i.text }}</span>
                  @if (i.path; as p) {
                    @if (p.startsWith('/admin')) { <a [routerLink]="p">Open</a> } @else { <a [href]="p" target="_blank" rel="noopener">Open</a> }
                  }
                </li>
              }
            </ul>
          </section>
        }
      }

      @if (data()?.visits?.series; as days) {
        @if (days.length) {
          <section class="panel">
            <h2 class="panel__title">Visits by day</h2>
            <svg class="chart" [attr.viewBox]="'0 0 ' + days.length * 24 + ' 64'" role="img" aria-label="Visits per day over the last seven days">
              @for (d of days; track d.date; let i = $index) {
                <rect class="chart__bar" [attr.x]="i * 24 + 4" [attr.y]="64 - bar(d.visits, days)" width="16" [attr.height]="bar(d.visits, days)">
                  <title>{{ d.date }}: {{ d.visits }} visits</title>
                </rect>
              }
            </svg>
          </section>
        }
      }

      @if (data()?.problem; as p) {
        <p class="note note--bad">{{ p.detail || p.title }}</p>
      }

      <nav class="quick" aria-label="Shortcuts">
        <a class="button button--quiet" routerLink="/admin/work/new">New piece</a>
        <a class="button button--quiet" routerLink="/admin/share-links">Make a share link</a>
        <a class="button button--quiet" routerLink="/admin/copilot">Ask the copilot</a>
        <a class="button button--quiet" routerLink="/admin/imports">Import a CV or a repository</a>
      </nav>
    </div>
  `,
  styles: `
    .tiles { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fit, minmax(11rem, 1fr)); }
    .tile { display: grid; gap: var(--folio-space-1); padding: var(--folio-space-4); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); text-decoration: none; color: inherit; min-block-size: 44px; }
    .tile:hover { border-color: var(--folio-text); }
    .tile:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .tile__label { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .tile__value { font-family: var(--folio-font-display); font-size: var(--folio-step-3); font-weight: 600; line-height: 1.1; }
    .tile__note { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .insights { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-2); }
    .insight { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: baseline; }
    .insight__kind { font-size: var(--folio-step--1); color: var(--folio-text-muted); min-inline-size: 6rem; }
    .chart { inline-size: 100%; max-inline-size: 28rem; block-size: 64px; display: block; }
    .chart__bar { fill: var(--folio-text); opacity: 0.8; }
    .quick { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
  `
})
export class AdminOverview {
  private readonly api = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly data = toSignal(
    toObservable(computed(() => this.session.portfolio()?.id)).pipe(
      switchMap(id => {
        if (!id) return of(null);
        const quiet = <T>(o: Observable<T>): Observable<T | null> => o.pipe(catchError(() => of(null)));
        return forkJoin({
          insights: quiet(this.api.insights(id)),
          visits: quiet(this.api.visitSummary(id, 7)),
          pendingPage: quiet(this.api.feedback(id, 'Pending', 1, 1)),
          work: quiet(this.api.work(id, 1, 100))
        }).pipe(
          map((r): Overview => ({
            insights: r.insights,
            visits: r.visits,
            pending: r.pendingPage?.totalCount ?? null,
            pieces: r.work ? { total: r.work.totalCount, published: r.work.items.filter(w => w.state === 'Published').length } : null,
            problem: r.insights || r.visits || r.work ? null : { status: 0, title: 'The API did not answer; sign in again or check that it is running.', detail: null, code: 'network.unavailable' }
          }))
        );
      })
    ),
    { initialValue: null as Overview | null }
  );

  readonly minutes = computed(() => (this.data()?.visits?.avgDwellMs ?? 0) / 60000);

  bar(visits: number, days: { visits: number }[]): number {
    const max = Math.max(1, ...days.map(d => d.visits));
    return Math.max(2, Math.round((visits / max) * 60));
  }

  kind(k: string): string {
    return { anomaly: 'Jump', conversion: 'Conversion', queue: 'Queue', quiet: 'Quiet' }[k] ?? k;
  }
}
