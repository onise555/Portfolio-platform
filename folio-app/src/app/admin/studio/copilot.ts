import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { CopilotInsights, InterviewPrep, STUDIO_LIMITS, StudioApi, problemText } from './studio-api';

/**
 * The copilot on demand: the week in numbers with what is worth attention, and interview prep.
 *
 * The insights are read for a window the owner picks (the API clamps it to 7..90 days and
 * defaults to 14), and every figure on the panel is the API's - the digest's sentence is shown
 * as written, not rephrased. Interview prep takes a vacancy's text and answers the published
 * pieces that match it; "Preview" asks without minting anything, "Make the link" also creates a
 * share link with those pieces first. When nothing matches, the API says so in words that
 * explain why no link is made, and that sentence is what the screen shows.
 */
@Component({
  selector: 'folio-admin-copilot',
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Copilot</h1>
          <p class="screen__lead">How the site is doing, what deserves a look, and a head start on an interview.</p>
        </div>
      </header>

      <section class="panel">
        <div class="screen__head">
          <h2 class="panel__title">This week</h2>
          <label class="check">Look back
            <input class="input days" type="number" [min]="limits.insightDays.lo" [max]="limits.insightDays.hi" [value]="days()"
              (change)="setDays(asInput($event).valueAsNumber)" /> days</label>
        </div>
        @if (insightsError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
        @if (insights(); as i) {
          <p>{{ i.digest.sentence }}</p>
          <dl class="figures">
            <div><dt>Week</dt><dd>{{ i.digest.weekStart | date: 'd MMM' }} – {{ i.digest.weekEnd | date: 'd MMM yyyy' }}</dd></div>
            <div><dt>Visits</dt><dd>{{ i.digest.visits }} <small class="note">against {{ i.digest.visitsBefore }}@if (i.digest.changePercent !== null && i.digest.changePercent !== undefined) {, {{ i.digest.changePercent > 0 ? '+' : '' }}{{ i.digest.changePercent }}% }</small></dd></div>
            <div><dt>Top referrer</dt><dd>{{ i.digest.topReferrer || '—' }}</dd></div>
            <div><dt>Top page</dt><dd>{{ i.digest.topPage || '—' }}</dd></div>
            <div><dt>CV downloads</dt><dd>{{ i.digest.cvDownloads }}</dd></div>
            <div><dt>Feedback waiting</dt><dd>{{ i.digest.pendingFeedback }}</dd></div>
          </dl>
          <h3 class="field__label">Worth attention</h3>
          @if (i.insights.length) {
            <ul class="insights">
              @for (x of i.insights; track $index) {
                <li><span class="state">{{ x.kind }}</span> {{ x.text }} @if (x.path) { <a [href]="x.path" target="_blank" rel="noopener">{{ x.path }}</a> }</li>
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
          <label class="field"><span class="field__label">Label <em>who the link is for; the vacancy's first line if empty</em></span>
            <input class="input" [value]="label()" (input)="label.set(asInput($event).value)" [attr.maxlength]="limits.prepLabel" /></label>
          <label class="field"><span class="field__label">Link lasts <em>days, {{ limits.prepDays.lo }}–{{ limits.prepDays.hi }}</em></span>
            <input class="input" type="number" [min]="limits.prepDays.lo" [max]="limits.prepDays.hi" [value]="prepDays()" (input)="prepDays.set(asInput($event).valueAsNumber)" /></label>
        </div>
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="prep(false)" [disabled]="busy() || !jobText().trim()">Preview the matches</button>
          <button class="button" type="submit" [disabled]="busy() || !jobText().trim()">Make the link</button>
          @if (prepError(); as e) { <span class="note note--bad" role="alert">@if (e.code) { <code>{{ e.code }}</code> · } {{ e.text }}</span> }
        </div>

        @if (result(); as r) {
          <div class="result">
            @if (r.url) {
              <p class="note note--ok" role="status">Link made{{ r.label ? ' for ' + r.label : '' }}: <a [href]="r.url" target="_blank" rel="noopener">{{ r.url }}</a></p>
            } @else {
              <p class="note">A preview: no link was made.</p>
            }
            <p class="field__help">Words it matched on: {{ r.terms.join(', ') }}</p>
            <table class="table">
              <thead><tr><th>Piece</th><th>Score</th><th>Matched</th></tr></thead>
              <tbody>
                @for (m of r.matches; track m.id) {
                  <tr><td><a [routerLink]="['/admin/work', m.id]">{{ m.title }}</a><br /><small class="note">/work/{{ m.slug }}</small></td><td>{{ m.score }}</td><td>{{ m.terms.join(', ') }}</td></tr>
                }
              </tbody>
            </table>
          </div>
        }
      </form>
    </div>
  `,
  styles: `
    .days { inline-size: 5.5rem; min-block-size: 32px; }
    .figures { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fill, minmax(160px, 1fr)); margin: 0; }
    .figures dt { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .figures dd { margin: 0; font-weight: 500; }
    .insights { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-2); }
    .result { display: grid; gap: var(--folio-space-2); }
  `
})
export class Copilot {
  private readonly api = inject(StudioApi);
  private readonly session = inject(AdminSession);

  readonly limits = STUDIO_LIMITS;
  readonly days = signal<number>(STUDIO_LIMITS.insightDays.fallback);
  readonly insights = signal<CopilotInsights | null>(null);
  readonly insightsError = signal<string | null>(null);

  readonly jobText = signal('');
  readonly label = signal('');
  readonly prepDays = signal<number>(STUDIO_LIMITS.prepDays.fallback);
  readonly busy = signal(false);
  readonly result = signal<InterviewPrep | null>(null);
  readonly prepError = signal<{ text: string; code?: string } | null>(null);

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      const days = this.days();
      if (p) void this.loadInsights(p.id, days);
    });
  }

  setDays(value: number): void {
    const { lo, hi } = STUDIO_LIMITS.insightDays;
    if (Number.isFinite(value)) this.days.set(Math.min(hi, Math.max(lo, Math.round(value))));
  }

  private async loadInsights(id: string, days: number): Promise<void> {
    this.insightsError.set(null);
    this.insights.set(null);
    try {
      this.insights.set(await firstValueFrom(this.api.insights(id, days)));
    } catch (e) {
      this.insightsError.set(problemText(e));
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
    try {
      this.result.set(await firstValueFrom(this.api.interviewPrep(id, {
        jobText, label: this.label().trim() || null, create, days: Number.isFinite(d) ? d : null
      })));
    } catch (e) {
      this.prepError.set({ text: problemText(e), code: (e as Partial<ApiProblem>).code });
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
}
