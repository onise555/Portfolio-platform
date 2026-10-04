import { ChangeDetectionStrategy, Component } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { PROFICIENCY } from '../../public/sections/labels';
import type { PortfolioAdmin } from '../admin-api';
import type { Language } from './history-api';
import { HISTORY_STYLES, HistoryNav, LoadState, RowTools, SaveBar } from './history-parts';
import { RowErrors, only, required } from './list-editor';
import { PortfolioListEditor } from './portfolio-list';

interface LanguageRow {
  key: number;
  name: string;
  proficiency: string;
}

/**
 * The languages the owner speaks and how well. Two fields a row, so each row is one line; the
 * one rule beyond length is the server's - a language is named once, whatever its case - and
 * it is checked here so the owner sees which row repeats.
 */
@Component({
  selector: 'folio-admin-languages',
  imports: [HistoryNav, RowTools, LoadState, SaveBar],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: [HISTORY_STYLES, `
    .lang { display: grid; gap: var(--folio-space-2); align-items: start; }
    @media (min-width: 720px) { .lang { grid-template-columns: 2rem minmax(0, 2fr) minmax(0, 1fr) auto; align-items: center; } }
  `],
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Languages</h1>
          <p class="screen__lead">The languages you work in, in the order the page shows them.</p>
        </div>
      </header>
      <folio-history-nav />
      <folio-load-state [editor]="this" />

      @if (phase() === 'ready') {
        <ol class="entries">
          @for (r of rows(); track r.key; let i = $index) {
            <li class="entry lang">
              <span class="entry__n">{{ i + 1 }}</span>
              <label class="field"><span class="field__label">Language</span>
                <input class="input" [value]="r.name" (input)="patch(i, { name: val($event) })" maxlength="40" required />
                @if (err(i, 'name'); as e) { <p class="field-error">{{ e }}</p> }</label>
              <label class="field"><span class="field__label">How well</span>
                <select class="input" (change)="patch(i, { proficiency: val($event) })">
                  @for (p of levels; track p.value) { <option [value]="p.value" [selected]="p.value === r.proficiency">{{ p.label }}</option> }
                </select></label>
              <folio-row-tools [editor]="this" [index]="i" [key]="r.key" />
            </li>
          } @empty {
            <li class="empty">No languages yet.</li>
          }
        </ol>
        <folio-save-bar [editor]="this" label="the languages" />
      }
    </div>
  `
})
export class LanguagesEditor extends PortfolioListEditor<Language, LanguageRow> {
  readonly max = 10;
  readonly noun = 'language';
  readonly plural = 'languages';
  readonly levels = Object.entries(PROFICIENCY).map(([value, label]) => ({ value, label }));

  protected pick(c: PortfolioAdmin['content']): Language[] { return c.languages; }

  /** A language has no practices; nothing to read beside it. */
  protected override prepare(): Promise<void> { return Promise.resolve(); }

  protected persist(portfolioId: string, entries: Language[]): Promise<void> {
    return firstValueFrom(this.history.replaceLanguages(portfolioId, entries));
  }

  protected toRow(d: Language): Omit<LanguageRow, 'key'> { return { name: d.name, proficiency: d.proficiency }; }
  protected toDto(r: LanguageRow): Language { return { name: r.name.trim(), proficiency: r.proficiency }; }
  protected blank(): Omit<LanguageRow, 'key'> { return { name: '', proficiency: 'Professional' }; }

  protected check(r: LanguageRow, all: readonly LanguageRow[]): RowErrors {
    const name = r.name.trim().toLowerCase();
    const first = all.findIndex(x => x.name.trim().toLowerCase() === name);
    return only({
      name: required(r.name, 40, 'The language') ?? (all[first] !== r ? 'This language is already listed above.' : undefined)
    });
  }
}
