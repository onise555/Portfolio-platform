import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { PortfolioApi } from './portfolio-api';

/**
 * The danger zone: deleting the portfolio. It cascades - every piece, every piece of feedback,
 * every share link and theme - and there is no bin for it, so it is not one click: the owner
 * types the portfolio's address first, and the button only wakes when it matches. The export -
 * everything held, as one JSON file - is offered right here, before anything else.
 */
@Component({
  selector: 'folio-portfolio-delete',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel danger">
      <h2 class="panel__title">Delete the portfolio</h2>
      <p class="note">Everything goes with it: the work, the feedback, the share links, the themes. There is no bin for this. Download the export first if you may want any of it.</p>
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="download()" [disabled]="busy()">Download everything as JSON</button>
        @if (!open()) { <button class="button button--danger" type="button" (click)="open.set(true)">Delete the portfolio…</button> }
      </div>
      @if (open()) {
        <label class="field"><span class="field__label">Type <strong>{{ slug() }}</strong> to confirm</span>
          <input class="input input--mono" autocomplete="off" spellcheck="false" [value]="typed()" (input)="typed.set(asInput($event).value)" /></label>
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
        <div class="actions">
          <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy() || typed().trim() !== slug()">Yes, delete {{ slug() }} and everything in it</button>
          <button class="button button--quiet" type="button" (click)="open.set(false); typed.set('')">Keep it</button>
        </div>
      }
    </section>
  `,
  styles: `.danger { border-color: color-mix(in oklab, var(--folio-accent) 40%, var(--folio-border)); }`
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
  readonly problem = signal<string | null>(null);

  async remove(): Promise<void> {
    if (this.typed().trim() !== this.slug()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.api.delete(this.portfolioId()));
      await this.session.refreshPortfolio();
      await this.router.navigate(['/admin/portfolio/new']);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.detail || p.title || 'The portfolio could not be deleted.');
    } finally { this.busy.set(false); }
  }

  async download(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      const data = await firstValueFrom(this.api.export(this.portfolioId()));
      const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }));
      const a = document.createElement('a');
      a.href = url;
      a.download = `${this.slug()}-export-${new Date().toISOString().slice(0, 10)}.json`;
      a.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.detail || p.title || 'The export could not be read.');
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
