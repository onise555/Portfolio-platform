import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { EMPLOYMENT } from '../../public/sections/labels';
import type { PortfolioAdmin } from '../admin-api';
import { MediaPicker } from '../shared/media-picker';
import type { Experience, Technology } from './history-api';
import { ChipOption, ChipPicker } from '../shared/chip-picker';
import { DisciplineChecks, HISTORY_STYLES, LoadState, RowTools, SaveBar } from './history-parts';
import { RowErrors, date, lines, longest, nullable, only, range, required, webUrl } from './list-editor';
import { PortfolioListEditor } from './portfolio-list';

import { SectionTabs } from '../shared/section-tabs';
interface JobRow {
  key: number;
  role: string;
  company: string;
  start: string;
  end: string;
  type: string;
  summary: string;
  /** One highlight per line, as typed; split on the way out. */
  highlights: string;
  companyUrl: string;
  /** Where it was: "Tbilisi", "Remote". */
  location: string;
  /** The tools it was done with, in the order chosen: the tags under the row on About. */
  technologyIds: string[];
  disciplineIds: string[];
  logoId: string | null;
}

/**
 * The jobs: what the CV's timeline and the Experience section print, newest at the top unless
 * the owner orders them otherwise - the order here is the order on the page.
 *
 * Each row is a whole entry of `ExperienceDto`. The end date left empty means "to now", which
 * is how the domain reads an open range. Highlights are typed one per line, because that is how
 * they read, and sent as the list the API keeps. The company's logo is picked from the media
 * library - this is where a company gets its real mark instead of its initial - and the
 * practices say which faces of the portfolio the job belongs to, so a link narrowed to one
 * practice does not print the others' history underneath.
 */
@Component({
  selector: 'folio-admin-experience',
  imports: [SectionTabs, RowTools, DisciplineChecks, LoadState, SaveBar, MediaPicker, ChipPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: HISTORY_STYLES,
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Experience</h1>
          <p class="screen__lead">The jobs, in the order the page shows them; a new job is added at the top. An empty end date reads as "now".</p>
        </div>
      </header>
      <folio-admin-tabs />
      <folio-load-state [editor]="this" />

      @if (phase() === 'ready') {
        <ol class="entries">
          @for (r of rows(); track r.key; let i = $index) {
            <li class="entry" [class.entry--open]="isOpen(r.key)" [attr.data-entry]="r.key">
              <div class="entry__head">
                <button type="button" class="entry__name" (click)="toggle(r.key)" [attr.aria-expanded]="isOpen(r.key)"><span class="entry__n">{{ i + 1 }}</span><span class="entry__words"><b>{{ r.role || 'New job' }}{{ r.company ? ' · ' + r.company : '' }}</b>@if (meta(r); as m) { <small>{{ m }}</small> }</span>@if (flagged(i)) { <span class="entry__flag">Needs a look</span> }</button>
                <folio-row-tools [editor]="this" [index]="i" [key]="r.key" />
              </div>
              @if (isOpen(r.key)) {
              <div class="entry__body entry__body--split">
                <div class="entry__main">
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Role</span>
                      <input class="input" [value]="r.role" (input)="patch(i, { role: val($event) })" maxlength="100" required />
                      @if (err(i, 'role'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">Company</span>
                      <input class="input" [value]="r.company" (input)="patch(i, { company: val($event) })" maxlength="100" required />
                      @if (err(i, 'company'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                  <div class="row row--3">
                    <label class="field"><span class="field__label">Type</span>
                      <select class="input" [value]="r.type" (change)="patch(i, { type: val($event) })">
                        @for (t of types; track t.value) { <option [value]="t.value" [selected]="t.value === r.type">{{ t.label }}</option> }
                      </select></label>
                    <label class="field"><span class="field__label">Start</span>
                      <input class="input" type="date" [value]="r.start" (input)="patch(i, { start: val($event) })" required />
                      @if (err(i, 'start'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">End <em>empty = now</em></span>
                      <input class="input" type="date" [value]="r.end" (input)="patch(i, { end: val($event) })" [min]="r.start" />
                      @if (err(i, 'end'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Company website <em>optional</em></span>
                      <input class="input" type="url" inputmode="url" [value]="r.companyUrl" (input)="patch(i, { companyUrl: val($event) })" placeholder="https://" />
                      @if (err(i, 'companyUrl'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">Where <em>optional - a city, or Remote</em></span>
                      <input class="input" [value]="r.location" (input)="patch(i, { location: val($event) })" maxlength="100" placeholder="Tbilisi" />
                      @if (err(i, 'location'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                  <div class="field"><span class="field__label">Tools <em>optional - at most {{ maxTools }}; the tags under the job on About, in this order</em></span>
                    <folio-chip-picker [options]="techOptions()" [value]="r.technologyIds" [marks]="true" [max]="maxTools"
                      [label]="'Tools for ' + (r.role || 'this job')" empty="No tools named." (changed)="patch(i, { technologyIds: $event })" />
                    @if (err(i, 'technologyIds'); as e) { <p class="field-error">{{ e }}</p> }</div>
                  <label class="field"><span class="field__label">Summary <em>{{ r.summary.length }} / 500</em></span>
                    <textarea class="input input--area" rows="3" [value]="r.summary" (input)="patch(i, { summary: val($event) })" maxlength="500"></textarea>
                    @if (err(i, 'summary'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  <label class="field"><span class="field__label">Highlights <em>one per line - {{ count(r.highlights) }} of at most 8, 200 characters each</em></span>
                    <textarea class="input input--area" rows="4" [value]="r.highlights" (input)="patch(i, { highlights: val($event) })"></textarea>
                    @if (err(i, 'highlights'); as e) { <p class="field-error">{{ e }}</p> }</label>
                </div>
                <div class="entry__side">
                  <div class="field"><span class="field__label">Logo <em>from the media library</em></span>
                    <folio-media-picker [value]="r.logoId" [label]="'Logo for ' + (r.company || 'this company')" (picked)="patch(i, { logoId: $event?.id ?? null })" /></div>
                  <folio-discipline-checks [disciplines]="disciplines()" [value]="r.disciplineIds" (changed)="patch(i, { disciplineIds: $event })" />
                </div>
              </div>
              }
            </li>
          } @empty {
            <li class="empty">No jobs yet. Add your current or most recent one first.</li>
          }
        </ol>
        <folio-save-bar [editor]="this" label="the experience" />
      }
    </div>
  `
})
export class ExperienceEditor extends PortfolioListEditor<Experience, JobRow> {
  readonly max = 20;
  readonly noun = 'job';
  readonly plural = 'jobs';
  readonly types = Object.entries(EMPLOYMENT).map(([value, label]) => ({ value, label }));
  /** ExperienceEntry.MaxTechnologies: a row's tags, not its whole stack. */
  readonly maxTools = 12;

  /** The shared vocabulary, for the tools a job names. */
  readonly technologies = signal<Technology[]>([]);
  readonly techOptions = computed<ChipOption[]>(() =>
    this.technologies().map(t => ({ id: t.id, name: t.name, icon: t.icon ?? null, note: t.category })));

  protected override async prepare(): Promise<void> {
    await super.prepare();
    this.technologies.set(await firstValueFrom(this.history.technologies()));
  }

  override meta(r: JobRow): string {
    const when = r.start ? `${r.start.slice(0, 7)} – ${r.end ? r.end.slice(0, 7) : 'now'}` : '';
    return [this.types.find(t => t.value === r.type)?.label, when].filter(Boolean).join(' · ');
  }

  protected pick(c: PortfolioAdmin['content']): Experience[] { return c.experience; }

  /** Newest first is how a CV reads, so a new job goes to the top, where the page will show it. */
  override add(): void {
    if (this.full()) return;
    super.add();
    this.rows.update(r => [r[r.length - 1], ...r.slice(0, -1)]);
  }

  protected persist(portfolioId: string, entries: Experience[]): Promise<void> {
    return firstValueFrom(this.history.replaceExperience(portfolioId, entries));
  }

  protected toRow(d: Experience): Omit<JobRow, 'key'> {
    return {
      role: d.role, company: d.company, start: d.start, end: d.end ?? '', type: d.type,
      summary: d.summary ?? '', highlights: (d.highlights ?? []).join('\n'), companyUrl: d.companyUrl ?? '',
      location: d.location ?? '', technologyIds: [...(d.technologyIds ?? [])],
      disciplineIds: [...(d.disciplineIds ?? [])], logoId: d.logoId ?? null
    };
  }

  protected toDto(r: JobRow): Experience {
    return {
      role: r.role.trim(), company: r.company.trim(), start: r.start, end: r.end || null, type: r.type,
      summary: nullable(r.summary), highlights: lines(r.highlights), companyUrl: nullable(r.companyUrl),
      location: nullable(r.location), technologyIds: r.technologyIds,
      disciplineIds: r.disciplineIds, logoId: r.logoId
    };
  }

  protected blank(): Omit<JobRow, 'key'> {
    return { role: '', company: '', start: '', end: '', type: 'FullTime', summary: '', highlights: '', companyUrl: '', location: '', technologyIds: [], disciplineIds: [], logoId: null };
  }

  protected check(r: JobRow): RowErrors {
    const points = lines(r.highlights);
    return only({
      role: required(r.role, 100, 'Role'),
      company: required(r.company, 100, 'Company'),
      start: date(r.start, 'Start'),
      end: range(r.start, r.end),
      summary: longest(r.summary, 500, 'Summary'),
      highlights: points.length > 8 ? 'At most 8 highlights.'
        : points.some(p => p.length > 200) ? 'Each highlight is at most 200 characters.' : undefined,
      companyUrl: webUrl(r.companyUrl),
      location: longest(r.location, 100, 'Where'),
      technologyIds: r.technologyIds.length > this.maxTools ? `At most ${this.maxTools} tools.` : undefined
    });
  }

  count(text: string): number { return lines(text).length; }
}
