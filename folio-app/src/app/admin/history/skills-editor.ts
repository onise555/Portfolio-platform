import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { Brand } from 'design';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { SKILL_LEVEL, SKILL_TIER } from '../../public/sections/labels';
import type { PortfolioAdmin } from '../admin-api';
import type { Skill, Technology } from './history-api';
import { DisciplineChecks, HISTORY_STYLES, LoadState, RowTools, SaveBar } from './history-parts';
import { RowErrors, longest, only } from './list-editor';
import { PortfolioListEditor } from './portfolio-list';
import { TechnologyPicker } from './technology-picker';

import { SectionTabs } from '../shared/section-tabs';
interface SkillRow {
  key: number;
  technologyId: string | null;
  tier: string;
  /** Empty when the owner states no level. */
  level: string;
  note: string;
  disciplineIds: string[];
  evidence: string[];
  /** What the portfolio said when the technology was picked - shown under the row, never saved. */
  filled?: string;
}

const MAX_EVIDENCE = 5;

/**
 * The curated skills: the technologies the owner puts forward on purpose, at most fifteen,
 * each once. Not a list of everything ever touched - the work items carry that - but the ones
 * the Skills section leads with.
 *
 * Each row names a technology by its mark, a tier (Primary is what the page calls core), an
 * optional level, a note, the practices it was used in and the work that proves it. The
 * evidence is chosen from the owner's own pieces, published or not, and is what a reader can
 * check; the domain makes it mandatory for Advanced and Expert, so the screen says so before the
 * server has to.
 */
@Component({
  selector: 'folio-admin-skills',
  imports: [SectionTabs, RowTools, DisciplineChecks, LoadState, SaveBar, TechnologyPicker, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: [HISTORY_STYLES, `
    .chips { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: var(--folio-space-1); }
    .chip { display: inline-flex; align-items: center; gap: var(--folio-space-1); padding: 0.1em 0.2em 0.1em 0.6em; border: 1px solid var(--folio-border); border-radius: 999px; font-size: var(--folio-step--1); }
    .chip button { font: inherit; line-height: 1; background: none; border: 0; min-inline-size: 24px; min-block-size: 24px; padding: 0 0.3em; display: inline-grid; place-items: center; color: var(--folio-text-muted); cursor: pointer; border-radius: 999px; }
    .chip button:hover { color: var(--folio-text); background: color-mix(in oklab, var(--folio-text) 8%, transparent); }
    .entry__name folio-brand { --brand-size: 22px; }
  `],
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Skills</h1>
          <p class="screen__lead">The technologies the Skills section leads with, in that order. Advanced and Expert need a piece of work behind them.</p>
        </div>
      </header>
      <folio-admin-tabs />
      <folio-load-state [editor]="this" />

      @if (phase() === 'ready') {
        <ol class="entries">
          @for (r of rows(); track r.key; let i = $index) {
            @let tech = techOf(r.technologyId);
            <li class="entry" [class.entry--open]="isOpen(r.key)" [attr.data-entry]="r.key">
              <div class="entry__head">
                <button type="button" class="entry__name" (click)="toggle(r.key)" [attr.aria-expanded]="isOpen(r.key)">
                  <span class="entry__n">{{ i + 1 }}</span>
                  @if (tech) { <folio-brand [icon]="tech.icon ?? null" [name]="tech.name" /> }
                  <span class="entry__words"><b>{{ tech?.name || 'New skill' }}{{ r.level ? ' · ' + levelLabel(r.level) : '' }}</b>@if (meta(r); as m) { <small>{{ m }}</small> }</span>
                @if (flagged(i)) { <span class="entry__flag">Needs a look</span> }</button>
                <folio-row-tools [editor]="this" [index]="i" [key]="r.key" />
              </div>
              @if (isOpen(r.key)) {
              <div class="entry__body entry__body--split">
                <div class="entry__main">
                  <div class="field"><span class="field__label">Technology</span>
                    <folio-technology-picker [technologies]="technologies()" [value]="r.technologyId" [taken]="taken()" [label]="'Technology for skill ' + (i + 1)" [create]="createTechnology" (picked)="picked(i, $event.id)" />
                    @if (err(i, 'technologyId'); as e) { <p class="field-error">{{ e }}</p> }
                    @if (r.filled) { <p class="field__help" role="status">{{ r.filled }}</p> }</div>
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Tier</span>
                      <select class="input" (change)="patch(i, { tier: val($event) })">
                        @for (t of tiers; track t.value) { <option [value]="t.value" [selected]="t.value === r.tier">{{ t.label }}</option> }
                      </select></label>
                    <label class="field"><span class="field__label">Level <em>optional</em></span>
                      <select class="input" (change)="patch(i, { level: val($event) })">
                        <option value="" [selected]="!r.level">Not stated</option>
                        @for (l of levels; track l.value) { <option [value]="l.value" [selected]="l.value === r.level">{{ l.label }}</option> }
                      </select></label>
                  </div>
                  <label class="field"><span class="field__label">Note <em>{{ r.note.length }} / 200</em></span>
                    <input class="input" [value]="r.note" (input)="patch(i, { note: val($event) })" maxlength="200" />
                    @if (err(i, 'note'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  <div class="field">
                    <span class="field__label">Evidence <em>{{ r.evidence.length }} of at most {{ maxEvidence }}{{ needsEvidence(r.level) ? ' - at least one at this level' : '' }}</em></span>
                    @if (r.evidence.length) {
                      <ul class="chips">
                        @for (id of r.evidence; track id) {
                          <li class="chip">{{ workTitle(id) }}<button type="button" (click)="dropEvidence(i, id)" [attr.aria-label]="'Remove ' + workTitle(id) + ' from the evidence'">×</button></li>
                        }
                      </ul>
                    }
                    <select class="input" (change)="addEvidence(i, $event)" [disabled]="r.evidence.length >= maxEvidence || !work().length" [attr.aria-label]="'Add evidence to skill ' + (i + 1)">
                      <option value="" selected>{{ work().length ? 'Add a piece of work…' : 'No work yet to cite' }}</option>
                      @for (w of work(); track w.id) {
                        @if (!r.evidence.includes(w.id)) { <option [value]="w.id">{{ w.title }}{{ w.state === 'Published' ? '' : ' (' + w.state + ')' }}</option> }
                      }
                    </select>
                    @if (err(i, 'evidence'); as e) { <p class="field-error">{{ e }}</p> }
                  </div>
                </div>
                <div class="entry__side">
                  <folio-discipline-checks [disciplines]="disciplines()" [value]="r.disciplineIds" (changed)="patch(i, { disciplineIds: $event })" />
                </div>
              </div>
              }
            </li>
          } @empty {
            <li class="empty">No curated skills yet. The Skills section falls back to what the work uses.</li>
          }
        </ol>
        <folio-save-bar [editor]="this" label="the skills" />
      }
    </div>
  `
})
export class SkillsEditor extends PortfolioListEditor<Skill, SkillRow> {
  readonly max = 15;
  readonly noun = 'skill';
  readonly plural = 'skills';
  readonly maxEvidence = MAX_EVIDENCE;
  readonly tiers = Object.entries(SKILL_TIER).map(([value, label]) => ({ value, label }));
  readonly levels = Object.entries(SKILL_LEVEL).map(([value, label]) => ({ value, label }));

  readonly technologies = signal<Technology[]>([]);

  /** Adds a technology to the shared vocabulary from the picker, and answers it to be chosen. */
  readonly createTechnology = async (name: string, category: string): Promise<Technology | null> => {
    const id = await firstValueFrom(this.history.createTechnology(name, category));
    const all = await firstValueFrom(this.history.technologies());
    this.technologies.set(all);
    return all.find(t => t.id === id) ?? null;
  };
  readonly work = signal<WorkItemSummary[]>([]);
  /** Titles the skills arrived with, for evidence the work list no longer has. */
  private readonly cited = signal<Record<string, string>>({});

  readonly taken = computed(() => this.rows().map(r => r.technologyId));

  override meta(r: SkillRow): string {
    const tier = this.tiers.find(t => t.value === r.tier)?.label;
    const proof = r.evidence.length ? `${r.evidence.length} ${r.evidence.length === 1 ? 'piece' : 'pieces'} of evidence` : 'no evidence yet';
    return [tier, proof].filter(Boolean).join(' · ');
  }

  protected pick(c: PortfolioAdmin['content']): Skill[] {
    const titles: Record<string, string> = {};
    for (const s of c.skills) for (const w of s.evidenceWork ?? []) titles[w.id] = w.title;
    this.cited.set(titles);
    return c.skills;
  }

  protected override async prepare(): Promise<void> {
    const id = this.source();
    const [disciplines, technologies, work] = await Promise.all([
      firstValueFrom(this.admin.disciplines()),
      firstValueFrom(this.history.technologies()),
      id ? this.allWork(id) : Promise.resolve([])
    ]);
    this.disciplines.set(disciplines);
    this.technologies.set(technologies);
    this.work.set(work);
  }

  protected persist(portfolioId: string, entries: Skill[]): Promise<void> {
    return firstValueFrom(this.history.replaceSkills(portfolioId, entries));
  }

  /**
   * A technology picked: the row takes it, and whatever the owner has not filled in yet is filled
   * from the portfolio - the pieces whose code names it as evidence, their practices, a tier and a
   * level the pieces carry. What the owner already chose is never overwritten, and the line under
   * the picker says what was filled from where, so it can be read before it is saved.
   */
  async picked(i: number, technologyId: string): Promise<void> {
    this.patch(i, { technologyId, filled: undefined });
    const portfolioId = this.session.portfolio()?.id;
    if (!portfolioId) return;
    let s;
    try { s = await firstValueFrom(this.history.skillSuggestion(portfolioId, technologyId)); } catch { return; }
    const row = this.rows()[i];
    if (!row || row.technologyId !== technologyId) return;
    const change: Partial<SkillRow> = {};
    if (!row.evidence.length && s.evidence.length) change.evidence = [...s.evidence];
    if (!row.disciplineIds.length && s.disciplineIds.length) change.disciplineIds = [...s.disciplineIds];
    if (!row.level && s.level) change.level = s.level;
    if (row.tier === 'Primary' && !row.evidence.length) change.tier = s.tier;
    const used = s.pieces === 0 ? 'No piece uses it yet' : `Used in ${s.pieces} ${s.pieces === 1 ? 'piece' : 'pieces'}`;
    const jobs = s.jobs.length ? ` and listed on ${s.jobs.join(', ')}` : '';
    const what = Object.keys(change).length ? ' - the evidence, practices, tier and level are filled from them; change what is wrong.' : '.';
    this.patch(i, { ...change, filled: `${used}${jobs}${what}` });
  }

  protected toRow(d: Skill): Omit<SkillRow, 'key'> {
    return {
      technologyId: d.technologyId, tier: d.tier, level: d.level ?? '', note: d.note ?? '',
      disciplineIds: [...(d.disciplineIds ?? [])], evidence: [...(d.evidence ?? [])]
    };
  }

  protected toDto(r: SkillRow): Skill {
    const note = r.note.trim();
    return {
      technologyId: r.technologyId ?? '', tier: r.tier, level: r.level || null, note: note || null,
      disciplineIds: r.disciplineIds, evidence: r.evidence
    };
  }

  protected blank(): Omit<SkillRow, 'key'> {
    return { technologyId: null, tier: 'Primary', level: '', note: '', disciplineIds: [], evidence: [] };
  }

  protected check(r: SkillRow, all: readonly SkillRow[]): RowErrors {
    const first = all.findIndex(x => x.technologyId === r.technologyId);
    return only({
      technologyId: !r.technologyId ? 'Choose a technology.'
        : all[first] !== r ? 'This technology is already a skill above.' : undefined,
      note: longest(r.note, 200, 'The note'),
      evidence: r.evidence.length > MAX_EVIDENCE ? `At most ${MAX_EVIDENCE} pieces of evidence.`
        : this.needsEvidence(r.level) && r.evidence.length === 0
          ? `A skill claimed at ${this.levelLabel(r.level)} must cite at least one piece of work that used it.` : undefined
    });
  }

  techOf(id: string | null): Technology | null {
    return id ? this.technologies().find(t => t.id === id) ?? null : null;
  }

  levelLabel(level: string): string { return SKILL_LEVEL[level] ?? level; }

  /** The domain's rule: the two levels that carry weight have to point at work. */
  needsEvidence(level: string): boolean { return level === 'Advanced' || level === 'Expert'; }

  workTitle(id: string): string {
    return this.work().find(w => w.id === id)?.title ?? this.cited()[id] ?? 'A piece no longer in the list';
  }

  addEvidence(i: number, e: Event): void {
    const select = e.target as HTMLSelectElement;
    const id = select.value;
    select.value = '';
    const row = this.rows()[i];
    if (!id || !row || row.evidence.includes(id) || row.evidence.length >= MAX_EVIDENCE) return;
    this.patch(i, { evidence: [...row.evidence, id] });
  }

  dropEvidence(i: number, id: string): void {
    const row = this.rows()[i];
    if (row) this.patch(i, { evidence: row.evidence.filter(x => x !== id) });
  }

  /** Every piece the owner has, page by page; a skill can cite a draft as well as a published piece. */
  private async allWork(portfolioId: string): Promise<WorkItemSummary[]> {
    const all: WorkItemSummary[] = [];
    for (let page = 1; ; page++) {
      const p = await firstValueFrom(this.admin.work(portfolioId, page, 100));
      all.push(...p.items);
      if (!p.hasNext) return all;
    }
  }
}
