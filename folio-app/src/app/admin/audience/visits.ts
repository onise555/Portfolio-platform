import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription, firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { AudienceApi, SHARE_LIMITS, StreamState, VisitPulse, VisitSession, VisitSummary } from './audience-api';
import { countryName, dwell, problemText } from './audience-format';

interface Bar { date: string; visits: number; unique: number; cv: number; computedAt: string | null; x: number; h: number }

/**
 * Who came to the public site: a summary of the window the owner picks, the recent sessions,
 * and a live feed while the screen is open.
 *
 * The summary is built on the server from daily rollups, so it answers the same after the raw
 * sessions have passed retention; its day series is drawn as a row of bars with every day in the
 * window present, a quiet day as a quiet bar rather than a gap that shortens the axis. Sessions
 * are what the API keeps of a visit - buckets, counts and paths, nothing a person could be
 * recognised by - so that is all the table shows.
 *
 * The live feed is the API's server-sent stream: one row per batch a browser reports, prepended
 * as it arrives. It is opened when the screen opens and closed when it is left, because the
 * server holds a connection for every listener; the browser's own reconnect handles a drop, and
 * the screen says whether it is live so a quiet feed is not mistaken for a quiet site.
 *
 * A link may name one day (`?day=2026-10-03`, as the copilot's "traffic jumped" does): the
 * window widens to include it, its bar is marked, and the sessions list shows that day alone
 * until the owner asks for every day again.
 */
@Component({
  selector: 'folio-admin-visits',
  imports: [DatePipe, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Visits</h1>
          <p class="screen__lead">Who came to the public site. No addresses and no cookies: countries, devices, pages, time spent.</p>
        </div>
        <label class="field window"><span class="field__label">Window @if (summaryBusy()) { <em>loading…</em> }</span>
          <select class="input" (change)="setDays($event)" [disabled]="summaryBusy()">
            @for (d of windows; track d) { <option [value]="d" [selected]="d === days()">Last {{ d }} days</option> }
          </select></label>
      </header>

      <section class="panel">
        <div class="screen__head">
          <h2 class="panel__title">Live</h2>
          <span class="state" [class.state--published]="stream() === 'open'" role="status">{{ streamLabel() }}</span>
        </div>
        @if (live().length) {
          <div class="scroll">
            <table class="table">
              <thead><tr><th>At</th><th>Page</th><th>Where</th><th>Device</th><th>Interest</th></tr></thead>
              <tbody>
                @for (p of live(); track $index) {
                  <tr [class.hot]="p.highIntent">
                    <td>{{ p.at | date: 'HH:mm:ss' }}</td>
                    <td class="mono">{{ page(p.path) }}</td>
                    <td>{{ country(p.country) }}</td>
                    <td>{{ p.device }}</td>
                    <td>{{ p.score | number: '1.0-2' }} @if (p.highIntent) { <span class="state state--published">reading closely</span> }</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        } @else {
          <p class="note">{{ stream() === 'open' ? 'Nobody has arrived since this screen opened.' : 'The feed shows visits as they arrive while this screen is open.' }}</p>
        }
      </section>

      @if (summaryError(); as e) {
        <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="loadSummary()">Try again</button></p>
      } @else if (summary(); as s) {
        <section class="panel" [class.is-busy]="summaryBusy()" [attr.aria-busy]="summaryBusy()">
          <div class="screen__head">
            <h2 class="panel__title">{{ s.from | date: 'd MMM' }} – {{ s.to | date: 'd MMM yyyy' }}</h2>
            <span class="note">{{ s.days }} days</span>
          </div>
          <dl class="stats">
            <div><dt>Visits</dt><dd>{{ s.visits | number }}</dd></div>
            <div><dt>Sessions</dt><dd>{{ s.uniqueSessions | number }}</dd></div>
            <div><dt>CV downloads</dt><dd>{{ s.cvDownloads | number }}</dd></div>
            <div><dt>Average time</dt><dd>{{ dwellOf(s.avgDwellMs) }}</dd></div>
          </dl>

          @if (bars().length) {
            <figure class="bars">
              <svg [attr.viewBox]="'0 0 ' + bars().length * 10 + ' 60'" preserveAspectRatio="none" role="img"
                [attr.aria-label]="'Visits per day, ' + s.from + ' to ' + s.to + ', highest ' + peak()">
                @for (b of bars(); track b.date) {
                  <rect [attr.x]="b.x + 1" [attr.y]="60 - b.h" width="8" [attr.height]="b.h" [class.zero]="b.visits === 0" [class.picked]="b.date === day()">
                    <title>{{ b.date }}: {{ b.visits }} visits, {{ b.unique }} sessions, {{ b.cv }} CV downloads@if (b.computedAt) {, counted {{ b.computedAt | date: 'd MMM, HH:mm' }}}</title>
                  </rect>
                }
              </svg>
              <figcaption class="axis note"><span>{{ bars()[0].date | date: 'd MMM' }}</span><span>peak {{ peak() }}</span><span>{{ bars()[bars().length - 1].date | date: 'd MMM' }}</span></figcaption>
            </figure>
            <!-- The days are rolled up hourly; this says how fresh the newest count is. -->
            @if (countedAt(); as c) { <p class="note">Counted up to {{ c | date: 'd MMM, HH:mm' }}; today fills in as the hourly roll-up runs.</p> }
          }

          <div class="tops">
            <div>
              <h3 class="field__label">Pages</h3>
              @if (s.topPages.length) {
                <table class="table"><tbody>
                  @for (e of s.topPages; track e.key) { <tr><td class="mono">{{ page(e.key) }}</td><td class="n">{{ e.count | number }}</td></tr> }
                </tbody></table>
              } @else { <p class="note">None in this window.</p> }
            </div>
            <div>
              <h3 class="field__label">Came from</h3>
              @if (s.topReferrers.length) {
                <table class="table"><tbody>
                  @for (e of s.topReferrers; track e.key) { <tr><td>{{ e.key }}</td><td class="n">{{ e.count | number }}</td></tr> }
                </tbody></table>
              } @else { <p class="note">None in this window.</p> }
            </div>
            <div>
              <h3 class="field__label">Countries</h3>
              @if (s.countries.length) {
                <table class="table"><tbody>
                  @for (e of s.countries; track e.key) { <tr><td>{{ country(e.key) }}</td><td class="n">{{ e.count | number }}</td></tr> }
                </tbody></table>
              } @else { <p class="note">None in this window.</p> }
            </div>
          </div>
        </section>
      } @else {
        <p class="empty">Loading…</p>
      }

      <section class="panel">
        <div class="screen__head">
          <h2 class="panel__title">@if (day(); as d) { Sessions on {{ d | date: 'd MMM yyyy' }} } @else { Recent sessions }</h2>
          <div class="actions">
            @if (day()) { <button class="button button--quiet" type="button" (click)="allDays()">Show every day</button> }
            <button class="button button--quiet" type="button" (click)="loadSessions()" [disabled]="sessionsBusy()">{{ sessionsBusy() ? 'Loading…' : 'Refresh' }}</button>
          </div>
        </div>
        <p class="note">Interest runs from 0 to 1: time spent, case studies read, a CV taken. A marked row is a visitor who read closely.</p>
        @if (sessionsError(); as e) {
          <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="loadSessions()">Try again</button></p>
        } @else if (sessions(); as all) {
          @if (all.length) {
            <div class="scroll">
              <table class="table">
                <thead><tr><th>Started</th><th>Where</th><th>Device</th><th>Came from</th><th>Pages</th><th>Time</th><th>Did</th><th>Interest</th><th></th></tr></thead>
                <tbody>
                  @for (v of all; track v.id) {
                    <tr [class.hot]="!!v.highIntentRaisedAt">
                      <td>{{ v.startedAt | date: 'd MMM, HH:mm' }}@if (v.isReturning) { <br /><small class="note">returning</small> }</td>
                      <td>{{ country(v.country) }}</td>
                      <td>{{ v.device }}<br /><small class="note">{{ screenOf(v) }}</small></td>
                      <td>
                        {{ v.referrerHost || 'direct' }}
                        @if (v.utm; as u) { @if (u.source || u.medium || u.campaign) { <br /><small class="note">{{ utm(u) }}</small> } }
                      </td>
                      <td class="n">{{ v.pagesRead }}</td>
                      <td>{{ dwellOf(v.totalDwellMs) }}</td>
                      <td>{{ did(v) }}</td>
                      <td>{{ v.score | number: '1.0-2' }} @if (v.highIntentRaisedAt) { <br /><small class="note">reading closely from {{ v.highIntentRaisedAt | date: 'HH:mm' }}</small> }</td>
                      <td><button class="button button--quiet" type="button" (click)="toggleOpen(v.id)" [attr.aria-expanded]="open() === v.id">Path</button></td>
                    </tr>
                    @if (open() === v.id) {
                      <tr class="path">
                        <td colspan="9">
                          @if (v.path.length) {
                            <ol>
                              @for (p of v.path; track $index) {
                                <li><span class="mono">{{ page(p.path) }}</span> · {{ dwellOf(p.dwellMs) }} · scrolled {{ p.maxScroll }}%@if (p.at) { · {{ p.at | date: 'HH:mm:ss' }} }</li>
                              }
                            </ol>
                          } @else { <span class="note">No pages recorded.</span> }
                          <small class="note">Last seen {{ v.lastSeenAt | date: 'd MMM, HH:mm:ss' }}</small>
                        </td>
                      </tr>
                    }
                  }
                </tbody>
              </table>
            </div>
            @if (hasOlder()) {
              <div class="actions"><button class="button button--quiet" type="button" (click)="more()" [disabled]="sessionsBusy()">Older sessions</button></div>
            }
          } @else {
            <p class="empty">{{ day() ? 'No sessions are kept for that day. Older sessions pass retention; the counts above still include them.' : 'No sessions yet. They appear here as visitors arrive.' }}</p>
          }
        } @else {
          <p class="empty">Loading…</p>
        }
      </section>
    </div>
  `,
  styles: `
    .window { min-inline-size: 12rem; }
    .scroll { overflow-x: auto; }
    .mono { font-family: var(--folio-font-mono); font-size: var(--folio-step--1); word-break: break-all; }
    .n { text-align: end; font-variant-numeric: tabular-nums; }
    .hot td:first-child { box-shadow: inset 2px 0 0 var(--folio-text); }
    .stats { display: grid; grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr)); gap: var(--folio-space-3); margin: 0; }
    .stats dt { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .stats dd { margin: 0; font-size: var(--folio-step-2); font-variant-numeric: tabular-nums; }
    .bars { margin: 0; display: grid; gap: var(--folio-space-1); }
    .bars svg { inline-size: 100%; block-size: 64px; display: block; }
    .bars rect { fill: var(--folio-text); opacity: 0.75; }
    .bars rect:hover { opacity: 1; }
    .bars rect.zero { fill: var(--folio-border); opacity: 1; }
    .bars rect.picked { fill: var(--folio-accent); opacity: 1; }
    .is-busy { opacity: 0.6; transition: opacity var(--folio-duration-small) var(--folio-ease); }
    .window em { font-style: normal; font-weight: 400; color: var(--folio-text-muted); }
    .axis { display: flex; justify-content: space-between; }
    .tops { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 720px) { .tops { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    .tops h3 { margin: 0 0 var(--folio-space-1); }
    .path td { background: color-mix(in oklab, var(--folio-text) 3%, transparent); }
    .path ol { margin: 0 0 var(--folio-space-2); padding-inline-start: 1.25rem; display: grid; gap: var(--folio-space-1); }
  `
})
export class VisitsDashboard {
  /** A page as the list names it: a shared link's page is kept without its token, and says what it is. */
  page(path: string): string { return path === '/s' ? '/s · a shared link' : path; }

  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  /** The one day a link asked for, as `YYYY-MM-DD`; null for the ordinary log. */
  readonly day = toSignal(this.route.queryParamMap.pipe(map(q => validDay(q.get('day')))),
    { initialValue: validDay(this.route.snapshot.queryParamMap.get('day')) });

  readonly limits = SHARE_LIMITS;
  readonly windows = [7, 30, 90, 365];
  private readonly liveCap = 50;

  readonly days = signal(this.windowFor(this.day()));
  readonly summary = signal<VisitSummary | null>(null);
  readonly summaryError = signal<string | null>(null);
  readonly summaryBusy = signal(false);

  readonly take = signal(50);
  readonly sessions = signal<VisitSession[] | null>(null);
  readonly sessionsError = signal<string | null>(null);
  readonly sessionsBusy = signal(false);
  readonly open = signal<string | null>(null);

  readonly live = signal<VisitPulse[]>([]);
  readonly stream = signal<StreamState>('closed');
  private streamSub: Subscription | null = null;
  private streamFor: string | null = null;

  readonly streamLabel = computed(() => ({ connecting: 'Connecting…', open: 'Live', retrying: 'Reconnecting…', closed: 'Not live' })[this.stream()]);

  /** Every day from `from` to `to`, a missing rollup counted as zero. */
  readonly bars = computed<Bar[]>(() => {
    const s = this.summary();
    if (!s) return [];
    const byDate = new Map(s.series.map(d => [d.date, d]));
    const start = Date.parse(`${s.from}T00:00:00Z`);
    const end = Date.parse(`${s.to}T00:00:00Z`);
    if (Number.isNaN(start) || Number.isNaN(end) || end < start) return [];
    const days: Omit<Bar, 'x' | 'h'>[] = [];
    for (let t = start; t <= end && days.length <= SHARE_LIMITS.daysMax; t += 86_400_000) {
      const date = new Date(t).toISOString().slice(0, 10);
      const d = byDate.get(date);
      days.push({ date, visits: d?.visits ?? 0, unique: d?.uniqueSessions ?? 0, cv: d?.cvDownloads ?? 0, computedAt: d?.computedAt ?? null });
    }
    const max = Math.max(1, ...days.map(d => d.visits));
    return days.map((d, i) => ({ ...d, x: i * 10, h: d.visits === 0 ? 1 : Math.max(2, Math.round((d.visits / max) * 58)) }));
  });
  readonly peak = computed(() => Math.max(0, ...this.bars().map(b => b.visits)));
  /** When the newest day was rolled up. */
  readonly countedAt = computed(() => this.bars().map(b => b.computedAt).filter((c): c is string => !!c).sort().at(-1) ?? null);

  constructor() {
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (!id) return;
      void this.loadSummaryFor(id, this.days());
    });
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (!id) return;
      void this.loadSessionsFor(id, this.take(), this.day());
    });
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (id) this.openStream(id);
    });
    // A day asked for later (a second copilot link) widens the window when it must.
    effect(() => {
      const wanted = this.windowFor(this.day());
      if (wanted > untracked(this.days)) this.days.set(wanted);
    });
    inject(DestroyRef).onDestroy(() => this.closeStream());
  }

  setDays(e: Event): void {
    const n = Number((e.target as HTMLSelectElement).value);
    if (Number.isFinite(n) && n > 0) this.days.set(Math.min(n, SHARE_LIMITS.daysMax));
  }

  loadSummary(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.loadSummaryFor(id, this.days());
  }

  loadSessions(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.loadSessionsFor(id, this.take(), this.day());
  }

  allDays(): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { day: null }, queryParamsHandling: 'merge' });
  }

  /** The smallest window that still holds the day, counted back from today. */
  private windowFor(day: string | null): number {
    if (!day) return 30;
    const ago = Math.ceil((Date.now() - Date.parse(`${day}T00:00:00Z`)) / 86_400_000) + 1;
    return this.windows.find(w => w >= ago) ?? SHARE_LIMITS.daysMax;
  }

  /** Whether the last page was full, so there may be sessions before it. */
  readonly hasOlder = signal(false);

  /** The page before the oldest one shown, appended: the log reads back as far as retention goes. */
  async more(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const shown = this.sessions() ?? [];
    const oldest = shown[shown.length - 1];
    if (!id || !oldest) return;
    this.sessionsBusy.set(true);
    try {
      const older = await firstValueFrom(this.api.visitSessions(id, this.take(), oldest.startedAt));
      const seen = new Set(shown.map(s => s.id));
      const day = this.day();
      const kept = older.filter(s => !seen.has(s.id) && (!day || s.startedAt.slice(0, 10) === day));
      this.sessions.set([...shown, ...kept]);
      this.hasOlder.set(older.length === this.take() && (!day || kept.length === older.length));
    } catch (e) {
      this.sessionsError.set(problemText(e));
    } finally {
      this.sessionsBusy.set(false);
    }
  }

  private async loadSummaryFor(id: string, days: number): Promise<void> {
    this.summaryError.set(null);
    this.summaryBusy.set(true);
    try {
      this.summary.set(await firstValueFrom(this.api.visitSummary(id, days)));
    } catch (e) {
      this.summaryError.set(problemText(e));
    } finally {
      this.summaryBusy.set(false);
    }
  }

  /**
   * The newest page of sessions; for one day, those that started before its end, kept to the
   * ones that started on it (the API pages by start time, not by day).
   */
  private async loadSessionsFor(id: string, take: number, day: string | null): Promise<void> {
    this.sessionsBusy.set(true);
    this.sessionsError.set(null);
    try {
      const before = day ? new Date(Date.parse(`${day}T00:00:00Z`) + 86_400_000).toISOString() : null;
      const raw = await firstValueFrom(this.api.visitSessions(id, take, before));
      const page = day ? raw.filter(s => s.startedAt.slice(0, 10) === day) : raw;
      this.sessions.set(page);
      this.hasOlder.set(raw.length === take && page.length === raw.length);
    } catch (e) {
      this.sessionsError.set(problemText(e));
    } finally {
      this.sessionsBusy.set(false);
    }
  }

  private openStream(portfolioId: string): void {
    if (this.streamFor === portfolioId && this.streamSub) return;
    this.closeStream();
    this.streamFor = portfolioId;
    this.streamSub = this.api.visitStream(portfolioId, s => this.stream.set(s)).subscribe(pulse => {
      if (pulse.portfolioId && pulse.portfolioId !== portfolioId) return;
      this.live.update(l => [pulse, ...l].slice(0, this.liveCap));
    });
  }

  private closeStream(): void {
    this.streamSub?.unsubscribe();
    this.streamSub = null;
    this.streamFor = null;
  }

  toggleOpen(id: string): void { this.open.update(o => (o === id ? null : id)); }

  country(code: string | null | undefined): string { return countryName(code); }
  dwellOf(ms: number): string { return dwell(ms); }

  utm(u: { source?: string | null; medium?: string | null; campaign?: string | null }): string {
    return [u.source, u.medium, u.campaign].filter(Boolean).join(' / ');
  }

  /** "Ultrawide · fast connection": the buckets the browser reported, in words. */
  screenOf(v: VisitSession): string {
    const parts = [v.viewport];
    if (v.connection) parts.push(`${v.connection.toLowerCase()} connection`);
    return parts.filter(Boolean).join(' · ');
  }

  did(v: VisitSession): string {
    const parts: string[] = [];
    if (v.caseStudiesRead) parts.push(`${v.caseStudiesRead} case ${v.caseStudiesRead === 1 ? 'study' : 'studies'}`);
    if (v.cvDownloaded) parts.push('CV');
    if (v.chatEngaged) parts.push('chat');
    return parts.join(', ') || '—';
  }
}

/** A `YYYY-MM-DD` that parses, or null: a hand-edited address must not break the screen. */
function validDay(value: string | null): string | null {
  return value && /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(`${value}T00:00:00Z`)) ? value : null;
}
