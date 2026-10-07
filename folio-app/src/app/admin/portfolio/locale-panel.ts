import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PortfolioApi } from './portfolio-api';
import { AdminEnums, languageName } from '../shared/enums';

/**
 * The language the portfolio is written in: what the profile, the pages and the sitemap's
 * hreflang call the original, and what a translation is a translation from. Changing it changes
 * no text - existing work keeps the language it was written in. A language the profile is
 * already translated into cannot become the original until that translation is removed, and
 * the panel says so beside the choice rather than after the refusal.
 */
@Component({
  selector: 'folio-portfolio-locale',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Language</h2>
      <p class="note">The site is written in {{ nameOf(current()) }}. Changing it changes no text; each piece keeps the language it was written in.</p>
      <div class="actions">
        <select class="input" style="inline-size:auto" aria-label="Language the portfolio is written in" (change)="choice.set(asSelect($event).value)">
          @for (l of locales(); track l.code) { <option [value]="l.code" [selected]="l.code === choice()">{{ l.name }}</option> }
        </select>
        <button class="button button--quiet" type="button" (click)="save()" [disabled]="busy() || choice() === current() || blocked()">Save the language</button>
        @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
      </div>
      @if (blocked()) { <p class="note note--bad">The profile is translated into {{ nameOf(choice()) }}. Remove that translation under <a routerLink="/admin/translations">Translations</a> first.</p> }
    </section>
  `
})
export class LocalePanel {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(PortfolioApi);

  readonly portfolioId = input.required<string>();
  /** `defaultLocale` as the portfolio read answers it. */
  readonly current = input.required<string>();
  /** The languages the profile is translated into. */
  readonly translations = input<string[]>([]);
  readonly saved = output<void>();

  /** The languages the domain supports, from `/public/enums`, each named in English and in itself. */
  readonly locales = computed(() => this.enums.languages().map(code => ({ code, name: languageName(code) })));
  readonly choice = signal('en');
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly blocked = computed(() => this.choice() !== this.current() && this.translations().includes(this.choice()));

  constructor() { effect(() => this.choice.set(this.current())); }

  nameOf(code: string): string { return languageName(code); }

  async save(): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.setLocale(this.portfolioId(), this.choice()));
      this.note.set({ text: `Now written in ${this.nameOf(this.choice())}.`, bad: false });
      this.saved.emit();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }

  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}
