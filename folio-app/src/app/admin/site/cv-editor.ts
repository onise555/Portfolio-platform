import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable, firstValueFrom, forkJoin } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Certificate, Discipline, Education, Experience, LanguageEntry, MediaAsset, Skill, SiteApi, Technology, WorkItemSummary, reason, remote } from './site-api';

const EMPLOYMENT = ['FullTime', 'PartTime', 'Freelance', 'Contract', 'Internship', 'SelfEmployed'];
const TIERS = ['Primary', 'Secondary'];
const LEVELS = ['Learning', 'Familiar', 'Proficient', 'Advanced', 'Expert'];
const PROFICIENCY = ['Basic', 'Conversational', 'Professional', 'Fluent', 'Native'];

/**
 * The CV: where the owner has worked and studied, what they hold, what they speak, and the
 * skills - each a technology from the vocabulary with a tier, a level and the pieces that prove
 * it. Five lists, each re-sent whole to its own route; order is position. The profile and the
 * faces are the profile editor's; this is the rest of what `/cv` prints.
 */
@Component({
  selector: 'folio-site-cv',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">CV</h1>
          <p class="screen__lead">Experience, education, certificates, languages and skills. Each list is saved on its own, in the order shown. <a routerLink="/admin/settings">Back to the settings</a>.</p>
        </div>
      </header>

      @switch (data().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          <!-- Experience -->
          <section class="panel">
            <div class="screen__head"><h2 class="panel__title">Experience</h2><button class="button button--quiet" type="button" (click)="addExperience()">Add a role</button></div>
            @for (x of experience(); track $index; let i = $index) {
              <div class="entry">
                <div class="row row--2">
                  <label class="field"><span class="field__label">Role</span><input class="input" [value]="x.role" (input)="setExperience(i, 'role', asInput($event).value)" required /></label>
                  <label class="field"><span class="field__label">Company</span><input class="input" [value]="x.company" (input)="setExperience(i, 'company', asInput($event).value)" required /></label>
                </div>
                <div class="row row--3">
                  <label class="field"><span class="field__label">Kind</span>
                    <select class="input" [value]="x.type" (change)="setExperience(i, 'type', asInput($event).value)">@for (t of employment; track t) { <option [value]="t" [selected]="t === (x.type)">{{ t }}</option> }</select></label>
                  <label class="field"><span class="field__label">From</span><input class="input" type="date" [value]="x.start" (change)="setExperience(i, 'start', asInput($event).value)" required /></label>
                  <label class="field"><span class="field__label">To <em>empty means still there</em></span><input class="input" type="date" [value]="x.end ?? ''" (change)="setExperience(i, 'end', asInput($event).value || null)" /></label>
                </div>
                <label class="field"><span class="field__label">Summary</span><input class="input" [value]="x.summary ?? ''" (input)="setExperience(i, 'summary', asInput($event).value || null)" /></label>
                <label class="field"><span class="field__label">Highlights <em>one per line</em></span><textarea class="input input--area" rows="3" [value]="x.highlights.join('\n')" (input)="setExperience(i, 'highlights', splitLines(asInput($event).value))"></textarea></label>
                <div class="row row--2">
                  <label class="field"><span class="field__label">Company website</span><input class="input" type="url" [value]="x.companyUrl ?? ''" (input)="setExperience(i, 'companyUrl', asInput($event).value || null)" /></label>
                  <label class="field"><span class="field__label">Logo</span>
                    <select class="input" [value]="x.logoId ?? ''" (change)="setExperience(i, 'logoId', asInput($event).value || null)"><option value="" [selected]="'' === (x.logoId ?? '')">None</option>@for (m of images(); track m.id) { <option [value]="m.id" [selected]="m.id === (x.logoId ?? '')">{{ m.altText || m.storageKey }}</option> }</select></label>
                </div>
                <div class="field"><span class="field__label">Practices</span><div class="actions">
                  @for (d of disciplines(); track d.id) { <label class="check"><input type="checkbox" [checked]="(x.disciplineIds ?? []).includes(d.id)" (change)="setExperience(i, 'disciplineIds', toggled(x.disciplineIds, d.id))" /> {{ d.name }}</label> }
                </div></div>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="experience.set(moved(experience(), i, -1))" [disabled]="i === 0">Up</button>
                  <button class="button button--quiet" type="button" (click)="experience.set(moved(experience(), i, 1))" [disabled]="i === experience().length - 1">Down</button>
                  <button class="button button--danger" type="button" (click)="experience.set(without(experience(), i))">Remove</button>
                </div>
              </div>
            } @empty { <p class="note">No roles yet.</p> }
            <div class="actions">
              <button class="button" type="button" (click)="save('experience', api.setExperience(portfolioId(), experience()))" [disabled]="busy() === 'experience'">Save the experience</button>
              @if (notes()['experience']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Education -->
          <section class="panel">
            <div class="screen__head"><h2 class="panel__title">Education</h2><button class="button button--quiet" type="button" (click)="addEducation()">Add a programme</button></div>
            @for (x of education(); track $index; let i = $index) {
              <div class="entry">
                <div class="row row--2">
                  <label class="field"><span class="field__label">Institution</span><input class="input" [value]="x.institution" (input)="setEducation(i, 'institution', asInput($event).value)" required /></label>
                  <label class="field"><span class="field__label">Programme</span><input class="input" [value]="x.program" (input)="setEducation(i, 'program', asInput($event).value)" required /></label>
                </div>
                <div class="row row--3">
                  <label class="field"><span class="field__label">From</span><input class="input" type="date" [value]="x.start" (change)="setEducation(i, 'start', asInput($event).value)" required /></label>
                  <label class="field"><span class="field__label">To</span><input class="input" type="date" [value]="x.end ?? ''" (change)="setEducation(i, 'end', asInput($event).value || null)" /></label>
                  <label class="field"><span class="field__label">Logo</span>
                    <select class="input" [value]="x.logoId ?? ''" (change)="setEducation(i, 'logoId', asInput($event).value || null)"><option value="" [selected]="'' === (x.logoId ?? '')">None</option>@for (m of images(); track m.id) { <option [value]="m.id" [selected]="m.id === (x.logoId ?? '')">{{ m.altText || m.storageKey }}</option> }</select></label>
                </div>
                <label class="field"><span class="field__label">Description</span><input class="input" [value]="x.description ?? ''" (input)="setEducation(i, 'description', asInput($event).value || null)" /></label>
                <div class="field"><span class="field__label">Practices</span><div class="actions">
                  @for (d of disciplines(); track d.id) { <label class="check"><input type="checkbox" [checked]="(x.disciplineIds ?? []).includes(d.id)" (change)="setEducation(i, 'disciplineIds', toggled(x.disciplineIds, d.id))" /> {{ d.name }}</label> }
                </div></div>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="education.set(moved(education(), i, -1))" [disabled]="i === 0">Up</button>
                  <button class="button button--quiet" type="button" (click)="education.set(moved(education(), i, 1))" [disabled]="i === education().length - 1">Down</button>
                  <button class="button button--danger" type="button" (click)="education.set(without(education(), i))">Remove</button>
                </div>
              </div>
            } @empty { <p class="note">Nothing yet.</p> }
            <div class="actions">
              <button class="button" type="button" (click)="save('education', api.setEducation(portfolioId(), education()))" [disabled]="busy() === 'education'">Save the education</button>
              @if (notes()['education']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Certificates -->
          <section class="panel">
            <div class="screen__head"><h2 class="panel__title">Certificates</h2><button class="button button--quiet" type="button" (click)="addCertificate()">Add a certificate</button></div>
            @for (x of certificates(); track $index; let i = $index) {
              <div class="entry">
                <div class="row row--3">
                  <label class="field"><span class="field__label">Title</span><input class="input" [value]="x.title" (input)="setCertificate(i, 'title', asInput($event).value)" required /></label>
                  <label class="field"><span class="field__label">Issuer</span><input class="input" [value]="x.issuer" (input)="setCertificate(i, 'issuer', asInput($event).value)" required /></label>
                  <label class="field"><span class="field__label">Issued on</span><input class="input" type="date" [value]="x.issuedOn" (change)="setCertificate(i, 'issuedOn', asInput($event).value)" required /></label>
                </div>
                <div class="row row--2">
                  <label class="field"><span class="field__label">Credential address</span><input class="input" type="url" [value]="x.credentialUrl ?? ''" (input)="setCertificate(i, 'credentialUrl', asInput($event).value || null)" /></label>
                  <label class="field"><span class="field__label">Picture</span>
                    <select class="input" [value]="x.imageId ?? ''" (change)="setCertificate(i, 'imageId', asInput($event).value || null)"><option value="" [selected]="'' === (x.imageId ?? '')">None</option>@for (m of images(); track m.id) { <option [value]="m.id" [selected]="m.id === (x.imageId ?? '')">{{ m.altText || m.storageKey }}</option> }</select></label>
                </div>
                <div class="field"><span class="field__label">Practices</span><div class="actions">
                  @for (d of disciplines(); track d.id) { <label class="check"><input type="checkbox" [checked]="(x.disciplineIds ?? []).includes(d.id)" (change)="setCertificate(i, 'disciplineIds', toggled(x.disciplineIds, d.id))" /> {{ d.name }}</label> }
                </div></div>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="certificates.set(moved(certificates(), i, -1))" [disabled]="i === 0">Up</button>
                  <button class="button button--quiet" type="button" (click)="certificates.set(moved(certificates(), i, 1))" [disabled]="i === certificates().length - 1">Down</button>
                  <button class="button button--danger" type="button" (click)="certificates.set(without(certificates(), i))">Remove</button>
                </div>
              </div>
            } @empty { <p class="note">Nothing yet.</p> }
            <div class="actions">
              <button class="button" type="button" (click)="save('certificates', api.setCertificates(portfolioId(), certificates()))" [disabled]="busy() === 'certificates'">Save the certificates</button>
              @if (notes()['certificates']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Languages -->
          <section class="panel">
            <div class="screen__head"><h2 class="panel__title">Languages</h2><button class="button button--quiet" type="button" (click)="addLanguage()">Add a language</button></div>
            @for (x of languages(); track $index; let i = $index) {
              <div class="row row--3">
                <label class="field"><span class="field__label">Language</span><input class="input" [value]="x.name" (input)="setLanguage(i, 'name', asInput($event).value)" required /></label>
                <label class="field"><span class="field__label">Proficiency</span>
                  <select class="input" [value]="x.proficiency" (change)="setLanguage(i, 'proficiency', asInput($event).value)">@for (p of proficiency; track p) { <option [value]="p" [selected]="p === (x.proficiency)">{{ p }}</option> }</select></label>
                <div class="field"><span class="field__label">&nbsp;</span><span class="actions">
                  <button class="button button--quiet" type="button" (click)="languages.set(moved(languages(), i, -1))" [disabled]="i === 0">Up</button>
                  <button class="button button--quiet" type="button" (click)="languages.set(moved(languages(), i, 1))" [disabled]="i === languages().length - 1">Down</button>
                  <button class="button button--danger" type="button" (click)="languages.set(without(languages(), i))">Remove</button></span></div>
              </div>
            } @empty { <p class="note">Nothing yet.</p> }
            <div class="actions">
              <button class="button" type="button" (click)="save('languages', api.setLanguages(portfolioId(), languages()))" [disabled]="busy() === 'languages'">Save the languages</button>
              @if (notes()['languages']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Skills -->
          <section class="panel">
            <div class="screen__head"><h2 class="panel__title">Skills</h2><button class="button button--quiet" type="button" (click)="addSkill()" [disabled]="!technologies().length">Add a skill</button></div>
            <p class="note">Each skill is a technology from the vocabulary. The site shows the level as a word, never as a bar.</p>
            @for (x of skills(); track $index; let i = $index) {
              <div class="entry">
                <div class="row row--3">
                  <label class="field"><span class="field__label">Technology</span>
                    <select class="input" [value]="x.technologyId" (change)="setSkill(i, 'technologyId', asInput($event).value)">@for (t of technologies(); track t.id) { <option [value]="t.id" [selected]="t.id === (x.technologyId)">{{ t.name }}</option> }</select></label>
                  <label class="field"><span class="field__label">Tier</span>
                    <select class="input" [value]="x.tier" (change)="setSkill(i, 'tier', asInput($event).value)">@for (t of tiers; track t) { <option [value]="t" [selected]="t === (x.tier)">{{ t }}</option> }</select></label>
                  <label class="field"><span class="field__label">Level</span>
                    <select class="input" [value]="x.level ?? ''" (change)="setSkill(i, 'level', asInput($event).value || null)"><option value="" [selected]="'' === (x.level ?? '')">Unsaid</option>@for (l of levels; track l) { <option [value]="l" [selected]="l === (x.level ?? '')">{{ l }}</option> }</select></label>
                </div>
                <label class="field"><span class="field__label">Note</span><input class="input" [value]="x.note ?? ''" (input)="setSkill(i, 'note', asInput($event).value || null)" /></label>
                <div class="field"><span class="field__label">Practices</span><div class="actions">
                  @for (d of disciplines(); track d.id) { <label class="check"><input type="checkbox" [checked]="(x.disciplineIds ?? []).includes(d.id)" (change)="setSkill(i, 'disciplineIds', toggled(x.disciplineIds, d.id))" /> {{ d.name }}</label> }
                </div></div>
                <div class="field"><span class="field__label">Proved by</span><div class="actions">
                  @for (w of work(); track w.id) { <label class="check"><input type="checkbox" [checked]="(x.evidence ?? []).includes(w.id)" (change)="setSkill(i, 'evidence', toggled(x.evidence, w.id))" /> {{ w.title }}</label> }
                </div></div>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="skills.set(moved(skills(), i, -1))" [disabled]="i === 0">Up</button>
                  <button class="button button--quiet" type="button" (click)="skills.set(moved(skills(), i, 1))" [disabled]="i === skills().length - 1">Down</button>
                  <button class="button button--danger" type="button" (click)="skills.set(without(skills(), i))">Remove</button>
                </div>
              </div>
            } @empty { <p class="note">No skills yet.</p> }
            <div class="actions">
              <button class="button" type="button" (click)="save('skills', api.setSkills(portfolioId(), skills()))" [disabled]="busy() === 'skills'">Save the skills</button>
              @if (notes()['skills']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>
        }
      }
    </div>
  `,
  styles: `.entry { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }`
})
export class CvEditor {
  readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  readonly employment = EMPLOYMENT;
  readonly tiers = TIERS;
  readonly levels = LEVELS;
  readonly proficiency = PROFICIENCY;

  private readonly source = remote(() => {
    const p = this.session.portfolio();
    return p ? forkJoin({ admin: this.api.portfolio(p.id), work: this.api.work(p.id), media: this.api.media(), disciplines: this.api.disciplines(), technologies: this.api.technologies() }) : null;
  });
  readonly data = this.source.value;
  readonly problem = computed(() => { const r = this.data(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly work = computed<WorkItemSummary[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.work : []; });
  readonly images = computed<MediaAsset[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.media.filter(m => m.kind !== 'Video') : []; });
  readonly disciplines = computed<Discipline[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.disciplines : []; });
  readonly technologies = computed<Technology[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.technologies : []; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  readonly experience = signal<Experience[]>([]);
  readonly education = signal<Education[]>([]);
  readonly certificates = signal<Certificate[]>([]);
  readonly languages = signal<LanguageEntry[]>([]);
  readonly skills = signal<Skill[]>([]);

  constructor() {
    effect(() => {
      const r = this.data();
      if (r.state !== 'ready') return;
      const c = r.data.admin.content;
      untracked(() => {
        this.experience.set(c.experience.map(x => ({ ...x, highlights: [...x.highlights], disciplineIds: [...(x.disciplineIds ?? [])] })));
        this.education.set(c.education.map(x => ({ ...x, disciplineIds: [...(x.disciplineIds ?? [])] })));
        this.certificates.set(c.certificates.map(x => ({ ...x, disciplineIds: [...(x.disciplineIds ?? [])] })));
        this.languages.set(c.languages.map(x => ({ ...x })));
        this.skills.set(c.skills.map(x => ({ technologyId: x.technologyId, tier: x.tier, level: x.level ?? null, note: x.note ?? null, disciplineIds: [...(x.disciplineIds ?? [])], evidence: [...(x.evidence ?? [])] })));
      });
    });
  }

  reload(): void { this.source.reload(); }
  portfolioId(): string { return this.session.portfolio()?.id ?? ''; }

  addExperience(): void { this.experience.update(l => [...l, { role: '', company: '', start: '', end: null, type: 'FullTime', summary: null, highlights: [], companyUrl: null, disciplineIds: [], logoId: null }]); }
  addEducation(): void { this.education.update(l => [...l, { institution: '', program: '', start: '', end: null, description: null, disciplineIds: [], logoId: null }]); }
  addCertificate(): void { this.certificates.update(l => [...l, { title: '', issuer: '', issuedOn: '', credentialUrl: null, imageId: null, disciplineIds: [] }]); }
  addLanguage(): void { this.languages.update(l => [...l, { name: '', proficiency: 'Professional' }]); }
  addSkill(): void { this.skills.update(l => [...l, { technologyId: this.technologies()[0]?.id ?? '', tier: 'Secondary', level: 'Proficient', note: null, disciplineIds: [], evidence: [] }]); }

  setExperience(i: number, key: keyof Experience, value: unknown): void { this.experience.update(l => l.map((x, j) => (j === i ? { ...x, [key]: value } : x))); }
  setEducation(i: number, key: keyof Education, value: unknown): void { this.education.update(l => l.map((x, j) => (j === i ? { ...x, [key]: value } : x))); }
  setCertificate(i: number, key: keyof Certificate, value: unknown): void { this.certificates.update(l => l.map((x, j) => (j === i ? { ...x, [key]: value } : x))); }
  setLanguage(i: number, key: keyof LanguageEntry, value: string): void { this.languages.update(l => l.map((x, j) => (j === i ? { ...x, [key]: value } : x))); }
  setSkill(i: number, key: keyof Skill, value: unknown): void { this.skills.update(l => l.map((x, j) => (j === i ? { ...x, [key]: value } : x))); }

  toggled(ids: string[] | null | undefined, id: string): string[] {
    const set = new Set(ids ?? []);
    set.has(id) ? set.delete(id) : set.add(id);
    return [...set];
  }
  moved<T>(list: T[], i: number, by: number): T[] {
    const j = i + by;
    if (j < 0 || j >= list.length) return list;
    const next = [...list];
    [next[i], next[j]] = [next[j], next[i]];
    return next;
  }
  without<T>(list: T[], i: number): T[] { return list.filter((_, j) => j !== i); }
  splitLines(s: string): string[] { return s.split('\n').map(l => l.trim()).filter(Boolean); }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  async save(key: string, call: Observable<void>): Promise<void> {
    this.busy.set(key);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try {
      await firstValueFrom(call);
      this.reload();
      this.notes.update(n => ({ ...n, [key]: 'Saved.' }));
    } catch (e) {
      this.notes.update(n => ({ ...n, [key]: reason(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
