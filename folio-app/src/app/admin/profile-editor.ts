import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { RouterLink } from '@angular/router';
import { ApiProblem, Profession } from '../core/api/models';
import { AdminApi, Discipline, PortfolioAdmin } from './admin-api';
import { AdminSession } from './admin-session';
import { ContactPanel } from './portfolio/contact-panel';
import { MediaPicker } from './shared/media-picker';
import { unsavedGuard } from './shared/unsaved';
import { normaliseSlug } from './site/site-api';

import { SectionTabs } from './shared/section-tabs';
import { Icon } from 'design';
import { AdminConfirm } from './shared/confirm';
import { RowMenu, RowMenuItem } from './shared/ui/row-menu';
type Note = { text: string; bad: boolean } | null;

/** A face as the form edits it: `slugTouched` stops its link name following the title once edited by hand. */
interface FaceDraft extends Profession { slugTouched: boolean; }

const PROFILE_DEFAULTS = { fullName: '', headline: '', bio: '', location: '', availability: 'OpenToBoth', availabilityNote: '', responseTime: '' };
const MAX_FACES = 8;
const MAX_FACE_PRACTICES = 8;

/**
 * The profile and the faces. The profile is what the hero and About read: name, headline,
 * bio, where, whether open, and the portrait, chosen from the library. The faces are the
 * professions - each a title, a headline and the practices it shows, in order, one of them the
 * face Home opens on. Saved as two calls, because the API keeps them as two things; each says
 * beside its own button how it went. Below them, how to reach the owner.
 *
 * Nothing is editable until the record is read - saving the faces before then would send an
 * empty list and delete every one - and leaving with unsaved edits in any panel asks first.
 * An account with no portfolio is sent to make one.
 */
@Component({
  selector: 'folio-admin-profile',
  imports: [SectionTabs, ReactiveFormsModule, RouterLink, MediaPicker, ContactPanel, Icon, RowMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Profile</h1>
          <p class="screen__lead">What the site says about you, the faces it can show, and how to reach you.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (!session.portfolio()) {
        <section class="panel">
          <p class="note">This account has no portfolio yet.</p>
          <div class="actions"><a class="button" routerLink="/admin/portfolio/new">Create the portfolio</a></div>
        </section>
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="retry()">Try again</button></div>
      } @else if (!admin()) {
        <p class="empty">Loading…</p>
      } @else {
      <form class="panel" [formGroup]="profile" (ngSubmit)="saveProfile()" novalidate>
        <h2 class="panel__title">You</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Name</span><input class="input" formControlName="fullName" required /></label>
          <label class="field"><span class="field__label">Where</span><input class="input" formControlName="location" /></label>
        </div>
        <label class="field"><span class="field__label">Headline <em>the one line under the name when no face has its own</em></span><input class="input" formControlName="headline" /></label>
        <label class="field"><span class="field__label">Bio <em>paragraphs, blank line between</em></span><textarea class="input input--area" rows="6" formControlName="bio"></textarea></label>
        <div class="field"><span class="field__label">Portrait</span>
          <folio-media-picker [value]="avatarId()" label="Portrait" (picked)="avatarId.set($event?.id ?? null)" /></div>
        <div class="row row--2">
          <label class="field"><span class="field__label">Availability</span>
            <select class="input" formControlName="availability">
              <option value="OpenToWork">Open to work</option>
              <option value="OpenToFreelance">Open to freelance</option>
              <option value="OpenToBoth">Open to work and freelance</option>
              <option value="Unavailable">Not available</option>
            </select></label>
          <label class="field"><span class="field__label">Availability note <em>"From October 2026"</em></span><input class="input" formControlName="availabilityNote" /></label>
        </div>
        <label class="field"><span class="field__label">How soon you answer <em>"Two days, usually sooner" - Contact lists it under Answers in; empty says nothing</em></span>
          <input class="input" formControlName="responseTime" maxlength="80" /></label>
        <div class="actions">
          <button class="button" type="submit" [disabled]="profile.invalid || !profileDirty() || busy() === 'profile'">Save the profile</button>
          @if (profileDirty()) { <button class="button button--quiet" type="button" (click)="discardProfile()" [disabled]="busy() === 'profile'">Discard changes</button> }
          @if (notes()['profile']; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </div>
      </form>

      <section class="panel">
        <div class="screen__head">
          <h2 class="panel__title">Faces</h2>
          <button class="button button--quiet" type="button" (click)="addFace()" [disabled]="faces().length >= maxFaces">Add a face</button>
        </div>
        <p class="field__help">A face is one way of presenting you - "Backend engineer", "AI filmmaker". Each has its own headline and shows only the
          work in its practices, leading with the first. Visitors switch faces at the top of Home, and a face's link opens the site on it.</p>
        @if (faces().length && !hasDefault()) {
          <p class="note note--bad">No face is marked as the one Home opens on, so Home will open on the first: {{ faces()[0].title || 'the first face' }}.</p>
        }
        @for (f of faces(); track $index; let i = $index, first = $first, last = $last) {
          <div class="face">
            <div class="face__head">
              <strong>{{ f.title || 'New face' }}</strong>
              @if (f.isDefault) { <span class="state state--published">Home opens on this</span> }
              <span class="actions face__acts">
                <button class="ibtn ibtn--small" type="button" (click)="moveFace(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + (f.title || 'this face') + ' up'"><folio-icon name="chevron-up" /></button>
                <button class="ibtn ibtn--small" type="button" (click)="moveFace(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + (f.title || 'this face') + ' down'"><folio-icon name="chevron-down" /></button>
                <folio-row-menu [label]="'Actions for ' + (f.title || 'this face')" [items]="faceMenu(i)" />
              </span>
            </div>
            <div class="row row--2">
              <label class="field"><span class="field__label">Title <em>"Fullstack developer"</em></span>
                <input class="input" [value]="f.title" (input)="setTitle(i, val($event))" maxlength="60" /></label>
              <label class="field"><span class="field__label">Link name <em>from the title until you change it</em></span>
                <input class="input input--mono" [value]="f.slug" (input)="setSlug(i, val($event))" autocomplete="off" spellcheck="false" /></label>
            </div>
            @if (faceProblem(i); as p) { <p class="note note--bad">{{ p }}</p> }
            @else if (f.slug) {
              <p class="field__help">Opens the site on this face: <a [href]="'/?as=' + f.slug" target="_blank" rel="noopener">/?as={{ f.slug }}</a>
                @if (!savedSlugs().includes(f.slug)) { (works once saved) }</p>
            }
            <label class="field"><span class="field__label">Headline <em>under your name when this face is shown</em></span>
              <input class="input" [value]="f.headline ?? ''" (input)="setHeadline(i, val($event))" maxlength="160" /></label>
            <div class="row row--2">
              <label class="field"><span class="field__label">Short name <em>in the face switch when the title does not fit, up to 16</em></span>
                <input class="input" [value]="f.shortLabel ?? ''" (input)="setShortLabel(i, val($event))" maxlength="16" [placeholder]="f.title ? f.title.split(' ')[0] : 'Backend'" /></label>
              <label class="field"><span class="field__label">Speaks to <em>orders the CV and the work for this reader</em></span>
                <select class="input" (change)="setLens(i, val($event))">
                  @for (l of lenses; track l.value) { <option [value]="l.value" [selected]="(f.lens ?? '') === l.value">{{ l.label }}</option> }
                </select></label>
            </div>
            <label class="field"><span class="field__label">About, for this face <em>what About says when this face is shown; empty keeps your profile's bio</em></span>
              <textarea class="input input--area" rows="4" [value]="f.bio ?? ''" (input)="setBio(i, val($event))" maxlength="2000"></textarea>
              @if (f.bio) { <span class="field__help">{{ f.bio.length }} of 2000 characters.</span> }</label>

            <div class="field">
              <span class="field__label">Practices <em>the work this face shows, the first leading</em></span>
              @if (f.disciplineIds.length) {
                <ol class="practices">
                  @for (d of f.disciplineIds; track d; let j = $index, pFirst = $first, pLast = $last) {
                    <li class="practice">
                      <span class="practice__n">{{ j + 1 }}</span>
                      <span class="practice__name">{{ practiceName(d) }}@if (pFirst) { <small>leads</small> }</span>
                      <span class="practice__acts">
                        <button class="ibtn ibtn--small" type="button" (click)="movePractice(i, j, -1)" [disabled]="pFirst" [attr.aria-label]="'Move ' + practiceName(d) + ' up'"><folio-icon name="chevron-up" /></button>
                        <button class="ibtn ibtn--small" type="button" (click)="movePractice(i, j, 1)" [disabled]="pLast" [attr.aria-label]="'Move ' + practiceName(d) + ' down'"><folio-icon name="chevron-down" /></button>
                        <button class="ibtn ibtn--small" type="button" (click)="togglePractice(i, d)" [attr.aria-label]="'Take ' + practiceName(d) + ' out of this face'"><folio-icon name="close" /></button>
                      </span>
                    </li>
                  }
                </ol>
              } @else {
                <p class="note note--bad">A face shows at least one practice.</p>
              }
              @if (unused(f).length && f.disciplineIds.length < maxPractices) {
                <div class="chips" role="group" [attr.aria-label]="'Practices to add to ' + (f.title || 'this face')">
                  @for (d of unused(f); track d.id) {
                    <button class="chip" type="button" (click)="togglePractice(i, d.id)"><folio-icon name="plus" />{{ d.name }}</button>
                  }
                </div>
              }
              @if (!disciplines().length) { <p class="note">No practices yet. Add them under <a routerLink="/admin/taxonomy" [queryParams]="{ tab: 'disciplines' }">Tags &amp; categories</a>.</p> }
            </div>

          </div>
        } @empty {
          <p class="empty">No faces: the site shows all your work as one. Add a face to present one practice at a time.</p>
        }
        <div class="actions">
          <button class="button" type="button" (click)="saveFaces()" [disabled]="!facesDirty() || facesInvalid() || busy() === 'faces'">Save the faces</button>
          @if (facesDirty()) { <button class="button button--quiet" type="button" (click)="discardFaces()" [disabled]="busy() === 'faces'">Discard changes</button> }
          @if (notes()['faces']; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </div>
      </section>

      <folio-portfolio-contact [portfolioId]="admin()!.content.id" [contact]="admin()!.content.contact" (saved)="reload()" />
      <p class="field__help">The language the site is written in, its address and deleting the portfolio are under <a routerLink="/admin/site">Site settings</a>.</p>
      }
    </div>
  `,
  styles: `
    .face { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .face__head { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; }
    .face__head .actions { margin-inline-start: auto; }
    .face__acts { gap: 4px; }
    .practices { list-style: none; margin: 0; padding: 0; display: grid; border: 1px solid var(--folio-border); border-radius: 10px; }
    .practice { display: grid; grid-template-columns: 1.5ch minmax(0, 1fr) auto; align-items: center; gap: 12px; padding: 6px 6px 6px 12px; }
    .practice + .practice { border-block-start: 1px solid var(--folio-border); }
    .practice__n { font-family: var(--folio-font-mono); font-size: 12px; font-variant-numeric: tabular-nums; color: var(--folio-text-faint); }
    .practice__name { display: inline-flex; flex-wrap: wrap; align-items: baseline; gap: 8px; min-inline-size: 0; font-size: 14.5px; font-weight: 500; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .practice__name small { font-family: var(--folio-font-mono); font-size: 11px; font-weight: 400; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .practice__acts { display: flex; gap: 2px; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip {
      display: inline-flex; align-items: center; gap: 6px; min-block-size: 32px; padding: 4px 12px 4px 10px;
      border: 1px dashed var(--folio-control); border-radius: 999px; background: none;
      font: inherit; font-size: 13.5px; font-weight: 500; color: var(--folio-text-muted); cursor: pointer;
    }
    .chip folio-icon { font-size: 14px; }
    .chip:hover { border-style: solid; color: var(--folio-text-title); }
    .chip:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class ProfileEditor {
  private readonly api = inject(AdminApi);
  readonly session = inject(AdminSession);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly maxFaces = MAX_FACES;
  readonly maxPractices = MAX_FACE_PRACTICES;

  readonly profile = this.fb.group({
    fullName: ['', Validators.required],
    headline: [''],
    bio: [''],
    location: [''],
    availability: ['OpenToBoth'],
    availabilityNote: [''],
    responseTime: ['', Validators.maxLength(80)]
  });
  private readonly profileValue = toSignal(this.profile.valueChanges, { initialValue: this.profile.getRawValue() });
  private readonly savedProfile = signal({ ...PROFILE_DEFAULTS, avatarId: null as string | null });
  readonly avatarId = signal<string | null>(null);

  readonly faces = signal<FaceDraft[]>([]);
  private readonly savedFaces = signal<Profession[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly removing = signal<number | null>(null);
  private readonly confirm = inject(AdminConfirm);

  /** A face's "⋯": open Home on it, or remove it - the second after a question that says what follows. */
  faceMenu(i: number): RowMenuItem[] {
    const f = this.faces()[i];
    return [
      { label: f.isDefault ? 'Home opens on this face' : 'Open Home on this face', disabled: f.isDefault, run: () => this.makeDefault(i) },
      { label: 'Remove this face…', danger: true, divider: true, run: () => void this.askRemoveFace(i) }
    ];
  }

  private async askRemoveFace(i: number): Promise<void> {
    const f = this.faces()[i];
    const after = [
      f.isDefault && this.faces().length > 1 ? `Home will open on ${this.nextDefaultTitle(i)} instead.` : '',
      f.slug && this.savedSlugs().includes(f.slug) ? `Links to /?as=${f.slug} will show the default face.` : '',
      'Nothing changes on the site until the faces are saved.'
    ].filter(Boolean).join(' ');
    const yes = await this.confirm.ask({ title: `Remove ${f.title || 'this face'}?`, text: after, yes: 'Remove', danger: true });
    if (yes) this.removeFace(i);
  }

  readonly busy = signal<'profile' | 'faces' | null>(null);
  readonly notes = signal<Record<string, Note>>({});
  readonly loadError = signal<string | null>(null);
  /** The whole record as last read, for the panels below the profile. */
  readonly admin = signal<PortfolioAdmin | null>(null);

  private readonly contactPanel = viewChild(ContactPanel);

  readonly profileDirty = computed(() => {
    const v = { ...this.profileValue() };
    const s = this.savedProfile();
    return this.avatarId() !== s.avatarId || (Object.keys(PROFILE_DEFAULTS) as (keyof typeof PROFILE_DEFAULTS)[]).some(k => (v[k] ?? '') !== s[k]);
  });
  // Both sides through toProfession, so a field the API answers with and the draft never set is not "a change".
  readonly facesDirty = computed(() => JSON.stringify(this.faces().map(toProfession)) !== JSON.stringify(this.savedFaces().map(toProfession)));
  readonly hasDefault = computed(() => this.faces().some(f => f.isDefault));
  readonly savedSlugs = computed(() => this.savedFaces().map(f => f.slug));
  readonly facesInvalid = computed(() => this.faces().some((_, i) => this.faceProblem(i) !== null) || this.faces().some(f => !f.disciplineIds.length));

  private readonly guard = unsavedGuard(
    () => this.profileDirty() || this.facesDirty() || !!this.contactPanel()?.dirty(), 'the unsaved changes to the profile');
  askLeave() { return this.guard.ask(); }

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.load(p.id);
    });
  }

  retry(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const [admin, disciplines] = await Promise.all([firstValueFrom(this.api.portfolio(id)), firstValueFrom(this.api.disciplines())]);
      const c = admin.content;
      this.disciplines.set([...disciplines].sort((a, b) => a.order - b.order));
      const saved = {
        fullName: c.fullName, headline: c.headline ?? '', bio: c.bio ?? '', location: c.location ?? '',
        availability: c.availability, availabilityNote: c.availabilityNote ?? '', responseTime: c.responseTime ?? '',
        avatarId: c.avatarId ?? null
      };
      this.savedProfile.set(saved);
      this.discardProfile();
      this.savedFaces.set(c.professions.map(f => ({ ...f, disciplineIds: [...f.disciplineIds] })));
      this.discardFaces();
      this.admin.set(admin);
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  /** A panel below saved: read the record again for the others. The edits above are kept. */
  async reload(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    try { this.admin.set(await firstValueFrom(this.api.portfolio(id))); } catch { /* the panel already said it saved */ }
  }

  discardProfile(): void {
    const { avatarId, ...form } = this.savedProfile();
    this.profile.reset(form);
    this.avatarId.set(avatarId);
  }

  discardFaces(): void {
    this.faces.set(this.savedFaces().map(f => ({ ...f, disciplineIds: [...f.disciplineIds], slugTouched: f.slug !== normaliseSlug(f.title) })));
    this.removing.set(null);
  }

  async saveProfile(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || !this.admin() || this.profile.invalid) return;
    const v = this.profile.getRawValue();
    const avatarId = this.avatarId();
    await this.run('profile', async () => {
      await firstValueFrom(this.api.updateProfile(id, {
        fullName: v.fullName, headline: v.headline || null, bio: v.bio || null, location: v.location || null,
        availability: v.availability, availabilityNote: v.availabilityNote || null,
        responseTime: v.responseTime.trim() || null, avatarId
      }));
      this.savedProfile.set({ ...v, avatarId });
      return 'Saved.';
    });
  }

  async saveFaces(): Promise<void> {
    const id = this.session.portfolio()?.id;
    // Until the record is read the list is empty, and saving it would delete every face.
    if (!id || !this.admin() || this.facesInvalid()) return;
    const list = this.faces().map(toProfession);
    await this.run('faces', async () => {
      await firstValueFrom(this.api.updateProfessions(id, list));
      // With no default marked the API makes the first one the default; say what it stored.
      const stored = list.length && !list.some(f => f.isDefault) ? list.map((f, i) => ({ ...f, isDefault: i === 0 })) : list;
      this.savedFaces.set(stored);
      this.discardFaces();
      return 'Saved.';
    });
  }

  // --- faces ----------------------------------------------------------------------------------

  /** What stops a face from saving, in the order the owner would fix it. */
  faceProblem(i: number): string | null {
    const list = this.faces();
    const f = list[i];
    if (!f) return null;
    if (!f.title.trim()) return 'A face needs a title.';
    if (normaliseSlug(f.slug).length < 3) return 'The link name needs at least 3 latin letters or digits - write one if the title has too few.';
    if (list.some((o, j) => j !== i && o.slug === f.slug)) return 'Another face already uses this link name.';
    return null;
  }

  practiceName(id: string): string { return this.disciplines().find(d => d.id === id)?.name ?? 'A practice that no longer exists'; }
  unused(f: FaceDraft): Discipline[] { return this.disciplines().filter(d => !f.disciplineIds.includes(d.id)); }

  nextDefaultTitle(i: number): string {
    const next = this.faces().find((_, j) => j !== i);
    return next?.title || 'the next face';
  }

  addFace(): void {
    this.faces.update(f => [...f, { slug: '', title: '', headline: null, disciplineIds: [], isDefault: f.length === 0, slugTouched: false, shortLabel: null, lens: null, bio: null }]);
  }

  removeFace(i: number): void {
    this.faces.update(list => {
      const wasDefault = list[i]?.isDefault;
      const rest = list.filter((_, j) => j !== i);
      return wasDefault && rest.length ? rest.map((f, j) => ({ ...f, isDefault: j === 0 })) : rest;
    });
    this.removing.set(null);
  }

  moveFace(i: number, by: -1 | 1): void {
    this.faces.update(list => swap(list, i, i + by));
    this.removing.set(null);
  }

  setTitle(i: number, title: string): void {
    this.patchFace(i, f => ({ ...f, title, slug: f.slugTouched ? f.slug : normaliseSlug(title) }));
  }

  setSlug(i: number, raw: string): void {
    const slug = normaliseSlug(raw);
    // Emptying the field hands the link name back to the title.
    this.patchFace(i, f => (raw.trim() ? { ...f, slug, slugTouched: true } : { ...f, slug: normaliseSlug(f.title), slugTouched: false }));
  }

  setHeadline(i: number, value: string): void { this.patchFace(i, f => ({ ...f, headline: value || null })); }
  setShortLabel(i: number, value: string): void { this.patchFace(i, f => ({ ...f, shortLabel: value || null })); }
  setLens(i: number, value: string): void { this.patchFace(i, f => ({ ...f, lens: value || null })); }
  setBio(i: number, value: string): void { this.patchFace(i, f => ({ ...f, bio: value || null })); }

  /** Who a face speaks to; "Everyone" is no lens. */
  readonly lenses = [
    { value: '', label: 'Everyone' }, { value: 'Recruiter', label: 'A recruiter' },
    { value: 'Engineer', label: 'An engineer' }, { value: 'Client', label: 'A client' }
  ] as const;

  togglePractice(i: number, id: string): void {
    this.patchFace(i, f => ({
      ...f, disciplineIds: f.disciplineIds.includes(id) ? f.disciplineIds.filter(d => d !== id) : [...f.disciplineIds, id]
    }));
  }

  movePractice(i: number, j: number, by: -1 | 1): void {
    this.patchFace(i, f => ({ ...f, disciplineIds: swap(f.disciplineIds, j, j + by) }));
  }

  makeDefault(i: number): void { this.faces.update(f => f.map((x, j) => ({ ...x, isDefault: j === i }))); }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }

  private patchFace(i: number, change: (f: FaceDraft) => FaceDraft): void {
    this.faces.update(list => list.map((f, j) => (j === i ? change(f) : f)));
  }

  private async run(key: 'profile' | 'faces', work: () => Promise<string>): Promise<void> {
    this.busy.set(key);
    this.notes.update(n => ({ ...n, [key]: null }));
    try {
      const text = await work();
      this.notes.update(n => ({ ...n, [key]: { text, bad: false } }));
    } catch (e) {
      this.notes.update(n => ({ ...n, [key]: { text: problemText(e), bad: true } }));
    } finally {
      this.busy.set(null);
    }
  }
}

/**
 * A face as the API takes it: every field it has. Built field by field so the draft's own flag
 * (slugTouched) stays behind, and so a field this form does not show could never be dropped -
 * it once rebuilt a face from five fields and every save wiped the short label and the audience.
 */
function toProfession(f: FaceDraft | Profession): Profession {
  return {
    slug: f.slug, title: f.title.trim(), headline: f.headline?.trim() || null, disciplineIds: [...f.disciplineIds],
    isDefault: f.isDefault, shortLabel: f.shortLabel?.trim() || null, lens: f.lens || null, bio: f.bio?.trim() || null
  };
}

function swap<T>(list: readonly T[], i: number, j: number): T[] {
  if (j < 0 || j >= list.length) return [...list];
  const next = [...list];
  [next[i], next[j]] = [next[j], next[i]];
  return next;
}

function problemText(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}
