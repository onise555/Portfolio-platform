import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { CvDraft, CvEducation, CvExperience, CvImportResult, CvSkill, Discipline, EMPLOYMENT_TYPES, RepositoryDraft, RepositoryImportResult, SKILL_LEVELS, SKILL_TIERS, SystemApi } from './system-api';

/**
 * Two ways in that are not typing: a PDF CV read into the profile, and a GitHub repository read
 * into a piece. Both come back as a draft first - every field editable, the reader's warnings
 * beside it - and nothing is written until Confirm. The CV's four parts are confirmed each on
 * its own switch; the repository draft takes the disciplines the piece belongs to.
 */
@Component({
  selector: 'folio-admin-imports',
  imports: [RouterLink, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Imports</h1>
          <p class="screen__lead">A CV into the profile, a repository into a piece. You see the draft and correct it; nothing is written until you confirm.</p>
        </div>
      </header>

      <section class="panel">
        <h2 class="panel__title">CV</h2>
        @if (!cv()) {
          <p class="note">A PDF with real text; a scan has nothing to read.</p>
          <div class="actions">
            <label class="button">
              {{ busy() ? 'Reading…' : 'Choose a PDF' }}
              <input type="file" accept="application/pdf,.pdf" hidden (change)="readCv($event)" [disabled]="busy()" />
            </label>
            @if (cvNote(); as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
          </div>
        } @else if (cv(); as d) {
          <p class="note">Read by {{ d.readBy }}. @if (d.warnings.length) { The reader was unsure about: }</p>
          @if (d.warnings.length) {
            <ul class="warnings">@for (w of d.warnings; track $index) { <li>{{ w }}</li> }</ul>
          }

          <h3 class="sub"><label class="check"><input type="checkbox" [checked]="take().profile" (change)="toggle('profile')" /> Profile</label></h3>
          <div class="row row--2">
            <label class="field"><span class="field__label">Full name</span><input class="input" [value]="d.fullName ?? ''" (input)="cvPatch({ fullName: val($event) })" /></label>
            <label class="field"><span class="field__label">Headline</span><input class="input" [value]="d.headline ?? ''" (input)="cvPatch({ headline: val($event) })" /></label>
            <label class="field"><span class="field__label">Location</span><input class="input" [value]="d.location ?? ''" (input)="cvPatch({ location: val($event) })" /></label>
          </div>
          <label class="field"><span class="field__label">Bio</span><textarea class="input input--area" rows="4" [value]="d.bio ?? ''" (input)="cvPatch({ bio: val($event) })"></textarea></label>

          <h3 class="sub"><label class="check"><input type="checkbox" [checked]="take().experience" (change)="toggle('experience')" /> Experience <em>{{ d.experience.length }}</em></label></h3>
          @for (x of d.experience; track $index; let i = $index) {
            <div class="entry">
              <div class="row row--2">
                <label class="field"><span class="field__label">Role</span><input class="input" [value]="x.role" (input)="exp(i, { role: val($event) })" /></label>
                <label class="field"><span class="field__label">Company</span><input class="input" [value]="x.company" (input)="exp(i, { company: val($event) })" /></label>
                <label class="field"><span class="field__label">Start</span><input class="input" type="date" [value]="x.start" (input)="exp(i, { start: val($event) })" /></label>
                <label class="field"><span class="field__label">End <em>empty while current</em></span><input class="input" type="date" [value]="x.end ?? ''" (input)="exp(i, { end: val($event) || null })" /></label>
                <label class="field"><span class="field__label">Type</span>
                  <select class="input" [value]="x.type" (change)="exp(i, { type: val($event) })">@for (t of types; track t) { <option [value]="t" [selected]="t === x.type">{{ t }}</option> }</select>
                </label>
                <label class="field"><span class="field__label">Company URL</span><input class="input" type="url" [value]="x.companyUrl ?? ''" (input)="exp(i, { companyUrl: val($event) || null })" /></label>
              </div>
              <label class="field"><span class="field__label">Summary</span><textarea class="input input--area" rows="2" [value]="x.summary ?? ''" (input)="exp(i, { summary: val($event) || null })"></textarea></label>
              <label class="field"><span class="field__label">Highlights <em>one per line</em></span><textarea class="input input--area" rows="3" [value]="x.highlights.join('\\n')" (input)="exp(i, { highlights: lines(val($event)) })"></textarea></label>
              <div class="actions"><button class="button button--quiet" type="button" (click)="dropExp(i)">Remove this entry</button></div>
            </div>
          } @empty { <p class="empty">No experience was read.</p> }

          <h3 class="sub"><label class="check"><input type="checkbox" [checked]="take().education" (change)="toggle('education')" /> Education <em>{{ d.education.length }}</em></label></h3>
          @for (x of d.education; track $index; let i = $index) {
            <div class="entry">
              <div class="row row--2">
                <label class="field"><span class="field__label">Institution</span><input class="input" [value]="x.institution" (input)="edu(i, { institution: val($event) })" /></label>
                <label class="field"><span class="field__label">Program</span><input class="input" [value]="x.program" (input)="edu(i, { program: val($event) })" /></label>
                <label class="field"><span class="field__label">Start</span><input class="input" type="date" [value]="x.start" (input)="edu(i, { start: val($event) })" /></label>
                <label class="field"><span class="field__label">End</span><input class="input" type="date" [value]="x.end ?? ''" (input)="edu(i, { end: val($event) || null })" /></label>
              </div>
              <label class="field"><span class="field__label">Description</span><textarea class="input input--area" rows="2" [value]="x.description ?? ''" (input)="edu(i, { description: val($event) || null })"></textarea></label>
              <div class="actions"><button class="button button--quiet" type="button" (click)="dropEdu(i)">Remove this entry</button></div>
            </div>
          } @empty { <p class="empty">No education was read.</p> }

          <h3 class="sub"><label class="check"><input type="checkbox" [checked]="take().skills" (change)="toggle('skills')" /> Skills <em>{{ d.skills.length }}, created in the taxonomy where missing</em></label></h3>
          @if (d.skills.length) {
            <table class="table">
              <thead><tr><th>Name</th><th>Tier</th><th>Level</th><th></th></tr></thead>
              <tbody>
                @for (s of d.skills; track $index; let i = $index) {
                  <tr>
                    <td><input class="input" [value]="s.name" (input)="skill(i, { name: val($event) })" aria-label="Skill name" /></td>
                    <td><select class="input" (change)="skill(i, { tier: val($event) })" aria-label="Tier">@for (t of tiers; track t) { <option [value]="t" [selected]="t === s.tier">{{ t }}</option> }</select></td>
                    <td><select class="input" (change)="skill(i, { level: val($event) || null })" aria-label="Level"><option value="" [selected]="!s.level">—</option>@for (l of levels; track l) { <option [value]="l" [selected]="l === s.level">{{ l }}</option> }</select></td>
                    <td><button class="button button--quiet" type="button" (click)="dropSkill(i)">Remove</button></td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <p class="empty">No skills were read.</p> }

          <div class="actions">
            <button class="button" type="button" (click)="confirmCv()" [disabled]="busy() || !anyTaken()">{{ busy() ? 'Writing…' : 'Confirm the import' }}</button>
            <button class="button button--quiet" type="button" (click)="cv.set(null)" [disabled]="busy()">Discard the draft</button>
            @if (cvNote(); as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
          </div>
        }
        @if (cvResult(); as r) {
          <p class="note note--ok" role="status">
            Written: profile {{ r.profileUpdated ? 'updated' : 'left alone' }}; {{ r.experience }} experience, {{ r.education }} education, {{ r.skills }} skills, {{ r.technologiesCreated }} technologies created.
            <a routerLink="/admin/profile">Open the profile</a>
          </p>
        }
      </section>

      <section class="panel">
        <h2 class="panel__title">Repository</h2>
        @if (!repo()) {
          <p class="note">A public GitHub repository: the name, the description, the languages and the README become the draft.</p>
          <form class="actions" (submit)="readRepo($event)">
            <label class="field grow">
              <span class="field__label">Repository URL</span>
              <input class="input" type="url" [value]="repoUrl()" (input)="repoUrl.set(val($event))" placeholder="https://github.com/owner/name" required />
            </label>
            <button class="button" type="submit" [disabled]="busy() || !repoUrl().trim()">{{ busy() ? 'Reading…' : 'Read the repository' }}</button>
          </form>
          @if (repoNote(); as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
        } @else if (repo(); as d) {
          <p class="note">{{ d.stars }} stars, {{ d.forks }} forks@if (d.pushedAt) {, last push {{ d.pushedAt.slice(0, 10) }}}. <a [href]="d.repositoryUrl" target="_blank" rel="noopener">{{ d.repositoryUrl }}</a></p>
          @if (d.warnings.length) {
            <ul class="warnings">@for (w of d.warnings; track $index) { <li>{{ w }}</li> }</ul>
          }
          <div class="row row--2">
            <label class="field"><span class="field__label">Title</span><input class="input" [value]="d.title" (input)="repoPatch({ title: val($event) })" /></label>
            <label class="field"><span class="field__label">Slug</span><input class="input input--mono" [value]="d.slug" (input)="repoPatch({ slug: val($event) })" /></label>
            <label class="field"><span class="field__label">Start</span><input class="input" type="date" [value]="d.start" (input)="repoPatch({ start: val($event) })" /></label>
            <label class="field"><span class="field__label">Live URL <em>optional</em></span><input class="input" type="url" [value]="d.liveUrl ?? ''" (input)="repoPatch({ liveUrl: val($event) || null })" /></label>
          </div>
          <label class="field"><span class="field__label">Summary</span><textarea class="input input--area" rows="2" [value]="d.summary" (input)="repoPatch({ summary: val($event) })"></textarea></label>
          <label class="field"><span class="field__label">Technologies <em>comma separated</em></span><input class="input" [value]="d.technologies.join(', ')" (input)="repoPatch({ technologies: csv(val($event)) })" /></label>
          <label class="field"><span class="field__label">Body <em>the README, as the first block</em></span><textarea class="input input--area input--mono" rows="10" [value]="d.body ?? ''" (input)="repoPatch({ body: val($event) || null })"></textarea></label>

          <fieldset class="field disciplines">
            <legend class="field__label">Disciplines</legend>
            <folio-remote-note [remote]="disciplines()" what="the disciplines" (retry)="loadDisciplines()" />
            @if (ready(disciplines()); as list) {
              <div class="checks">
                @for (x of list; track x.id) {
                  <label class="check"><input type="checkbox" [checked]="chosen().includes(x.id)" (change)="toggleDiscipline(x.id)" /> {{ x.name }}</label>
                } @empty { <span class="empty">No disciplines yet; the piece can take them later.</span> }
              </div>
            }
          </fieldset>

          <div class="actions">
            <button class="button" type="button" (click)="confirmRepo()" [disabled]="busy()">{{ busy() ? 'Creating…' : 'Create the piece' }}</button>
            <button class="button button--quiet" type="button" (click)="repo.set(null)" [disabled]="busy()">Discard the draft</button>
            @if (repoNote(); as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
          </div>
        }
        @if (repoResult(); as r) {
          <p class="note note--ok" role="status">
            Created /work/{{ r.slug }} with {{ r.blocks }} block{{ r.blocks === 1 ? '' : 's' }} and {{ r.technologies }} technologies ({{ r.technologiesCreated }} new).
            <a [routerLink]="['/admin/work', r.workItemId]">Open the piece</a>
          </p>
        }
      </section>
    </div>
  `,
  styles: `
    .sub { font-size: var(--folio-step-0); margin: var(--folio-space-2) 0 0; }
    .sub .check { font-size: inherit; font-weight: 600; }
    .sub em { font-style: normal; font-weight: 400; color: var(--folio-text-muted); margin-inline-start: 0.35em; }
    .entry { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .warnings { margin: 0; padding-inline-start: 1.2em; color: var(--folio-accent); font-size: var(--folio-step--1); }
    .grow { flex: 1 1 20rem; }
    .disciplines { border: 0; padding: 0; margin: 0; }
    .checks { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); }
    .check { min-block-size: 44px; }
    .check input { inline-size: 18px; block-size: 18px; }
    .check:has(input:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .table .input { min-block-size: 40px; }
    label.button input { display: none; }
    label.button:has(input:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Imports {
  private readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);
  private readonly portfolioId = this.session.portfolio()?.id ?? '';

  readonly ready = ready;
  readonly types = EMPLOYMENT_TYPES;
  readonly tiers = SKILL_TIERS;
  readonly levels = SKILL_LEVELS;
  readonly busy = signal(false);

  // --- the CV
  readonly cv = signal<CvDraft | null>(null);
  readonly take = signal({ profile: true, experience: true, education: true, skills: true });
  readonly cvNote = signal('');
  readonly cvResult = signal<CvImportResult | null>(null);

  // --- the repository
  readonly repoUrl = signal('');
  readonly repo = signal<RepositoryDraft | null>(null);
  readonly chosen = signal<string[]>([]);
  readonly disciplines = signal<Remote<Discipline[]>>(loading);
  readonly repoNote = signal('');
  readonly repoResult = signal<RepositoryImportResult | null>(null);

  constructor() {
    this.loadDisciplines();
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  lines(s: string): string[] { return s.split('\n').map(x => x.trim()).filter(Boolean); }
  csv(s: string): string[] { return s.split(',').map(x => x.trim()).filter(Boolean); }
  anyTaken(): boolean { const t = this.take(); return t.profile || t.experience || t.education || t.skills; }

  // --- CV -------------------------------------------------------------------------------------

  async readCv(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.busy.set(true);
    this.cvNote.set('');
    this.cvResult.set(null);
    try {
      this.cv.set(await firstValueFrom(this.api.importCv(this.portfolioId, file)));
      this.take.set({ profile: true, experience: true, education: true, skills: true });
    } catch (err) {
      this.cvNote.set(say(err));
    } finally {
      this.busy.set(false);
    }
  }
  toggle(part: 'profile' | 'experience' | 'education' | 'skills'): void {
    this.take.update(t => ({ ...t, [part]: !t[part] }));
  }
  cvPatch(change: Partial<CvDraft>): void { this.cv.update(d => (d ? { ...d, ...change } : d)); }
  exp(i: number, change: Partial<CvExperience>): void {
    this.cv.update(d => (d ? { ...d, experience: d.experience.map((x, j) => (j === i ? { ...x, ...change } : x)) } : d));
  }
  dropExp(i: number): void { this.cv.update(d => (d ? { ...d, experience: d.experience.filter((_, j) => j !== i) } : d)); }
  edu(i: number, change: Partial<CvEducation>): void {
    this.cv.update(d => (d ? { ...d, education: d.education.map((x, j) => (j === i ? { ...x, ...change } : x)) } : d));
  }
  dropEdu(i: number): void { this.cv.update(d => (d ? { ...d, education: d.education.filter((_, j) => j !== i) } : d)); }
  skill(i: number, change: Partial<CvSkill>): void {
    this.cv.update(d => (d ? { ...d, skills: d.skills.map((x, j) => (j === i ? { ...x, ...change } : x)) } : d));
  }
  dropSkill(i: number): void { this.cv.update(d => (d ? { ...d, skills: d.skills.filter((_, j) => j !== i) } : d)); }

  async confirmCv(): Promise<void> {
    const draft = this.cv();
    if (!draft) return;
    this.busy.set(true);
    this.cvNote.set('');
    try {
      const r = await firstValueFrom(this.api.confirmCv(this.portfolioId, { draft, ...this.take() }));
      this.cvResult.set(r);
      this.cv.set(null);
    } catch (err) {
      this.cvNote.set(say(err));
    } finally {
      this.busy.set(false);
    }
  }

  // --- repository -----------------------------------------------------------------------------

  loadDisciplines(): void { void load(this.disciplines, this.api.disciplines()); }

  async readRepo(e: Event): Promise<void> {
    e.preventDefault();
    this.busy.set(true);
    this.repoNote.set('');
    this.repoResult.set(null);
    try {
      this.repo.set(await firstValueFrom(this.api.draftFromRepository(this.portfolioId, this.repoUrl().trim())));
      this.chosen.set([]);
    } catch (err) {
      this.repoNote.set(say(err));
    } finally {
      this.busy.set(false);
    }
  }
  repoPatch(change: Partial<RepositoryDraft>): void { this.repo.update(d => (d ? { ...d, ...change } : d)); }
  toggleDiscipline(id: string): void {
    this.chosen.update(c => (c.includes(id) ? c.filter(x => x !== id) : [...c, id]));
  }
  async confirmRepo(): Promise<void> {
    const draft = this.repo();
    if (!draft) return;
    this.busy.set(true);
    this.repoNote.set('');
    try {
      const r = await firstValueFrom(this.api.confirmRepository(this.portfolioId, { draft, disciplineIds: this.chosen() }));
      this.repoResult.set(r);
      this.repo.set(null);
      this.repoUrl.set('');
    } catch (err) {
      this.repoNote.set(say(err));
    } finally {
      this.busy.set(false);
    }
  }
}
