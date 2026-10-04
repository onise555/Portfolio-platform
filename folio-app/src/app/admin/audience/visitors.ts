import { DatePipe, DecimalPipe, LowerCasePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { AdminSession } from '../admin-session';
import { AudienceApi, VisitDay, VisitPulse, VisitSession } from './audience-api';
import { RemoteState, remote } from './remote';

const RANGES = [7, 30, 90] as const;

/** One bar of the series, placed on a 0..100 by 0..40 canvas. */
interface Bar { day: VisitDay; x: number; w: number; y: number; h: number; label: string }

/**
 * Who came. The summary from the daily rollups: totals for the range, the days as bars, the
 * top pages, where readers came from and from which countries. Below, the most recent sessions
 * as the API keeps them: a bucket for the device and the viewport, a host for the referrer, a
 * country code, counts and a score - nothing a person could be recognised by - with the path
 * each one took. And a live panel: every ingested batch as it arrives on the stream.
 */
@Component({
  selector: 'folio-admin-visitors',
  imports: [DatePipe, DecimalPipe, LowerCasePipe, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Visitors</h1>
          <p class="screen__lead">No cookie, no address, no fingerprint: a country, a host, a bucket, and what was read.</p>
        </div>
        <div class="range" role="group" aria-label="Range">
          @for (d of ranges; track d) {
            <button class="button button--quiet" type="button" [class.range__on]="days() === d" [attr.aria-pressed]="days() === d" (click)="days.set(d)">{{ d }} days</button>
          }
        </div>
      </header>

      @let s = summary.value();
      @switch (s.state) {
        @case ('ready') {
          @let v = s.value;
          <div class="tiles">
            <div class="tile"><span class="tile__n">{{ v.visits | number }}</span><span class="tile__l">page visits</span></div>
            <div class="tile"><span class="tile__n">{{ v.uniqueSessions | number }}</span><span class="tile__l">sessions</span></div>
            <div class="tile"><span class="tile__n">{{ v.cvDownloads | number }}</span><span class="tile__l">CV downloads</span></div>
            <div class="tile"><span class="tile__n">{{ dwell(v.avgDwellMs) }}</span><span class="tile__l">average on a page</span></div>
          </div>

          <section class="panel">
            <h2 class="panel__title">Visits by day <span class="note">{{ v.from | date: 'd MMM' }} to {{ v.to | date: 'd MMM' }}</span></h2>
            @if (bars().length) {
              <svg class="chart" viewBox="0 0 100 44" preserveAspectRatio="none" role="img" [attr.aria-label]="'Visits per day, ' + v.visits + ' in all; the busiest day had ' + peak()">
                <line x1="0" y1="40" x2="100" y2="40" class="chart__axis" />
                @for (b of bars(); track b.day.date) {
                  <g class="chart__bar">
                    <rect [attr.x]="b.x" [attr.y]="b.y" [attr.width]="b.w" [attr.height]="b.h" rx="0.4" />
                    <rect [attr.x]="b.x - 0.2" y="0" [attr.width]="b.w + 0.4" height="40" class="chart__hit"><title>{{ b.label }}</title></rect>
                  </g>
                }
              </svg>
              <div class="chart__ends note"><span>{{ v.from | date: 'd MMM' }}</span><span>peak {{ peak() }}</span><span>{{ v.to | date: 'd MMM' }}</span></div>
            } @else { <p class="empty">No rollups in this range yet; they are computed hourly.</p> }
          </section>

          <div class="tops">
            <section class="panel">
              <h2 class="panel__title">Pages</h2>
              <table class="table"><tbody>
                @for (e of v.topPages; track e.key) { <tr><td>{{ e.key }}</td><td class="num">{{ e.count }}</td></tr> }
                @empty { <tr><td class="empty">Nothing yet</td></tr> }
              </tbody></table>
            </section>
            <section class="panel">
              <h2 class="panel__title">Came from</h2>
              <table class="table"><tbody>
                @for (e of v.topReferrers; track e.key) { <tr><td>{{ e.key }}</td><td class="num">{{ e.count }}</td></tr> }
                @empty { <tr><td class="empty">Nothing yet</td></tr> }
              </tbody></table>
            </section>
            <section class="panel">
              <h2 class="panel__title">Countries</h2>
              <table class="table"><tbody>
                @for (e of v.countries; track e.key) { <tr><td>{{ e.key }}</td><td class="num">{{ e.count }}</td></tr> }
                @empty { <tr><td class="empty">Nothing yet</td></tr> }
              </tbody></table>
            </section>
          </div>
        }
        @case ('error') { <folio-remote-state [problem]="s.problem" (retry)="summary.reload()" /> }
        @default { <folio-remote-state /> }
      }

      <section class="panel live" aria-live="polite">
        <header class="screen__head">
          <h2 class="panel__title">Right now</h2>
          <span class="state" [class.state--published]="liveState() === 'live'">{{ liveState() === 'live' ? 'live' : liveState() === 'lost' ? 'reconnecting' : 'connecting' }}</span>
        </header>
        @if (pulses().length) {
          <ol class="pulses">
            @for (p of pulses(); track p.at + p.path) {
              <li class="pulse" [class.pulse--hot]="p.highIntent">
                <span class="pulse__at">{{ p.at | date: 'HH:mm:ss' }}</span>
                <span class="pulse__path">{{ p.path }}</span>
                <span class="note">{{ p.country || '—' }}, {{ p.device | lowercase }}</span>
                <span class="pulse__score">{{ p.score | number: '1.0-1' }}@if (p.highIntent) { <strong>high intent</strong> }</span>
              </li>
            }
          </ol>
        } @else { <p class="empty">Nothing yet. A pulse appears here for every batch a visitor's browser sends.</p> }
      </section>

      <section class="panel">
        <h2 class="panel__title">Recent sessions</h2>
        @let ss = sessions.value();
        @switch (ss.state) {
          @case ('ready') {
            @if (ss.value.length) {
              <table class="table">
                <thead><tr><th>Started</th><th>Country</th><th>Device</th><th>Came from</th><th class="num">Pages</th><th class="num">Dwell</th><th class="num">Case studies</th><th>CV</th><th class="num">Score</th><th></th></tr></thead>
                <tbody>
                  @for (x of ss.value; track x.id) {
                    <tr [class.row--hot]="x.highIntentRaisedAt">
                      <td>{{ x.startedAt | date: 'd MMM, HH:mm' }}@if (x.isReturning) { <br /><small class="note">returning</small> }</td>
                      <td>{{ x.country || '—' }}</td>
                      <td>{{ x.device }}<br /><small class="note">{{ x.viewport }}@if (x.connection) {, {{ x.connection }}}</small></td>
                      <td>{{ x.referrerHost || 'direct' }}@if (x.utm?.source) { <br /><small class="note">{{ x.utm?.source }}@if (x.utm?.campaign) { / {{ x.utm?.campaign }}}</small> }</td>
                      <td class="num">{{ x.pagesRead }}</td>
                      <td class="num">{{ dwell(x.totalDwellMs) }}</td>
                      <td class="num">{{ x.caseStudiesRead }}</td>
                      <td>{{ x.cvDownloaded ? 'yes' : '—' }}@if (x.chatEngaged) { <br /><small class="note">asked the assistant</small> }</td>
                      <td class="num">{{ x.score | number: '1.0-1' }}@if (x.highIntentRaisedAt) { <br /><small class="note note--bad">high intent</small> }</td>
                      <td>
                        <button class="button button--quiet" type="button" (click)="toggle(x)" [attr.aria-expanded]="open().has(x.id)">{{ open().has(x.id) ? 'Hide path' : 'Path' }}</button>
                      </td>
                    </tr>
                    @if (open().has(x.id)) {
                      <tr class="path">
                        <td colspan="10">
                          <ol class="steps">
                            @for (p of x.path; track $index) {
                              <li><span class="steps__path">{{ p.path }}</span> <span class="note">{{ dwell(p.dwellMs) }}, scrolled {{ p.maxScroll }}%@if (p.at) {, {{ p.at | date: 'HH:mm:ss' }}}</span></li>
                            }
                          </ol>
                        </td>
                      </tr>
                    }
                  }
                </tbody>
              </table>
            } @else { <p class="empty">No sessions kept. They are forgotten after the retention window; the rollups above remain.</p> }
          }
          @case ('error') { <folio-remote-state [problem]="ss.problem" (retry)="sessions.reload()" /> }
          @default { <folio-remote-state /> }
        }
      </section>
    </div>
  `,
  styles: `
    .range { display: flex; gap: var(--folio-space-1); }
    .range__on { border-color: var(--folio-text); background: color-mix(in oklab, var(--folio-text) 8%, transparent); }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .tiles { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fit, minmax(10rem, 1fr)); }
    .tile { display: grid; gap: var(--folio-space-1); padding: var(--folio-space-3) var(--folio-space-4); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .tile__n { font-size: var(--folio-step-3); font-weight: 500; line-height: 1.1; }
    .tile__l { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .chart { display: block; inline-size: 100%; block-size: 11rem; overflow: visible; }
    .chart__axis { stroke: var(--folio-border); stroke-width: 0.3; vector-effect: non-scaling-stroke; }
    .chart__bar rect { fill: var(--folio-text); }
    .chart__bar .chart__hit { fill: transparent; }
    .chart__bar:hover rect { fill: var(--folio-accent); }
    .chart__bar:hover .chart__hit { fill: color-mix(in oklab, var(--folio-text) 5%, transparent); }
    .chart__ends { display: flex; justify-content: space-between; }
    .tops { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr)); }
    .num { text-align: end; font-variant-numeric: tabular-nums; }
    .live { max-block-size: 24rem; overflow: auto; }
    .pulses { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-1); font-size: var(--folio-step--1); }
    .pulse { display: grid; grid-template-columns: 5rem 1fr auto auto; gap: var(--folio-space-3); align-items: baseline; padding-block: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .pulse--hot .pulse__path { font-weight: 500; }
    .pulse__at { color: var(--folio-text-muted); font-variant-numeric: tabular-nums; }
    .pulse__score { font-variant-numeric: tabular-nums; }
    .pulse__score strong { color: var(--folio-accent); font-weight: 500; margin-inline-start: 0.5em; }
    .table td { vertical-align: top; }
    .row--hot td:first-child { box-shadow: inset 2px 0 var(--folio-accent); }
    .path td { background: color-mix(in oklab, var(--folio-text) 3%, transparent); }
    .steps { margin: 0; padding-inline-start: 1.2em; display: grid; gap: var(--folio-space-1); }
    .steps li { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .steps__path { font-weight: 500; }
  `
})
export class Visitors {
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  private readonly destroy = inject(DestroyRef);

  readonly ranges = RANGES;
  readonly days = signal<number>(30);
  readonly summary = remote(() => ({ id: this.session.portfolio()?.id, days: this.days() }), ({ id, days }) => (id ? this.api.visitSummary(id, days) : null));
  readonly sessions = remote(() => this.session.portfolio()?.id, id => (id ? this.api.visitSessions(id, 50) : null));
  readonly open = signal(new Set<string>());

  readonly peak = computed(() => { const s = this.summary.value(); return s.state === 'ready' ? Math.max(0, ...s.value.series.map(d => d.visits)) : 0; });
  readonly bars = computed<Bar[]>(() => {
    const s = this.summary.value();
    if (s.state !== 'ready' || !s.value.series.length) return [];
    // Each day has its slot from `from` to `to`, whether or not a rollup exists for it, so a
    // quiet week reads as a gap and not as a run of bars pushed to the left.
    const series = [...s.value.series].sort((a, b) => a.date.localeCompare(b.date));
    const max = Math.max(1, ...series.map(d => d.visits));
    const start = Date.parse(s.value.from);
    const slots = Math.max(1, Math.round((Date.parse(s.value.to) - start) / 86_400_000) + 1);
    const slot = 100 / slots;
    const w = Math.max(0.6, slot * 0.7);
    return series.map(day => {
      const i = Math.max(0, Math.min(slots - 1, Math.round((Date.parse(day.date) - start) / 86_400_000)));
      const h = (day.visits / max) * 38;
      return { day, x: i * slot + (slot - w) / 2, w, y: 40 - h, h, label: `${day.date}: ${day.visits} visits, ${day.uniqueSessions} sessions, ${day.cvDownloads} CV downloads` };
    });
  });

  readonly pulses = signal<VisitPulse[]>([]);
  readonly liveState = signal<'connecting' | 'live' | 'lost'>('connecting');
  private source: EventSource | null = null;

  constructor() {
    effect(() => {
      const id = this.session.portfolio()?.id;
      this.close();
      if (!id || typeof EventSource === 'undefined') return;
      this.listen(this.api.visitStreamUrl(id));
    });
    this.destroy.onDestroy(() => this.close());
  }

  dwell(ms: number): string {
    const s = Math.round(ms / 1000);
    if (s < 60) return `${s}s`;
    const m = Math.floor(s / 60);
    return m < 60 ? `${m}m ${String(s % 60).padStart(2, '0')}s` : `${Math.floor(m / 60)}h ${m % 60}m`;
  }

  toggle(x: VisitSession): void {
    this.open.update(s => { const next = new Set(s); if (next.has(x.id)) next.delete(x.id); else next.add(x.id); return next; });
  }

  private listen(url: string): void {
    const source = new EventSource(url, { withCredentials: true });
    this.source = source;
    this.liveState.set('connecting');
    source.onopen = () => this.liveState.set('live');
    // The browser reconnects on its own; the badge says so in the meantime.
    source.onerror = () => this.liveState.set('lost');
    source.addEventListener('visit', e => {
      try {
        const pulse = JSON.parse((e as MessageEvent<string>).data) as VisitPulse;
        this.pulses.update(list => [pulse, ...list].slice(0, 40));
      } catch { /* a line that is not a pulse is not ours to show */ }
    });
  }

  private close(): void { this.source?.close(); this.source = null; }
}
