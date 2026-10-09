import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { PortfolioApi } from './portfolio-api';

/**
 * Two panels: a backup, and the danger zone.
 *
 * The backup is everything the API holds for the portfolio, as one JSON file named after the
 * moment the server took it (`exportedAt`), so two backups of one day do not overwrite each
 * other. It stands on its own because keeping a copy is worth doing on any day, not only on the
 * day the portfolio is deleted.
 *
 * Deleting cascades (PortfolioCascade.Erase) and there is no bin for it, so it is not one
 * click: the owner reads what goes, types the portfolio's address, and only then does the button
 * wake. Afterwards the owner is taken to start a new one, and that screen says the old one is gone.
 */
@Component({
  selector: 'folio-portfolio-delete',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Download a backup</h2>
      <p class="field__help">Everything in the portfolio - profile, work, the bin, feedback, share links, pages, themes, settings, revisions and the activity history - as one file to keep. It does not include the media files themselves, only their details.</p>
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="download()" [disabled]="exporting()">{{ exporting() ? 'Preparing the backup…' : 'Download a backup' }}</button>
        @if (exportedAt(); as at) { <span class="note note--ok" role="status">Exported {{ at | date: 'd MMM yyyy, HH:mm' }}.</span> }
        @if (exportProblem(); as p) { <span class="note note--bad" role="alert">{{ p }}</span> }
      </div>
    </section>

    <section class="panel danger" id="delete-portfolio">
      <h2 class="panel__title">Delete the portfolio</h2>
      <p class="note">Deleting removes, for good:</p>
      <ul class="gone">
        <li>every piece of work, drafts and the bin included</li>
        <li>all feedback and testimonials</li>
        <li>share links, and the record of who opened them</li>
        <li>pages, throughlines, themes, presets and redirects</li>
        <li>the site, SEO and notification settings</li>
        <li>assistant conversations and visit statistics</li>
      </ul>
      <p class="note">Your media library stays: it belongs to your account, not the portfolio. There is no bin for this - download a backup first if you may want any of it.</p>
      @if (!open()) {
        <div class="actions"><button class="button button--danger" type="button" (click)="open.set(true)">Delete the portfolio…</button></div>
      } @else {
        <label class="field"><span class="field__label">Type <strong>{{ slug() }}</strong> to confirm</span>
          <input class="input input--mono" autocomplete="off" spellcheck="false" autofocus [value]="typed()" (input)="typed.set(asInput($event).value)" /></label>
        <div class="actions">
          <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy() || typed().trim() !== slug()">{{ busy() ? 'Deleting…' : 'Yes, delete ' + slug() + ' and everything in it' }}</button>
          <button class="button button--quiet" type="button" (click)="open.set(false); typed.set(''); problem.set(null)" [disabled]="busy()">Keep it</button>
        </div>
      }
      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      @if (deleted()) { <p class="note note--ok" role="status">The portfolio is deleted.</p> }
    </section>
  `,
  styles: `
    :host { display: grid; gap: var(--folio-space-4); }
    .danger { border-color: color-mix(in oklab, var(--folio-accent) 40%, var(--folio-border)); }
    .gone { margin: 0; padding-inline-start: 1.2em; font-size: var(--folio-step--1); display: grid; gap: var(--folio-space-1); }
  `
})
export class DeletePanel {
  private readonly api = inject(PortfolioApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  readonly portfolioId = input.required<string>();
  readonly slug = input.required<string>();

  readonly open = signal(false);
  readonly typed = signal('');
  readonly busy = signal(false);
  readonly deleted = signal(false);
  readonly problem = signal<string | null>(null);

  readonly exporting = signal(false);
  readonly exportedAt = signal<string | null>(null);
  readonly exportProblem = signal<string | null>(null);

  async remove(): Promise<void> {
    if (this.typed().trim() !== this.slug() || this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.api.delete(this.portfolioId()));
      this.deleted.set(true);
      await this.session.refreshPortfolio();
      // The screen this panel sits on describes a portfolio that is gone, so the confirmation
      // travels with the owner to the next one.
      await this.router.navigate(['/admin/portfolio/new'], { queryParams: { deleted: 1 } });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.code === 'network.unavailable' ? 'The server could not be reached; nothing was deleted. Try again.'
        : p.detail || p.title || 'The portfolio could not be deleted. Try again.');
    } finally { this.busy.set(false); }
  }

  async download(): Promise<void> {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.exportProblem.set(null);
    try {
      const data = await firstValueFrom(this.api.export(this.portfolioId()));
      const at = data.exportedAt || new Date().toISOString();
      const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }));
      const a = document.createElement('a');
      a.href = url;
      // 2026-10-08T14-03-22: sortable, and legal in a file name on every system.
      a.download = `${this.slug()}-backup-${at.slice(0, 19).replace(/:/g, '-')}.json`;
      a.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      this.exportedAt.set(at);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.exportProblem.set(p.detail || p.title || 'The backup could not be made. Try again.');
    } finally { this.exporting.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
