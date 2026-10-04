import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, Profession } from '../core/api/models';
import { AdminApi, Discipline } from './admin-api';
import { AdminSession } from './admin-session';

/**
 * The profile and the faces. The profile is what the hero and About read: name, headline,
 * bio, where, whether open. The faces are the professions - each a title, a headline and the
 * practices it shows, one of them the default Home opens on. Saved as two calls, because the
 * API keeps them as two things.
 */
@Component({
  selector: 'folio-admin-profile',
  imports: [ReactiveFormsModule],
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

      <form class="panel" [formGroup]="profile" (ngSubmit)="saveProfile()" novalidate>
        <h2 class="panel__title">You</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Name</span><input class="input" formControlName="fullName" required /></label>
          <label class="field"><span class="field__label">Where</span><input class="input" formControlName="location" /></label>
        </div>
        <label class="field"><span class="field__label">Headline <em>the one line under the name when no face has its own</em></span><input class="input" formControlName="headline" /></label>
        <label class="field"><span class="field__label">Bio <em>paragraphs, blank line between</em></span><textarea class="input input--area" rows="6" formControlName="bio"></textarea></label>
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
        <div class="actions"><button class="button" type="submit" [disabled]="profile.invalid || busy()">Save the profile</button></div>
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
        <div class="actions"><button class="button" type="button" (click)="saveFaces()" [disabled]="busy()">Save the faces</button></div>
      </section>
    </div>
  `,
  styles: `
    .face { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
  `
})
export class ProfileEditor {
  private readonly api = inject(AdminApi);
  private readonly session = inject(AdminSession);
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
  private avatarId: string | null = null;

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
      this.avatarId = c.avatarId ?? null;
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

  async saveProfile(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || this.profile.invalid) return;
    const v = this.profile.getRawValue();
    await this.run(async () => {
      await firstValueFrom(this.api.updateProfile(id, {
        fullName: v.fullName, headline: v.headline || null, bio: v.bio || null, location: v.location || null,
        availability: v.availability, availabilityNote: v.availabilityNote || null, avatarId: this.avatarId
      }));
      this.ok('The profile is saved.');
    });
  }

  async saveFaces(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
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
