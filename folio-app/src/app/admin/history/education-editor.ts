import { ChangeDetectionStrategy, Component } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { PortfolioAdmin } from '../admin-api';
import { MediaPicker } from '../shared/media-picker';
import type { Education } from './history-api';
import { DisciplineChecks, HISTORY_STYLES, LoadState, RowTools, SaveBar } from './history-parts';
import { RowErrors, date, longest, nullable, only, range, required } from './list-editor';
import { PortfolioListEditor } from './portfolio-list';

import { SectionTabs } from '../shared/section-tabs';
interface SchoolRow {
  key: number;
  institution: string;
  program: string;
  start: string;
  end: string;
  description: string;
  disciplineIds: string[];
  logoId: string | null;
}

/**
 * Schooling: institution, program, the years, a line about it, the school's mark and the
 * practices it qualifies. The same row shape as a job, smaller, because the Education section
 * is the same timeline with fewer words - and the same rule for an empty end date: still going.
 */
@Component({
  selector: 'folio-admin-education',
  imports: [SectionTabs, RowTools, DisciplineChecks, LoadState, SaveBar, MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: HISTORY_STYLES,
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Education</h1>
          <p class="screen__lead">Schools and programs, in the order the page shows them. An empty end date reads as "still studying".</p>
        </div>
      </header>
      <folio-admin-tabs />
      <folio-load-state [editor]="this" />

      @if (phase() === 'ready') {
        <ol class="entries">
          @for (r of rows(); track r.key; let i = $index) {
            <li class="entry" [class.entry--open]="isOpen(r.key)" [attr.data-entry]="r.key">
              <div class="entry__head">
                <button type="button" class="entry__name" (click)="toggle(r.key)" [attr.aria-expanded]="isOpen(r.key)"><span class="entry__n">{{ i + 1 }}</span><span class="entry__words"><b>{{ r.program || 'New entry' }}{{ r.institution ? ' · ' + r.institution : '' }}</b>@if (meta(r); as m) { <small>{{ m }}</small> }</span>@if (flagged(i)) { <span class="entry__flag">Needs a look</span> }</button>
                <folio-row-tools [editor]="this" [index]="i" [key]="r.key" />
              </div>
              @if (isOpen(r.key)) {
              <div class="entry__body entry__body--split">
                <div class="entry__main">
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Institution</span>
                      <input class="input" [value]="r.institution" (input)="patch(i, { institution: val($event) })" maxlength="120" required />
                      @if (err(i, 'institution'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">Program</span>
                      <input class="input" [value]="r.program" (input)="patch(i, { program: val($event) })" maxlength="120" required />
                      @if (err(i, 'program'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Start</span>
                      <input class="input" type="date" [value]="r.start" (input)="patch(i, { start: val($event) })" required />
                      @if (err(i, 'start'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">End <em>empty = still studying</em></span>
                      <input class="input" type="date" [value]="r.end" (input)="patch(i, { end: val($event) })" [min]="r.start" />
                      @if (err(i, 'end'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                  <label class="field"><span class="field__label">Description <em>{{ r.description.length }} / 300</em></span>
                    <textarea class="input input--area" rows="3" [value]="r.description" (input)="patch(i, { description: val($event) })" maxlength="300"></textarea>
                    @if (err(i, 'description'); as e) { <p class="field-error">{{ e }}</p> }</label>
                </div>
                <div class="entry__side">
                  <div class="field"><span class="field__label">Logo <em>from the media library</em></span>
                    <folio-media-picker [value]="r.logoId" [label]="'Logo for ' + (r.institution || 'this institution')" (picked)="patch(i, { logoId: $event?.id ?? null })" /></div>
                  <folio-discipline-checks [disciplines]="disciplines()" [value]="r.disciplineIds" (changed)="patch(i, { disciplineIds: $event })" />
                </div>
              </div>
              }
            </li>
          } @empty {
            <li class="empty">No education yet.</li>
          }
        </ol>
        <folio-save-bar [editor]="this" label="the education" />
      }
    </div>
  `
})
export class EducationEditor extends PortfolioListEditor<Education, SchoolRow> {
  readonly max = 20;
  readonly noun = 'entry';
  readonly plural = 'entries';

  override meta(r: SchoolRow): string {
    return r.start ? `${r.start.slice(0, 7)} – ${r.end ? r.end.slice(0, 7) : 'now'}` : '';
  }

  protected pick(c: PortfolioAdmin['content']): Education[] { return c.education; }

  protected persist(portfolioId: string, entries: Education[]): Promise<void> {
    return firstValueFrom(this.history.replaceEducation(portfolioId, entries));
  }

  protected toRow(d: Education): Omit<SchoolRow, 'key'> {
    return {
      institution: d.institution, program: d.program, start: d.start, end: d.end ?? '',
      description: d.description ?? '', disciplineIds: [...(d.disciplineIds ?? [])], logoId: d.logoId ?? null
    };
  }

  protected toDto(r: SchoolRow): Education {
    return {
      institution: r.institution.trim(), program: r.program.trim(), start: r.start, end: r.end || null,
      description: nullable(r.description), disciplineIds: r.disciplineIds, logoId: r.logoId
    };
  }

  protected blank(): Omit<SchoolRow, 'key'> {
    return { institution: '', program: '', start: '', end: '', description: '', disciplineIds: [], logoId: null };
  }

  protected check(r: SchoolRow): RowErrors {
    return only({
      institution: required(r.institution, 120, 'Institution'),
      program: required(r.program, 120, 'Program'),
      start: date(r.start, 'Start'),
      end: range(r.start, r.end),
      description: longest(r.description, 300, 'Description')
    });
  }
}
