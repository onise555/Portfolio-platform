import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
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
  imports: [RouterLink, DatePipe, DecimalPipe, NgTemplateOutlet, Icon],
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
          <div class="actions">
            <a class="button button--quiet" [href]="'/'" target="_blank" rel="noopener">Open the site <folio-icon name="external" /></a>
          </div>
        }
      </header>

      @if (anyFailed()) {
        <p class="note note--bad" role="alert">Part of this page could not be read. <button class="button button--quiet button--small" type="button" (click)="refresh()">Try again</button></p>
      }

      @if (session.portfolioMissing()) {
        <!-- Nothing to count before there is a portfolio: the first steps, in order. -->
        <section class="panel first" aria-labelledby="first-title">
          <h2 class="panel__title" id="first-title">Your first steps</h2>
          <ol class="first__steps">
            <li><b>Create your portfolio</b><span>Its address and your name. Everything else hangs on it.</span>
              <a class="button button--small" routerLink="/admin/portfolio/new">Create it</a></li>
            <li><b>Say who you are</b><span>A headline, your About, a portrait, and the faces you show: "Backend engineer", "Filmmaker".</span></li>
            <li><b>Add your first piece of work</b><span>A title, a cover and its story; publish it when it reads well.</span></li>
            <li><b>Choose who hears about visits</b><span>Email, Telegram, SMS or this browser, for feedback, CV requests and the rest.</span></li>
          </ol>
        </section>
      } @else {
      <div class="tiles">
        <a class="tile" routerLink="/admin/visits">
          <span class="tile__label">Visits</span>
          @if (visits(); as v) { <span class="tile__value">{{ v.visits | number }}</span> } @else if (failed().visits) { <span class="tile__value">–</span> } @else { <span class="skeleton tile__skel"></span> }
          <span class="tile__note">@if (visits(); as v) { {{ sessions(v.uniqueSessions) }} · {{ dwell() }} } @else if (failed().visits) { could not be read } @else { &nbsp; }</span>
          <folio-icon class="tile__go" name="arrow" />
        </a>
        <a class="tile" routerLink="/admin/feedback" [queryParams]="{ status: 'Pending' }">
          <span class="tile__label">Waiting for you</span>
          @if (pending() || failed().feedback) {
            <span class="tile__value" [class.tile__value--hot]="(pending()?.totalCount ?? 0) > 0">{{ pending()?.totalCount ?? '–' }}</span>
          } @else { <span class="skeleton tile__skel"></span> }
          <span class="tile__note">{{ failed().feedback ? 'could not be read' : 'messages and testimonials waiting' }}</span>
          <folio-icon class="tile__go" name="arrow" />
        </a>
        <a class="tile" routerLink="/admin/studio/assistant" [queryParams]="{ show: 'waiting' }">
          <span class="tile__label">Conversations waiting</span>
          @if (chats() || failed().chats) {
            <span class="tile__value" [class.tile__value--hot]="waitingChats() > 0">{{ chats() ? waitingChats() : '–' }}</span>
          } @else { <span class="skeleton tile__skel"></span> }
          <span class="tile__note">{{ failed().chats ? 'could not be read' : 'your copilot asks for a yes or no' }}</span>
          <folio-icon class="tile__go" name="arrow" />
        </a>
        <a class="tile" routerLink="/admin/share-links">
          <span class="tile__label">Share links opened</span>
          @if (links()) { <span class="tile__value">{{ opened() | number }}</span> } @else if (failed().links) { <span class="tile__value">–</span> } @else { <span class="skeleton tile__skel"></span> }
          <span class="tile__note">{{ failed().links ? 'could not be read' : activeLinks() + ' active of ' + (links()?.length ?? 0) }}</span>
          <folio-icon class="tile__go" name="arrow" />
        </a>
        <a class="tile" routerLink="/admin/work" [queryParams]="{ state: 'Draft' }">
          <span class="tile__label">Drafts</span>
          @if (drafts() || failed().work) {
            <span class="tile__value">{{ drafts()?.totalCount ?? '–' }}</span>
          } @else { <span class="skeleton tile__skel"></span> }
          <span class="tile__note">{{ failed().work ? 'could not be read' : 'of ' + pieces(work()?.totalCount) }}</span>
          <folio-icon class="tile__go" name="arrow" />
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
          <div class="chart">
            <span class="chart__peak" aria-hidden="true">{{ peak() | number }}</span>
            <div class="chart__bars" role="img" [attr.aria-label]="v.visits + ' visits over ' + v.days + ' days'">
              @for (d of calendar(); track d.date) {
                <span class="chart__day" [class.chart__day--zero]="!d.visits" [style.--h]="share(d.visits)"
                      [attr.title]="(d.date | date: 'd MMM') + ': ' + d.visits + (d.visits === 1 ? ' visit' : ' visits')"></span>
              }
            </div>
          </div>
          <div class="chart__axis" aria-hidden="true">
            <span>{{ v.from | date: 'd MMM' }}</span>
            @if (middle(); as m) { <span>{{ m | date: 'd MMM' }}</span> }
            <span>{{ v.to | date: 'd MMM' }}</span>
          </div>
          @if (!v.visits) { <p class="empty">No visits in this window yet.</p> }
          <div class="row row--3 split">
            <div class="split__part">
              <h3 class="split__title">Pages</h3>
              <ul class="counts">@for (e of v.topPages.slice(0, 5); track e.key) { <li><span class="counts__key">{{ e.key }}</span><span class="counts__n">{{ e.count | number }}</span></li> } @empty { <li class="empty">None yet.</li> }</ul>
            </div>
            <div class="split__part">
              <h3 class="split__title">From</h3>
              <ul class="counts">@for (e of v.topReferrers.slice(0, 5); track e.key) { <li><span class="counts__key">{{ e.key }}</span><span class="counts__n">{{ e.count | number }}</span></li> } @empty { <li class="empty">None yet.</li> }</ul>
            </div>
            <div class="split__part">
              <h3 class="split__title">Countries</h3>
              <ul class="counts">@for (e of v.countries.slice(0, 5); track e.key) { <li><span class="counts__key">{{ e.key }}</span><span class="counts__n">{{ e.count | number }}</span></li> } @empty { <li class="empty">None yet.</li> }</ul>
            </div>
          </div>
        </section>
      } @else if (failed().visits) {
        <p class="note note--bad">The visits could not be read.</p>
      } @else {
        <section class="panel chart-skel" aria-busy="true">
          <span class="skeleton chart-skel__title"></span>
          <span class="skeleton chart-skel__bars"></span>
          <span class="sr-only" role="status">Reading the visits</span>
        </section>
      }

      <div class="row row--2">
        <section class="panel">
          <h2 class="panel__title">Waiting for a decision</h2>
          <div class="lines">
            @for (f of (pending()?.items ?? []).slice(0, 5); track f.content.id) {
              <a class="line" [routerLink]="['/admin/feedback', f.content.id]">
                <span class="line__main">{{ f.content.authorName || 'Someone' }}<span class="line__muted"> · {{ kind(f.content.kind) }}</span></span>
                <span class="line__muted">{{ f.content.submittedAt | date: 'd MMM' }}</span>
              </a>
            } @empty {
              @if (failed().feedback) { <p class="empty">The inbox could not be read.</p> }
              @else if (pending()) { <p class="empty">Nothing waiting.</p> }
              @else { <ng-container *ngTemplateOutlet="lineSkeleton" /> }
            }
          </div>
        </section>

        <section class="panel">
          <h2 class="panel__title">Links lately opened</h2>
          <div class="lines">
            @for (l of recentLinks(); track l.id) {
              <a class="line" [routerLink]="['/admin/share-links', l.id]">
                <span class="line__main">{{ l.label }}<span class="line__muted"> · {{ l.viewCount }} {{ l.viewCount === 1 ? 'view' : 'views' }}</span></span>
                <span class="line__muted">{{ l.lastViewedAt | date: 'd MMM, HH:mm' }}</span>
              </a>
            } @empty {
              @if (failed().links) { <p class="empty">The links could not be read.</p> }
              @else if (links()) { <p class="empty">No link has been opened yet.</p> }
              @else { <ng-container *ngTemplateOutlet="lineSkeleton" /> }
            }
          </div>
        </section>
      </div>

      <section class="panel">
        <h2 class="panel__title">Worth a look</h2>
        <div class="lines">
          @for (x of insights()?.insights ?? []; track $index) {
            @if (link(x.path); as l) {
              @if (l.inApp) {
                <a class="line" [routerLink]="l.path" [queryParams]="l.query">
                  <span class="line__main line__main--wrap">{{ x.text }}</span><span class="line__go">{{ l.label }} <folio-icon name="arrow" /></span>
                </a>
              } @else {
                <a class="line" [href]="l.path" target="_blank" rel="noopener">
                  <span class="line__main line__main--wrap">{{ x.text }}</span><span class="line__go">{{ l.label }} <folio-icon name="external" /></span>
                </a>
              }
            } @else {
              <p class="line"><span class="line__main line__main--wrap">{{ x.text }}</span></p>
            }
          } @empty {
            @if (failed().insights) { <p class="empty">The copilot could not be asked.</p> }
            @else if (insights()) { <p class="empty">Nothing stands out in the last two weeks.</p> }
            @else { <ng-container *ngTemplateOutlet="lineSkeleton" /> }
          }
        </div>
      </section>
      }
    </div>

    <ng-template #lineSkeleton>
      <div class="lines__skel" role="status" aria-label="Reading">
        <span class="skeleton"></span><span class="skeleton"></span><span class="skeleton"></span>
      </div>
    </ng-template>
  `,
  styles: `
    .first__steps { list-style: none; margin: 0; padding: 0; display: grid; counter-reset: step; }
    .first__steps li { counter-increment: step; display: grid; grid-template-columns: 2rem minmax(0, 1fr) auto; gap: 4px 12px; align-items: center; padding-block: 14px; border-block-end: 1px solid var(--folio-border); }
    .first__steps li:last-child { border-block-end: 0; }
    .first__steps li::before { content: counter(step); grid-row: span 2; display: grid; place-items: center; inline-size: 28px; block-size: 28px; border-radius: 999px; border: 1px solid var(--folio-edge); font-size: 0.8125rem; color: var(--folio-text-muted); font-variant-numeric: tabular-nums; }
    .first__steps b { color: var(--folio-text-title); font-weight: 600; }
    .first__steps span { grid-column: 2; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .first__steps .button { grid-column: 3; grid-row: 1 / span 2; }
    @container admin-screen (max-width: 520px) { .first__steps li { grid-template-columns: 2rem minmax(0, 1fr); } .first__steps .button { grid-column: 2; grid-row: auto; justify-self: start; } }
    .sr-only { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }

    /* Five numbers, each a door to the screen that acts on it. */
    .tiles { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fill, minmax(min(11.5rem, 100%), 1fr)); }
    @media (max-width: 599.98px) { .tiles { grid-template-columns: 1fr 1fr; gap: var(--folio-space-2); } }
    .tile {
      position: relative; display: grid; align-content: start; gap: 4px; min-inline-size: 0;
      padding: var(--folio-space-3) var(--folio-space-3) 14px;
      border: 1px solid var(--folio-border); border-radius: var(--admin-radius-panel);
      background: var(--folio-surface); color: var(--folio-text); text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .tile:hover { border-color: var(--folio-control); }
    .tile:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .tile__label { padding-inline-end: 24px; font-size: 0.875rem; font-weight: 500; color: var(--folio-text-muted); }
    .tile__value { font-family: var(--folio-font-display); font-size: var(--folio-step-4); font-weight: 600; line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); font-variant-numeric: tabular-nums; }
    .tile__value--hot { color: var(--folio-accent); }
    .tile__skel { inline-size: 4.5rem; block-size: 2.5rem; margin-block: 2px; }
    .tile__note { font-size: 0.8125rem; line-height: 1.4; color: var(--folio-text-faint); }
    .tile__go { position: absolute; inset-block-start: var(--folio-space-3); inset-inline-end: var(--folio-space-3); font-size: 16px; color: var(--folio-text-faint); transition: translate var(--folio-duration-medium) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease); }
    .tile:hover .tile__go, .tile:focus-visible .tile__go { color: var(--folio-accent); translate: var(--folio-hover-shift) 0; }
    @media (max-width: 599.98px) {
      .tile { padding: 14px; }
      .tile__value { font-size: var(--folio-step-3); }
      .tile__skel { block-size: 2.125rem; }
      .tile__note { display: none; }
    }

    /* The thirty days: one bar a day, rounded at the top, the accent under the pointer. */
    .chart__head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: var(--folio-space-2); }
    .chart { position: relative; padding-block-start: 20px; }
    .chart__peak { position: absolute; inset-block-start: 0; inset-inline-end: 0; font-size: 0.75rem; line-height: 1; color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
    .chart::before { content: ""; position: absolute; inset-inline: 0; inset-block-start: 20px; border-block-start: 1px dashed var(--folio-border); }
    .chart__bars { position: relative; display: flex; align-items: flex-end; gap: 3px; block-size: 128px; border-block-end: 1px solid var(--folio-control); }
    .chart__day {
      flex: 1 1 0; min-inline-size: 2px;
      block-size: calc(var(--h) * 100%);
      min-block-size: 3px;
      border-radius: 3px 3px 0 0;
      background: var(--folio-text-muted);
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .chart__day:hover { background: var(--folio-accent); }
    .chart__day--zero { background: var(--folio-raised); }
    .chart__axis { display: flex; justify-content: space-between; margin-block-start: calc(-1 * var(--folio-space-2)); font-size: 0.75rem; color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
    .chart-skel__title { inline-size: 12rem; block-size: 24px; }
    .chart-skel__bars { block-size: 156px; }

    .split { padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); gap: var(--folio-space-4); }
    .split__part { display: grid; gap: var(--folio-space-2); align-content: start; min-inline-size: 0; }
    .split__title { font-family: var(--folio-font-text); font-size: 0.875rem; font-weight: 500; letter-spacing: 0; color: var(--folio-text-title); }
    .counts { list-style: none; margin: 0; padding: 0; display: grid; gap: 2px; font-size: 0.875rem; }
    .counts li { display: flex; justify-content: space-between; gap: var(--folio-space-3); padding-block: 4px; }
    .counts__key { min-inline-size: 0; overflow-wrap: anywhere; color: var(--folio-text); }
    .counts__n { color: var(--folio-text-muted); font-variant-numeric: tabular-nums; }
    .counts .empty { font-size: 0.875rem; }

    /* Things to open: rows on the panel that warm on hover; the ink shifts, nothing underlines. */
    .lines { display: grid; margin-inline: -10px; }
    .line {
      display: flex; justify-content: space-between; align-items: baseline; gap: var(--folio-space-3);
      min-block-size: 44px; padding: 10px; margin: 0;
      border-radius: var(--folio-radius-control, 8px);
      text-decoration: none; color: var(--folio-text); font-size: 0.9375rem;
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .line + .line { box-shadow: 0 -1px 0 var(--folio-border); }
    a.line:hover, a.line:hover + .line { box-shadow: none; }
    a.line:hover { background: var(--folio-raised); }
    a.line:hover .line__main { color: var(--folio-text-title); }
    a.line:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    .line__main { font-weight: 500; min-inline-size: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .line__main--wrap { white-space: normal; font-weight: 400; }
    .line__muted { color: var(--folio-text-faint); font-weight: 400; white-space: nowrap; font-size: 0.875rem; font-variant-numeric: tabular-nums; }
    .line__go { display: inline-flex; align-items: center; gap: 6px; flex-shrink: 0; color: var(--folio-accent); font-size: 0.875rem; font-weight: 500; white-space: nowrap; }
    .line__go folio-icon { font-size: 16px; transition: translate var(--folio-duration-medium) var(--folio-ease); }
    a.line:hover .line__go folio-icon { translate: var(--folio-hover-shift) 0; }
    .lines > .empty { padding: 10px; }
    .lines__skel { display: grid; gap: 14px; padding: 12px 10px; }
    .lines__skel .skeleton { block-size: 18px; }
    .lines__skel .skeleton:nth-child(2) { inline-size: 82%; }
    .lines__skel .skeleton:nth-child(3) { inline-size: 64%; }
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
  /** The day in the middle of the window, for the axis's third label. */
  readonly middle = computed(() => {
    const days = this.calendar();
    return days.length > 2 ? days[Math.floor(days.length / 2)].date : null;
  });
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
