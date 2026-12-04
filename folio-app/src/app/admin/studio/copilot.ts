import { DatePipe, DecimalPipe, DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { publicUrl } from '../audience/audience-format';
import { SiteApi } from '../site/site-api';
import { unsavedGuard } from '../shared/unsaved';
import { insightKind, insightLink } from './insights';
import { CopilotInsights, InterviewPrep, STUDIO_LIMITS, StudioApi, problemText } from './studio-api';

/**
 * The copilot on demand: the week in numbers, what is worth attention, and interview prep.
 *
 * "This week" is the digest for the calendar week, the same one the Monday notice sends, with
 * its sentence shown as written. "Worth attention" reads a window the owner picks (the API
 * clamps it to 7..90 days and defaults to 14); each finding says what it is in words and links
 * to the admin screen that acts on it, or to the public page it is about.
 *
 * Interview prep takes a vacancy's text and answers the published pieces that match it;
 * "Preview" asks without making anything, "Make the link" also creates a share link with those
 * pieces first. The link's address carries its secret and is shown once, with a copy button and
 * the link's own page beside it. When nothing matches, the API says why no link is made, and
 * that sentence is what the screen shows.
 */
@Component({
  selector: 'folio-admin-copilot',
  imports: [DatePipe, DecimalPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Insights</h1>
          <p class="screen__lead">How the site is doing, what deserves a look, and a head start on an interview.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/studio/assistant" [queryParams]="{ show: 'copilot' }">Ask your copilot</a>
      </header>

      @if (insightsError(); as e) {
        <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="reload()">Try again</button></p>
      }

      <section class="panel">
        <h2 class="panel__title">This week</h2>
        @if (insights(); as i) {
          <p class="note">{{ i.digest.weekStart | date: 'd MMM' }} – {{ i.digest.weekEnd | date: 'd MMM yyyy' }}</p>
          <p>{{ i.digest.sentence }}</p>
          <dl class="figures">
            <div><dt>Visits</dt><dd>{{ i.digest.visits | number }} <small class="note">against {{ i.digest.visitsBefore | number }} the week before@if (i.digest.changePercent !== null && i.digest.changePercent !== undefined) {, {{ i.digest.changePercent > 0 ? '+' : '' }}{{ i.digest.changePercent }}% }</small></dd></div>
            <div><dt>Most came from</dt><dd>{{ i.digest.topReferrer || '—' }}</dd></div>
            <div><dt>Most read</dt><dd>{{ i.digest.topPage || '—' }}</dd></div>
            <div><dt>CV downloads</dt><dd>{{ i.digest.cvDownloads }}</dd></div>
            <div><dt>Feedback waiting</dt><dd>@if (i.digest.pendingFeedback) { <a routerLink="/admin/feedback" [queryParams]="{ status: 'Pending' }">{{ i.digest.pendingFeedback }}</a> } @else { 0 }</dd></div>
          </dl>
        } @else if (!insightsError()) {
          <p class="empty">Loading…</p>
        }
      </section>

      <section class="panel">
        <div class="screen__head">
          <h2 class="panel__title">Worth attention <em class="note">the last {{ days() }} days</em></h2>
          <label class="check">Look back
            <input class="input days" type="number" [min]="limits.insightDays.lo" [max]="limits.insightDays.hi" [value]="days()"
              (change)="setDays(asInput($event).valueAsNumber)" [disabled]="loading()" /> days</label>
        </div>
        @if (insights(); as i) {
          @if (i.insights.length) {
            <ul class="insights" [class.is-busy]="loading()">
              @for (x of i.insights; track $index) {
                <li>
                  <span class="state">{{ kind(x.kind) }}</span>
                  <span>{{ x.text }}</span>
                  @if (link(x.path); as l) {
                    @if (l.inApp) { <a [routerLink]="l.path" [queryParams]="l.query">{{ l.label }}</a> }
                    @else { <a [href]="l.path" target="_blank" rel="noopener">{{ l.label }}</a> }
                  }
                </li>
              }
            </ul>
          } @else {
            <p class="empty">Nothing stands out in this window.</p>
          }
        } @else if (!insightsError()) {
          <p class="empty">Loading…</p>
        }
      </section>

      <form class="panel" (submit)="$event.preventDefault(); prep(true)">
        <h2 class="panel__title">Interview prep</h2>
        <label class="field"><span class="field__label">The vacancy <em>paste its text; a few lines are enough</em></span>
          <textarea class="input input--area" rows="8" [value]="jobText()" (input)="jobText.set(asArea($event).value)" required></textarea></label>
        <div class="row row--2">
          <label class="field"><span class="field__label">For <em>shown to the reader; the vacancy's first line if empty</em></span>
            <input class="input" [value]="label()" (input)="label.set(asInput($event).value)" [attr.maxlength]="limits.prepLabel" /></label>
          <label class="field"><span class="field__label">Link lasts <em>days, {{ limits.prepDays.lo }}–{{ limits.prepDays.hi }}</em></span>
            <input class="input" type="number" [min]="limits.prepDays.lo" [max]="limits.prepDays.hi" [value]="prepDays()" (input)="prepDays.set(asInput($event).valueAsNumber)" /></label>
        </div>
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="prep(false)" [disabled]="busy() || !jobText().trim()">Preview the matches</button>
          <button class="button" type="submit" [disabled]="busy() || !jobText().trim()">{{ busy() ? 'Working…' : 'Make the link' }}</button>
          @if (prepError(); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </div>

        @if (result(); as r) {
          <div class="result">
            @if (r.url) {
              <div class="issued" aria-live="polite">
                <p class="field__label">The link is made{{ r.label ? ' for ' + r.label : '' }}.</p>
                <p class="note note--bad">This is the only time its address is shown. Copy it now; it cannot be shown again, only revoked.</p>
                <div class="copy">
                  <input class="input input--mono" readonly [value]="address(r.url)" (focus)="selectAll($event)" aria-label="The link's address" />
                  <button class="button" type="button" (click)="copy(address(r.url))">{{ copied() ? 'Copied' : 'Copy' }}</button>
                </div>
                @if (copyFailed()) { <p class="note note--bad">The browser would not copy it. Select the address and copy it by hand.</p> }
                @if (r.shareLinkId) { <div class="actions"><a class="button button--quiet" [routerLink]="['/admin/share-links', r.shareLinkId]">Open the link’s page</a></div> }
              </div>
            } @else {
              <p class="note">A preview: no link was made.</p>
            }
            @if (r.terms.length) { <p class="field__help">Words it matched on: {{ r.terms.join(', ') }}</p> }
            @if (r.matches.length) {
              <table class="table">
                <thead><tr><th>Piece</th><th>Match</th><th>Matched on</th></tr></thead>
                <tbody>
                  @for (m of r.matches; track m.id) {
                    <tr><td><a [routerLink]="['/admin/work', m.id]">{{ m.title }}</a></td><td>{{ m.score }}</td><td>{{ m.terms.join(', ') }}</td></tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="empty">No published piece matched these words.</p>
            }
          </div>
        }
      </form>
    </div>
  `,
  styles: `
    .days { inline-size: 5.5rem; min-block-size: 32px; }
    .panel__title em { font-size: var(--folio-step--1); font-weight: 400; font-style: normal; }
    .figures { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fill, minmax(160px, 1fr)); margin: 0; }
    .figures dt { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .figures dd { margin: 0; font-weight: 500; }
    /* A count that opens its list is one digit wide; it is pressed at 24 square, as a link is. */
    .figures dd > a { position: relative; }
    .figures dd > a::after { content: ""; position: absolute; inset: min(0px, calc((100% - 24px) / 2)); }
    .insights { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-2); }
    .insights li { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: baseline; }
    .is-busy { opacity: 0.6; }
    .result { display: grid; gap: var(--folio-space-2); }
    .issued { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-text); border-radius: var(--folio-radius-2); }
    .copy { display: flex; gap: var(--folio-space-2); }
    .copy .input { flex: 1; min-inline-size: 0; }
  `
})
export class Copilot {
  private readonly api = inject(StudioApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly doc = inject(DOCUMENT);

  readonly limits = STUDIO_LIMITS;
  readonly kind = insightKind;
  readonly link = insightLink;

  readonly days = signal<number>(STUDIO_LIMITS.insightDays.fallback);
  readonly insights = signal<CopilotInsights | null>(null);
  readonly insightsError = signal<string | null>(null);
  readonly loading = signal(false);

  readonly jobText = signal('');
  readonly label = signal('');
  readonly prepDays = signal<number>(STUDIO_LIMITS.prepDays.fallback);
  readonly busy = signal(false);
  readonly result = signal<InterviewPrep | null>(null);
  readonly prepError = signal<string | null>(null);
  readonly copied = signal(false);
  readonly copyFailed = signal(false);
  private readonly canonicalHost = signal<string | null>(null);

  private readonly guard = unsavedGuard(() => !!this.jobText().trim() && !this.result(), 'the vacancy you pasted');
  askLeave() { return this.guard.ask(); }

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      const days = this.days();
      if (p) void this.loadInsights(p.id, days);
    });
    effect(() => {
      const p = this.session.portfolio();
      if (p) firstValueFrom(this.site.settings(p.id)).then(s => this.canonicalHost.set(s.canonicalHost ?? null), () => { /* the admin's origin stands in */ });
    });
  }

  setDays(value: number): void {
    const { lo, hi } = STUDIO_LIMITS.insightDays;
    if (Number.isFinite(value)) this.days.set(Math.min(hi, Math.max(lo, Math.round(value))));
  }

  reload(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.loadInsights(id, this.days());
  }

  /** What was shown stays until the new window answers, so changing the days does not blank the page. */
  private async loadInsights(id: string, days: number): Promise<void> {
    this.insightsError.set(null);
    this.loading.set(true);
    try {
      this.insights.set(await firstValueFrom(this.api.insights(id, days)));
    } catch (e) {
      this.insightsError.set(problemText(e));
    } finally {
      this.loading.set(false);
    }
  }

  async prep(create: boolean): Promise<void> {
    const id = this.session.portfolio()?.id;
    const jobText = this.jobText().trim();
    if (!id || !jobText) return;
    const d = this.prepDays();
    this.busy.set(true);
    this.prepError.set(null);
    this.result.set(null);
    this.copied.set(false);
    this.copyFailed.set(false);
    try {
      this.result.set(await firstValueFrom(this.api.interviewPrep(id, {
        jobText, label: this.label().trim() || null, create, days: Number.isFinite(d) ? d : null
      })));
    } catch (e) {
      this.prepError.set(problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  address(url: string): string { return publicUrl(url, this.canonicalHost(), this.doc.location.origin); }

  async copy(url: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(url);
      this.copied.set(true);
      this.copyFailed.set(false);
    } catch {
      this.copied.set(false);
      this.copyFailed.set(true);
    }
  }

  selectAll(e: Event): void { (e.target as HTMLInputElement).select(); }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
}
