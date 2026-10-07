import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Observable, firstValueFrom } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { Page, WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { whileWatched } from '../audience/live';
import { kindLabel } from '../feedback/feedback-api';
import { count } from '../shared/plural';
import { insightLink } from '../studio/insights';
import { ConversationSummary, CopilotInsights, StudioApi } from '../studio/studio-api';

type Schemas = components['schemas'];
type VisitSummary = Schemas['VisitSummaryDto'];
type ShareLink = Schemas['ShareLinkDto'];
type Feedback = Schemas['FeedbackAdminDto'];
type Part = 'visits' | 'feedback' | 'links' | 'work' | 'chats' | 'insights';

/**
 * Where the owner lands: what needs them, and what happened since they last looked.
 *
 * Each answer is from the API and a link to the screen that acts on it: the visits of the last
 * thirty days with their shape by day, the messages and testimonials waiting for a decision,
 * the assistant conversations waiting for the owner's yes or no, the links that were opened and
 * when, the pieces still in draft, and what the copilot thinks is worth a look. Nothing here is
 * edited - it is a front page for the workroom, not a second copy of its screens. A part whose
 * call fails says so and the rest still stand; the page reads itself again every minute while
 * it is in view and when the owner comes back to the tab.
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

      @if (anyFailed()) {
        <p class="note note--bad" role="alert">Part of this page could not be read. <button class="button button--quiet" type="button" (click)="refresh()">Try again</button></p>
      }

      <div class="tiles">
        <a class="tile" routerLink="/admin/visits">
          <span class="tile__label">Visits</span>
          <span class="tile__value">@if (visits(); as v) { {{ v.visits | number }} } @else { – }</span>
          <span class="tile__note">@if (visits(); as v) { {{ sessions(v.uniqueSessions) }} · {{ dwell() }} } @else if (failed().visits) { could not be read } @else { reading… }</span>
        </a>
        <a class="tile" routerLink="/admin/feedback" [queryParams]="{ status: 'Pending' }">
          <span class="tile__label">Waiting for you</span>
          <span class="tile__value" [class.tile__value--hot]="(pending()?.totalCount ?? 0) > 0">{{ pending()?.totalCount ?? '–' }}</span>
          <span class="tile__note">{{ failed().feedback ? 'could not be read' : 'messages and testimonials waiting' }}</span>
        </a>
        <a class="tile" routerLink="/admin/studio/assistant" [queryParams]="{ show: 'waiting' }">
          <span class="tile__label">Conversations waiting</span>
          <span class="tile__value" [class.tile__value--hot]="waitingChats() > 0">{{ chats() ? waitingChats() : '–' }}</span>
          <span class="tile__note">{{ failed().chats ? 'could not be read' : 'your copilot asks for a yes or no' }}</span>
        </a>
        <a class="tile" routerLink="/admin/share-links">
          <span class="tile__label">Share links opened</span>
          <span class="tile__value">@if (links()) { {{ opened() | number }} } @else { – }</span>
          <span class="tile__note">{{ failed().links ? 'could not be read' : activeLinks() + ' active of ' + (links()?.length ?? 0) }}</span>
        </a>
        <a class="tile" routerLink="/admin/work" [queryParams]="{ state: 'Draft' }">
          <span class="tile__label">Drafts</span>
          <span class="tile__value">{{ drafts()?.totalCount ?? '–' }}</span>
          <span class="tile__note">{{ failed().work ? 'could not be read' : 'of ' + pieces(work()?.totalCount) }}</span>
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
          <h2 class="panel__title">Waiting for a decision</h2>
          @for (f of (pending()?.items ?? []).slice(0, 5); track f.content.id) {
            <a class="line" [routerLink]="['/admin/feedback', f.content.id]">
              <span class="line__main">{{ f.content.authorName || 'Someone' }}<span class="line__muted"> · {{ kind(f.content.kind) }}</span></span>
              <span class="line__muted">{{ f.content.submittedAt | date: 'd MMM' }}</span>
            </a>
          } @empty {
            <p class="empty">{{ failed().feedback ? 'The inbox could not be read.' : pending() ? 'Nothing waiting.' : 'Reading…' }}</p>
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
            <p class="empty">{{ failed().links ? 'The links could not be read.' : links() ? 'No link has been opened yet.' : 'Reading…' }}</p>
          }
        </section>
      </div>

      <section class="panel">
        <h2 class="panel__title">Worth a look</h2>
        @for (x of insights()?.insights ?? []; track $index) {
          @if (link(x.path); as l) {
            @if (l.inApp) {
              <a class="line" [routerLink]="l.path" [queryParams]="l.query">
                <span class="line__main line__main--wrap">{{ x.text }}</span><span class="line__muted">{{ l.label }}</span>
              </a>
            } @else {
              <a class="line" [href]="l.path" target="_blank" rel="noopener">
                <span class="line__main line__main--wrap">{{ x.text }}</span><span class="line__muted">{{ l.label }}</span>
              </a>
            }
          } @else {
            <p class="line"><span class="line__main line__main--wrap">{{ x.text }}</span></p>
          }
        } @empty {
          <p class="empty">{{ failed().insights ? 'The copilot could not be asked.' : insights() ? 'Nothing stands out in the last two weeks.' : 'Reading…' }}</p>
        }
      </section>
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
    .line { display: flex; justify-content: space-between; gap: var(--folio-space-3); padding-block: var(--folio-space-2); margin: 0; border-block-end: 1px solid var(--folio-border); text-decoration: none; color: var(--folio-text); font-size: var(--folio-step--1); }
    .line:last-child { border-block-end: 0; }
    .line:hover .line__main { text-decoration: underline; }
    .line__main { font-weight: 500; min-inline-size: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .line__main--wrap { white-space: normal; font-weight: 400; }
    .line__muted { color: var(--folio-text-muted); font-weight: 400; white-space: nowrap; }
  `
})
export class AdminOverview {
  readonly session = inject(AdminSession);
  private readonly api = inject(AdminApi);
  private readonly studio = inject(StudioApi);
  private readonly http = inject(HttpClient);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1`;

  readonly kind = kindLabel;
  readonly link = insightLink;

  readonly visits = signal<VisitSummary | null>(null);
  readonly pending = signal<Page<Feedback> | null>(null);
  readonly links = signal<ShareLink[] | null>(null);
  readonly work = signal<Page<WorkItemSummary> | null>(null);
  readonly drafts = signal<Page<WorkItemSummary> | null>(null);
  readonly chats = signal<ConversationSummary[] | null>(null);
  readonly insights = signal<CopilotInsights | null>(null);
  readonly failed = signal<Record<Part, boolean>>({ visits: false, feedback: false, links: false, work: false, chats: false, insights: false });

  readonly anyFailed = computed(() => Object.values(this.failed()).some(Boolean));
  /** Only the copilot's questions wait on the owner; a visitor's proposal waits on the visitor. */
  readonly waitingChats = computed(() => (this.chats() ?? []).filter(c => c.hasPending && c.face === 'Owner').length);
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
    return ms ? `${Math.round(ms / 1000)} s on average` : 'no time recorded yet';
  });

  constructor() {
    void this.load();
    whileWatched(() => void this.load());
  }

  refresh(): void { void this.load(); }

  /** A day's height as a share of the busiest day's. */
  share(visits: number): number { return this.peak() ? visits / this.peak() : 0; }

  sessions(n: number): string { return count(n, 'session'); }
  pieces(n: number | undefined): string { return count(n, 'piece'); }

  /**
   * Every part at once. Each keeps what it last showed until its new answer arrives, so a
   * refresh never blanks the page, and a part that failed before is cleared when it answers.
   */
  private async load(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const part = <T>(k: Part, call: Observable<T>, into: (v: T) => void) =>
      firstValueFrom(call).then(
        v => { into(v); this.failed.update(f => ({ ...f, [k]: false })); },
        () => this.failed.update(f => ({ ...f, [k]: true })));
    await Promise.all([
      part('visits', this.http.get<VisitSummary>(`${this.base}/portfolios/${id}/visits/summary`, { params: new HttpParams().set('days', 30) }), v => this.visits.set(v)),
      part('feedback', this.http.get<Page<Feedback>>(`${this.base}/portfolios/${id}/feedback`, { params: new HttpParams().set('status', 'Pending').set('size', 5) }), v => this.pending.set(v)),
      part('links', this.http.get<ShareLink[]>(`${this.base}/portfolios/${id}/share-links`), v => this.links.set(v)),
      part('work', this.api.work(id, 1, 1), v => this.work.set(v)),
      // Counted on the server by state, so archived pieces are not drafts and no page limit hides one.
      part('work', this.api.work(id, 1, 1, { state: 'Draft' }), v => this.drafts.set(v)),
      part('chats', this.studio.conversations(id, 200), v => this.chats.set(v)),
      part('insights', this.studio.insights(id, null), v => this.insights.set(v))
    ]);
  }
}
