import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, Discipline, PortfolioAdmin } from '../admin-api';
import { AdminSession } from '../admin-session';
import { MediaPicker } from '../shared/media-picker';
import {
  CvDraft, CvResult, EMPLOYMENT_TYPES, Education, Experience, SKILL_LEVELS, SKILL_TIERS, StudioApi, problemText
} from './studio-api';
import { AdminEnums } from '../shared/enums';

type ProfileKey = 'fullName' | 'headline' | 'bio' | 'location';
type Section = 'profile' | 'experience' | 'education' | 'skills';

/**
 * A CV in, a draft of the profile out, and nothing written until the owner says yes.
 *
 * The upload is a PDF sent as a form post; the API reads it and answers a draft - the profile
 * lines, the experience, the education, the skills - with what read it and anything it was
 * unsure of. The draft is shown beside what the portfolio holds now, and every field of it is
 * editable, because the confirm route writes the draft "corrected or not" and correcting it
 * here is cheaper than correcting the site afterwards.
 *
 * Each part is written only if ticked. The profile lines are merged - a line left empty keeps
 * the current value - but experience, education and skills each replace the current list
 * whole, so the screen says how many entries would go before the owner confirms. Skills that
 * the taxonomy lacks are created as technologies, and the result says how many.
 */
@Component({
  selector: 'folio-admin-cv-import',
  imports: [MediaPicker, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Import a CV</h1>
          <p class="screen__lead">Read a PDF into a draft, check it against what the site says now, then write the parts you choose.</p>
        </div>
      </header>

      <section class="panel">
        <label class="field"><span class="field__label">CV <em>PDF</em></span>
          <input class="input" type="file" accept="application/pdf,.pdf" (change)="choose(asInput($event))" /></label>
        <div class="actions">
          <button class="button" type="button" (click)="read()" [disabled]="busy() || !file()">Read it</button>
          @if (busy() && !draft()) { <span class="note">Reading…</span> }
          @if (readError(); as e) { <span class="note note--bad" role="alert">@if (e.code) { <code>{{ e.code }}</code> · } {{ e.text }}</span> }
        </div>
      </section>

      @if (loadError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }

      @if (draft(); as d) {
        <p class="note">Read by {{ d.readBy }}.</p>
        @if (d.warnings.length) {
          <ul class="note note--bad warnings">@for (w of d.warnings; track $index) { <li>{{ w }}</li> }</ul>
        }

        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Profile</h2>
            <label class="check"><input type="checkbox" [checked]="pick().profile" (change)="setPick('profile', asInput($event).checked)" /> Write these lines</label>
          </div>
          <p class="field__help">An empty line keeps what the site says now.</p>
          <table class="table">
            <thead><tr><th>Field</th><th>Now</th><th>From the CV</th></tr></thead>
            <tbody>
              @for (f of profileFields; track f.key) {
                <tr [class.changed]="changed(f.key)">
                  <td>{{ f.label }}</td>
                  <td class="now">{{ current(f.key) || '—' }}</td>
                  <td>
                    @if (f.key === 'bio') {
                      <textarea class="input input--area" rows="4" [value]="d[f.key] ?? ''" (input)="setProfile(f.key, asArea($event).value)"></textarea>
                    } @else {
                      <input class="input" [value]="d[f.key] ?? ''" (input)="setProfile(f.key, asInput($event).value)" />
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </section>

        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Experience</h2>
            <label class="check"><input type="checkbox" [checked]="pick().experience" (change)="setPick('experience', asInput($event).checked)" /> Replace the {{ now()?.experience?.length ?? 0 }} current entries with these {{ d.experience.length }}</label>
          </div>
          <details><summary class="note">Now: {{ now()?.experience?.length ?? 0 }} entries</summary>
            <ul class="now-list">@for (x of now()?.experience ?? []; track $index) { <li>{{ x.role }} · {{ x.company }} · {{ x.start }}–{{ x.end || 'now' }}</li> }</ul>
          </details>
          @for (x of d.experience; track $index; let i = $index) {
            <div class="entry">
              <div class="row row--2">
                <label class="field"><span class="field__label">Role</span><input class="input" [value]="x.role" (input)="setExperience(i, 'role', asInput($event).value)" /></label>
                <label class="field"><span class="field__label">Company</span><input class="input" [value]="x.company" (input)="setExperience(i, 'company', asInput($event).value)" /></label>
              </div>
              <div class="row row--3">
                <label class="field"><span class="field__label">Kind</span>
                  <select class="input" [value]="x.type" (change)="setExperience(i, 'type', asSelect($event).value)">
                    @for (t of employmentTypes; track t) { <option [value]="t" [selected]="t === x.type">{{ t }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">From</span><input class="input" type="date" [value]="x.start" (input)="setExperience(i, 'start', asInput($event).value)" /></label>
                <label class="field"><span class="field__label">To <em>empty is now</em></span><input class="input" type="date" [value]="x.end ?? ''" (input)="setExperience(i, 'end', asInput($event).value || null)" /></label>
              </div>
              <label class="field"><span class="field__label">Company site</span><input class="input" type="url" [value]="x.companyUrl ?? ''" (input)="setExperience(i, 'companyUrl', asInput($event).value || null)" /></label>
              <label class="field"><span class="field__label">Summary</span><textarea class="input input--area" rows="3" [value]="x.summary ?? ''" (input)="setExperience(i, 'summary', asArea($event).value || null)"></textarea></label>
              <label class="field"><span class="field__label">Highlights <em>one per line</em></span><textarea class="input input--area" rows="3" [value]="x.highlights.join('\\n')" (input)="setExperience(i, 'highlights', lines(asArea($event).value))"></textarea></label>
              @if (disciplines().length) {
                <div class="actions">@for (dd of disciplines(); track dd.id) {
                  <label class="check"><input type="checkbox" [checked]="(x.disciplineIds ?? []).includes(dd.id)" (change)="toggleDiscipline('experience', i, dd.id)" /> {{ dd.name }}</label>
                }</div>
              }
              <folio-media-picker [value]="x.logoId ?? null" label="Company logo" (picked)="setExperience(i, 'logoId', $event?.id ?? null)" />
              <div class="actions"><button class="button button--danger" type="button" (click)="removeEntry('experience', i)">Leave this one out</button></div>
            </div>
          } @empty { <p class="empty">The CV gave no experience.</p> }
          <div class="actions"><button class="button button--quiet" type="button" (click)="addExperience()">Add an entry</button></div>
        </section>

        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Education</h2>
            <label class="check"><input type="checkbox" [checked]="pick().education" (change)="setPick('education', asInput($event).checked)" /> Replace the {{ now()?.education?.length ?? 0 }} current entries with these {{ d.education.length }}</label>
          </div>
          <details><summary class="note">Now: {{ now()?.education?.length ?? 0 }} entries</summary>
            <ul class="now-list">@for (x of now()?.education ?? []; track $index) { <li>{{ x.program }} · {{ x.institution }} · {{ x.start }}–{{ x.end || 'now' }}</li> }</ul>
          </details>
          @for (x of d.education; track $index; let i = $index) {
            <div class="entry">
              <div class="row row--2">
                <label class="field"><span class="field__label">Institution</span><input class="input" [value]="x.institution" (input)="setEducation(i, 'institution', asInput($event).value)" /></label>
                <label class="field"><span class="field__label">Programme</span><input class="input" [value]="x.program" (input)="setEducation(i, 'program', asInput($event).value)" /></label>
              </div>
              <div class="row row--2">
                <label class="field"><span class="field__label">From</span><input class="input" type="date" [value]="x.start" (input)="setEducation(i, 'start', asInput($event).value)" /></label>
                <label class="field"><span class="field__label">To <em>empty is now</em></span><input class="input" type="date" [value]="x.end ?? ''" (input)="setEducation(i, 'end', asInput($event).value || null)" /></label>
              </div>
              <label class="field"><span class="field__label">Description</span><textarea class="input input--area" rows="3" [value]="x.description ?? ''" (input)="setEducation(i, 'description', asArea($event).value || null)"></textarea></label>
              @if (disciplines().length) {
                <div class="actions">@for (dd of disciplines(); track dd.id) {
                  <label class="check"><input type="checkbox" [checked]="(x.disciplineIds ?? []).includes(dd.id)" (change)="toggleDiscipline('education', i, dd.id)" /> {{ dd.name }}</label>
                }</div>
              }
              <folio-media-picker [value]="x.logoId ?? null" label="Institution logo" (picked)="setEducation(i, 'logoId', $event?.id ?? null)" />
              <div class="actions"><button class="button button--danger" type="button" (click)="removeEntry('education', i)">Leave this one out</button></div>
            </div>
          } @empty { <p class="empty">The CV gave no education.</p> }
          <div class="actions"><button class="button button--quiet" type="button" (click)="addEducation()">Add an entry</button></div>
        </section>

        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Skills</h2>
            <label class="check"><input type="checkbox" [checked]="pick().skills" (change)="setPick('skills', asInput($event).checked)" /> Replace the {{ now()?.skills?.length ?? 0 }} current skills with these {{ d.skills.length }}</label>
          </div>
          <p class="field__help">Now: {{ currentSkills() || 'none' }}. Names the taxonomy lacks become new technologies, filed under Other.</p>
          @if (d.skills.length) {
            <table class="table">
              <thead><tr><th>Name</th><th>Tier</th><th>Level</th><th></th></tr></thead>
              <tbody>
                @for (s of d.skills; track $index; let i = $index) {
                  <tr>
                    <td><input class="input" [value]="s.name" (input)="setSkill(i, 'name', asInput($event).value)" aria-label="Skill name" /></td>
                    <td><select class="input" [value]="s.tier" (change)="setSkill(i, 'tier', asSelect($event).value)" aria-label="Tier">
                      @for (t of tiers; track t) { <option [value]="t" [selected]="t === s.tier">{{ t }}</option> }</select></td>
                    <td><select class="input" [value]="s.level ?? ''" (change)="setSkill(i, 'level', asSelect($event).value || null)" aria-label="Level">
                      <option value="" [selected]="!s.level">—</option>
                      @for (l of levels; track l) { <option [value]="l" [selected]="l === s.level">{{ l }}</option> }</select></td>
                    <td><button class="button button--danger" type="button" (click)="removeEntry('skills', i)">Leave out</button></td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <p class="empty">The CV gave no skills.</p> }
          <div class="actions"><button class="button button--quiet" type="button" (click)="addSkill()">Add a skill</button></div>
        </section>

        <div class="actions">
          <button class="button" type="button" (click)="confirm()" [disabled]="busy() || !anything()">Write the ticked parts</button>
          <button class="button button--quiet" type="button" (click)="discard()" [disabled]="busy()">Discard the draft</button>
          @if (confirmError(); as e) { <span class="note note--bad" role="alert">@if (e.code) { <code>{{ e.code }}</code> · } {{ e.text }}</span> }
        </div>
      }

      @if (result(); as r) {
        <p class="note note--ok" role="status">
          Written. Profile {{ r.profileUpdated ? 'updated' : 'unchanged' }}; {{ r.experience }} experience, {{ r.education }} education and
          {{ r.skills }} skills entries; {{ r.technologiesCreated }} new technologies. <a routerLink="/admin/profile">See the profile</a>
        </p>
      }
    </div>
  `,
  styles: `
    .warnings { margin: 0; padding-inline-start: 1.2em; }
    .entry { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .now { color: var(--folio-text-muted); white-space: pre-wrap; max-inline-size: 22rem; }
    tr.changed td:first-child { font-weight: 500; }
    tr.changed td:first-child::after { content: ' · changes'; color: var(--folio-accent); font-weight: 400; }
    .now-list { margin: var(--folio-space-2) 0 0; padding-inline-start: 1.2em; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class CvImport {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get employmentTypes() { return this.enums.values('EmploymentType', EMPLOYMENT_TYPES); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get tiers() { return this.enums.values('SkillTier', SKILL_TIERS); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get levels() { return this.enums.values('SkillLevel', SKILL_LEVELS); }
  readonly profileFields: { key: ProfileKey; label: string }[] = [
    { key: 'fullName', label: 'Name' }, { key: 'headline', label: 'Headline' }, { key: 'location', label: 'Where' }, { key: 'bio', label: 'Bio' }
  ];

  readonly file = signal<File | null>(null);
  readonly draft = signal<CvDraft | null>(null);
  readonly portfolio = signal<PortfolioAdmin | null>(null);
  readonly disciplines = signal<Discipline[]>([]);
  readonly pick = signal<Record<Section, boolean>>({ profile: true, experience: true, education: true, skills: true });
  readonly busy = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly readError = signal<{ text: string; code?: string } | null>(null);
  readonly confirmError = signal<{ text: string; code?: string } | null>(null);
  readonly result = signal<CvResult | null>(null);

  readonly now = computed(() => this.portfolio()?.content ?? null);
  readonly currentSkills = computed(() => (this.now()?.skills ?? []).map(s => s.technologyName ?? '').filter(Boolean).join(', '));
  readonly anything = computed(() => {
    const d = this.draft(), p = this.pick();
    if (!d) return false;
    return (p.profile && [d.fullName, d.headline, d.bio, d.location].some(v => v != null))
      || (p.experience && d.experience.length > 0) || (p.education && d.education.length > 0) || (p.skills && d.skills.length > 0);
  });

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.loadCurrent(p.id);
    });
  }

  private async loadCurrent(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const [portfolio, disciplines] = await Promise.all([firstValueFrom(this.admin.portfolio(id)), firstValueFrom(this.admin.disciplines())]);
      this.portfolio.set(portfolio);
      this.disciplines.set(disciplines);
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  choose(input: HTMLInputElement): void {
    this.file.set(input.files?.[0] ?? null);
    this.readError.set(null);
  }

  async read(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const file = this.file();
    if (!id || !file) return;
    this.busy.set(true);
    this.readError.set(null);
    this.result.set(null);
    this.draft.set(null);
    try {
      const d = await firstValueFrom(this.api.importCv(id, file));
      this.draft.set(d);
      this.pick.set({
        profile: [d.fullName, d.headline, d.bio, d.location].some(v => v != null),
        experience: d.experience.length > 0, education: d.education.length > 0, skills: d.skills.length > 0
      });
    } catch (e) {
      this.readError.set({ text: problemText(e), code: (e as Partial<ApiProblem>).code });
    } finally {
      this.busy.set(false);
    }
  }

  async confirm(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const draft = this.draft();
    if (!id || !draft) return;
    const p = this.pick();
    this.busy.set(true);
    this.confirmError.set(null);
    try {
      const r = await firstValueFrom(this.api.confirmCv(id, {
        draft: clean(draft), profile: p.profile, experience: p.experience, education: p.education, skills: p.skills
      }));
      this.result.set(r);
      this.draft.set(null);
      await this.loadCurrent(id);
    } catch (e) {
      this.confirmError.set({ text: problemText(e), code: (e as Partial<ApiProblem>).code });
    } finally {
      this.busy.set(false);
    }
  }

  discard(): void {
    this.draft.set(null);
    this.confirmError.set(null);
  }

  current(key: ProfileKey): string { return this.now()?.[key] ?? ''; }
  changed(key: ProfileKey): boolean {
    const v = this.draft()?.[key];
    return v != null && v !== '' && v !== this.current(key);
  }

  setPick(section: Section, on: boolean): void { this.pick.update(p => ({ ...p, [section]: on })); }

  setProfile(key: ProfileKey, value: string): void {
    this.patch(d => ({ ...d, [key]: value === '' ? null : value }));
  }

  setExperience<K extends keyof Experience>(i: number, key: K, value: Experience[K]): void {
    this.patch(d => ({ ...d, experience: d.experience.map((x, j) => (j === i ? { ...x, [key]: value } : x)) }));
  }

  setEducation<K extends keyof Education>(i: number, key: K, value: Education[K]): void {
    this.patch(d => ({ ...d, education: d.education.map((x, j) => (j === i ? { ...x, [key]: value } : x)) }));
  }

  setSkill(i: number, key: 'name' | 'tier' | 'level', value: string | null): void {
    this.patch(d => ({ ...d, skills: d.skills.map((x, j) => (j === i ? { ...x, [key]: value } : x)) }));
  }

  toggleDiscipline(list: 'experience' | 'education', i: number, id: string): void {
    const flip = (ids: string[] | null | undefined) => {
      const set = ids ?? [];
      return set.includes(id) ? set.filter(x => x !== id) : [...set, id];
    };
    if (list === 'experience') this.setExperience(i, 'disciplineIds', flip(this.draft()?.experience[i]?.disciplineIds));
    else this.setEducation(i, 'disciplineIds', flip(this.draft()?.education[i]?.disciplineIds));
  }

  removeEntry(list: 'experience' | 'education' | 'skills', i: number): void {
    this.patch(d => ({ ...d, [list]: (d[list] as unknown[]).filter((_, j) => j !== i) }) as CvDraft);
  }

  addExperience(): void {
    this.patch(d => ({ ...d, experience: [...d.experience, { role: '', company: '', start: '', end: null, type: 'FullTime', summary: null, highlights: [], companyUrl: null, disciplineIds: [], logoId: null }] }));
  }

  addEducation(): void {
    this.patch(d => ({ ...d, education: [...d.education, { institution: '', program: '', start: '', end: null, description: null, disciplineIds: [], logoId: null }] }));
  }

  addSkill(): void {
    this.patch(d => ({ ...d, skills: [...d.skills, { name: '', tier: 'Secondary', level: null }] }));
  }

  /** Kept as typed, blank lines and all, so the textarea is not rewritten under the cursor; cleaned on confirm. */
  lines(text: string): string[] { return text.split('\n'); }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private patch(change: (d: CvDraft) => CvDraft): void {
    this.draft.update(d => (d ? change(d) : d));
  }
}

/** What goes to the API: blank highlight lines dropped, profile lines trimmed, empty ones kept as none. */
function clean(d: CvDraft): CvDraft {
  const line = (v: string | null | undefined) => (v && v.trim() ? v.trim() : null);
  return {
    ...d,
    fullName: line(d.fullName), headline: line(d.headline), bio: line(d.bio), location: line(d.location),
    experience: d.experience.map(x => ({ ...x, highlights: x.highlights.map(h => h.trim()).filter(Boolean) }))
  };
}
