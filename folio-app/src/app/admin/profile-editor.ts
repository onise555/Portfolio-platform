import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { RouterLink } from '@angular/router';
import { ApiProblem, Profession } from '../core/api/models';
import { AdminApi, Discipline, PortfolioAdmin } from './admin-api';
import { AdminSession } from './admin-session';
import { ContactPanel } from './portfolio/contact-panel';
import { DeletePanel } from './portfolio/delete-panel';
import { LocalePanel } from './portfolio/locale-panel';
import { MediaPicker } from './shared/media-picker';

/**
 * The profile and the faces. The profile is what the hero and About read: name, headline,
 * bio, where, whether open, and the portrait, chosen from the library. The faces are the
 * professions - each a title, a headline and the practices it shows, one of them the default
 * Home opens on. Saved as two calls, because the API keeps them as two things.
 *
 * Below them, the rest of the portfolio's own record, each saved on its own: how to reach the
 * owner, the language it is written in, and - at the bottom, behind a typed confirmation - the
 * portfolio's deletion. An account with no portfolio is sent to make one.
 */
@Component({
  selector: 'folio-admin-profile',
  imports: [ReactiveFormsModule, RouterLink, MediaPicker, ContactPanel, LocalePanel, DeletePanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Profile</h1>
          <p class="screen__lead">What the site says about you, and the faces it can show.</p>
        </div>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @if (!session.portfolio()) {
        <section class="panel">
          <p class="note">This account has no portfolio yet.</p>
          <div class="actions"><a class="button" routerLink="/admin/portfolio/new">Create the portfolio</a></div>
        </section>
      } @else {
      <form class="panel" [formGroup]="profile" (ngSubmit)="saveProfile()" novalidate>
        <h2 class="panel__title">You</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Name</span><input class="input" formControlName="fullName" required /></label>
          <label class="field"><span class="field__label">Where</span><input class="input" formControlName="location" /></label>
        </div>
        <label class="field"><span class="field__label">Headline <em>the one line under the name when no face has its own</em></span><input class="input" formControlName="headline" /></label>
        <label class="field"><span class="field__label">Bio <em>paragraphs, blank line between</em></span><textarea class="input input--area" rows="6" formControlName="bio"></textarea></label>
        <div class="field"><span class="field__label">Portrait <em>saved with the profile</em></span>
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
        <div class="actions"><button class="button" type="submit" [disabled]="!admin() || profile.invalid || busy()">Save the profile</button></div>
      </form>

      <section class="panel">
        <div class="screen__head">
          <h2 class="panel__title">Faces</h2>
          <button class="button button--quiet" type="button" (click)="addFace()">Add a face</button>
        </div>
        @for (f of faces(); track $index; let i = $index) {
          <div class="face">
            <div class="row row--2">
              <label class="field"><span class="field__label">Title <em>"Fullstack developer"</em></span><input class="input" [value]="f.title" (input)="setFace(i, 'title', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Address <em>?as=…</em></span><input class="input" [value]="f.slug" (input)="setFace(i, 'slug', asInput($event).value)" pattern="[a-z0-9\-]+" /></label>
            </div>
            <label class="field"><span class="field__label">Headline</span><input class="input" [value]="f.headline ?? ''" (input)="setFace(i, 'headline', asInput($event).value || null)" /></label>
            <div class="actions">
              @for (d of disciplines(); track d.id) {
                <label class="check"><input type="checkbox" [checked]="f.disciplineIds.includes(d.id)" (change)="toggleDiscipline(i, d.id)" /> {{ d.name }}</label>
              }
            </div>
            <div class="actions">
              <label class="check"><input type="radio" name="default" [checked]="f.isDefault" (change)="makeDefault(i)" /> Home opens on this face</label>
              <button class="button button--danger" type="button" (click)="removeFace(i)">Remove</button>
            </div>
          </div>
        } @empty {
          <p class="note">No faces: the portfolio shows everything at once.</p>
        }
        <div class="actions"><button class="button" type="button" (click)="saveFaces()" [disabled]="!admin() || busy()">Save the faces</button></div>
      </section>

      @if (admin(); as a) {
        <folio-portfolio-contact [portfolioId]="a.content.id" [contact]="a.content.contact" (saved)="reload()" />
        <folio-portfolio-locale [portfolioId]="a.content.id" [current]="a.content.defaultLocale" [translations]="a.content.translations ?? []" (saved)="reload()" />
        <folio-portfolio-delete [portfolioId]="a.content.id" [slug]="a.content.slug" />
      }
      }
    </div>
  `,
  styles: `
    .face { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
  `
})
export class ProfileEditor {
  private readonly api = inject(AdminApi);
  readonly session = inject(AdminSession);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly profile = this.fb.group({
    fullName: ['', Validators.required],
    headline: [''],
    bio: [''],
    location: [''],
    availability: ['OpenToBoth'],
    availabilityNote: ['']
  });
  readonly faces = signal<Profession[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly avatarId = signal<string | null>(null);
  /** The whole record as last read, for the panels below the profile. */
  readonly admin = signal<PortfolioAdmin | null>(null);

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.load(p.id);
    });
  }

  private async load(id: string): Promise<void> {
    try {
      const [admin, disciplines] = await Promise.all([firstValueFrom(this.api.portfolio(id)), firstValueFrom(this.api.disciplines())]);
      const c = admin.content;
      this.admin.set(admin);
      this.avatarId.set(c.avatarId ?? null);
      this.profile.reset({
        fullName: c.fullName, headline: c.headline ?? '', bio: c.bio ?? '', location: c.location ?? '',
        availability: c.availability, availabilityNote: c.availabilityNote ?? ''
      });
      this.faces.set(c.professions.map(f => ({ ...f, disciplineIds: [...f.disciplineIds] })));
      this.disciplines.set(disciplines);
    } catch (e) {
      this.fail(e);
    }
  }

  /** A panel below saved: read the record again for the others. The profile form keeps its edits. */
  async reload(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    try { this.admin.set(await firstValueFrom(this.api.portfolio(id))); } catch (e) { this.fail(e); }
  }

  async saveProfile(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || !this.admin() || this.profile.invalid) return;
    const v = this.profile.getRawValue();
    await this.run(async () => {
      await firstValueFrom(this.api.updateProfile(id, {
        fullName: v.fullName, headline: v.headline || null, bio: v.bio || null, location: v.location || null,
        availability: v.availability, availabilityNote: v.availabilityNote || null, avatarId: this.avatarId()
      }));
      this.ok('The profile is saved.');
    });
  }

  async saveFaces(): Promise<void> {
    const id = this.session.portfolio()?.id;
    // Until the record is read the list is empty, and saving it would delete every face.
    if (!id || !this.admin()) return;
    await this.run(async () => {
      await firstValueFrom(this.api.updateProfessions(id, this.faces()));
      this.ok('The faces are saved.');
    });
  }

  addFace(): void {
    this.faces.update(f => [...f, { slug: '', title: '', headline: null, disciplineIds: [], isDefault: f.length === 0 }]);
  }
  removeFace(i: number): void { this.faces.update(f => f.filter((_, j) => j !== i)); }
  setFace(i: number, key: 'title' | 'slug' | 'headline', value: string | null): void {
    this.faces.update(f => f.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }
  toggleDiscipline(i: number, id: string): void {
    this.faces.update(f => f.map((x, j) => j === i
      ? { ...x, disciplineIds: x.disciplineIds.includes(id) ? x.disciplineIds.filter(d => d !== id) : [...x.disciplineIds, id] }
      : x));
  }
  makeDefault(i: number): void { this.faces.update(f => f.map((x, j) => ({ ...x, isDefault: j === i }))); }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
  }
}
