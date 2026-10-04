import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { AdminSession } from '../admin-session';
import { AudienceApi, ShareLinkCreated } from './audience-api';
import { RemoteState, remote } from './remote';
import { WorkNames } from './work-names';

const LENSES = ['Recruiter', 'Engineer', 'Client'] as const;
const FACETS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'] as const;

/**
 * A new share link. The label is for the owner, the intro for the reader, the lens decides
 * which sections they see, the highlighted pieces come first. Reach is fixed at creation:
 * drafts or not, one piece only, or a filter by discipline, facet and tag; a focus discipline
 * leans the order without hiding anything. The headline and bio stand in for the portfolio's
 * own for this reader. The token is shown once, here, with the address to send.
 */
@Component({
  selector: 'folio-admin-share-link-form',
  imports: [ReactiveFormsModule, RouterLink, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/share-links">Back to the links</a></p>
      <header class="screen__head">
        <div>
          <h1 class="screen__title">New share link</h1>
          <p class="screen__lead">The portfolio for one reader. What you choose here is fixed once the link exists, apart from the label, the lens, the intro and the pieces put first.</p>
        </div>
      </header>

      @if (created(); as c) {
        <section class="panel" role="status">
          <h2 class="panel__title">The link is ready</h2>
          <p class="note">This is the only time the address is shown. Copy it now; the list keeps the label and the count, not the token.</p>
          <div class="actions">
            <input class="input input--mono" readonly [value]="address(c)" (focus)="asInput($event).select()" aria-label="Share link address" />
            <button class="button" type="button" (click)="copy(c)">{{ copied() ? 'Copied' : 'Copy' }}</button>
          </div>
          @for (w of c.warnings ?? []; track w) { <p class="note note--bad">{{ w }}</p> }
          <div class="actions">
            <a class="button button--quiet" [routerLink]="['/admin/share-links', c.shareLinkId]">Open the link's page</a>
            <a class="button button--quiet" routerLink="/admin/share-links">Back to the list</a>
          </div>
        </section>
      } @else {
        <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <section class="panel">
            <h2 class="panel__title">For whom</h2>
            <div class="row row--3">
              <label class="field">
                <span class="field__label">Label <em>for you</em></span>
                <input class="input" formControlName="label" required placeholder="Acme, backend role" />
              </label>
              <label class="field">
                <span class="field__label">Lens</span>
                <select class="input" formControlName="lens">
                  @for (l of lenses; track l) { <option [value]="l">{{ l }}</option> }
                </select>
              </label>
              <label class="field">
                <span class="field__label">Expires in <em>days</em></span>
                <input class="input" type="number" min="1" max="365" formControlName="expiresInDays" required />
              </label>
            </div>
            <label class="field">
              <span class="field__label">Intro <em>the reader sees this first</em></span>
              <textarea class="input input--area" formControlName="introMessage" rows="3"></textarea>
            </label>
            <label class="field">
              <span class="field__label">Private note <em>never shown</em></span>
              <input class="input" formControlName="privateNote" />
            </label>
          </section>

          <section class="panel">
            <h2 class="panel__title">What they see</h2>
            <p class="note">Put first: the pieces the reader opens before any other.</p>
            <div class="choices">
              @for (w of names.items(); track w.id) {
                <label class="check"><input type="checkbox" [checked]="highlighted().has(w.id)" (change)="toggle(highlighted, w.id)" /> {{ w.title }} <small class="note">{{ w.state }}</small></label>
              } @empty { <p class="note">No pieces yet.</p> }
            </div>
            <div class="row row--2">
              <label class="field">
                <span class="field__label">Only one piece <em>scope, optional</em></span>
                <select class="input" formControlName="scopedTo">
                  <option value="">Everything</option>
                  @for (w of names.items(); track w.id) { <option [value]="w.id">{{ w.title }}</option> }
                </select>
              </label>
              <label class="field">
                <span class="field__label">Focus discipline <em>leans the order, hides nothing</em></span>
                <select class="input" formControlName="focus">
                  <option value="">None</option>
                  @for (d of disciplines(); track d.id) { <option [value]="d.id">{{ d.name }}</option> }
                </select>
              </label>
            </div>
            <label class="check"><input type="checkbox" formControlName="includesDrafts" /> Include unpublished pieces</label>
          </section>

          <section class="panel">
            <h2 class="panel__title">Narrow it <em class="note">optional: a proposal for one job</em></h2>
            @let v = vocabulary.value();
            @switch (v.state) {
              @case ('ready') {
                <div class="groups">
                  <fieldset class="group">
                    <legend class="field__label">Disciplines</legend>
                    @for (d of v.value.disciplines; track d.id) {
                      <label class="check"><input type="checkbox" [checked]="disciplineIds().has(d.id)" (change)="toggle(disciplineIds, d.id)" /> {{ d.name }}</label>
                    }
                  </fieldset>
                  <fieldset class="group">
                    <legend class="field__label">Facets</legend>
                    @for (f of facets; track f) {
                      <label class="check"><input type="checkbox" [checked]="facetKinds().has(f)" (change)="toggle(facetKinds, f)" /> {{ f }}</label>
                    }
                  </fieldset>
                  <fieldset class="group">
                    <legend class="field__label">Tags</legend>
                    @for (t of v.value.tags; track t.id) {
                      <label class="check"><input type="checkbox" [checked]="tagIds().has(t.id)" (change)="toggle(tagIds, t.id)" /> {{ t.name }}</label>
                    } @empty { <p class="note">No tags.</p> }
                  </fieldset>
                </div>
              }
              @case ('error') { <folio-remote-state [problem]="v.problem" (retry)="vocabulary.reload()" /> }
              @default { <folio-remote-state /> }
            }
          </section>

          <section class="panel">
            <h2 class="panel__title">Who you are, for this reader</h2>
            <label class="field">
              <span class="field__label">Headline <em>blank keeps the portfolio's own</em></span>
              <input class="input" formControlName="headline" />
            </label>
            <label class="field">
              <span class="field__label">Bio</span>
              <textarea class="input input--area" formControlName="bio" rows="4"></textarea>
            </label>
          </section>

          <div class="actions">
            <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Making…' : 'Make the link' }}</button>
            @if (note(); as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
          </div>
        </form>
      }
    </div>
  `,
  styles: `
    .form { display: grid; gap: var(--folio-space-4); }
    .choices { display: grid; gap: 0; grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr)); }
    .groups { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fit, minmax(12rem, 1fr)); }
    .group { border: 0; padding: 0; margin: 0; display: grid; align-content: start; }
    .check { min-block-size: 44px; }
    .button { min-block-size: 44px; }
    .button:focus-visible, .input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class ShareLinkForm {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(AudienceApi);
  private readonly site = inject(PortfolioApi);
  private readonly session = inject(AdminSession);
  readonly names = inject(WorkNames);

  readonly lenses = LENSES;
  readonly facets = FACETS;
  readonly vocabulary = remote(() => true, () => this.site.vocabulary());
  readonly disciplines = () => { const v = this.vocabulary.value(); return v.state === 'ready' ? v.value.disciplines : []; };

  readonly form = this.fb.group({
    label: ['', Validators.required],
    lens: ['Recruiter' as (typeof LENSES)[number]],
    expiresInDays: [30, [Validators.required, Validators.min(1), Validators.max(365)]],
    introMessage: [''],
    privateNote: [''],
    scopedTo: [''],
    focus: [''],
    includesDrafts: [false],
    headline: [''],
    bio: ['']
  });
  readonly highlighted = signal(new Set<string>());
  readonly disciplineIds = signal(new Set<string>());
  readonly facetKinds = signal(new Set<string>());
  readonly tagIds = signal(new Set<string>());

  readonly busy = signal(false);
  readonly note = signal<string | null>(null);
  readonly created = signal<ShareLinkCreated | null>(null);
  readonly copied = signal(false);

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  toggle(set: ReturnType<typeof signal<Set<string>>>, id: string): void {
    set.update(s => { const next = new Set(s); if (next.has(id)) next.delete(id); else next.add(id); return next; });
  }

  /** The API answers a path on its own origin; the page lives on ours. */
  address(c: ShareLinkCreated): string {
    try { return new URL(c.url, location.origin).toString(); } catch { return c.url; }
  }

  async copy(c: ShareLinkCreated): Promise<void> {
    try { await navigator.clipboard.writeText(this.address(c)); this.copied.set(true); } catch { this.copied.set(false); }
  }

  async submit(): Promise<void> {
    const id = this.session.portfolio()?.id; if (!id) return;
    const v = this.form.getRawValue();
    const expiresAt = new Date(Date.now() + Number(v.expiresInDays) * 86_400_000).toISOString();
    this.busy.set(true); this.note.set(null);
    try {
      const created = await firstValueFrom(this.api.createShareLink(id, {
        label: v.label.trim(),
        lens: v.lens,
        expiresAt,
        introMessage: v.introMessage.trim() || null,
        privateNote: v.privateNote.trim() || null,
        highlightedWorkItems: [...this.highlighted()],
        includesDrafts: v.includesDrafts,
        scopedTo: v.scopedTo || null,
        focus: v.focus || null,
        disciplineIds: this.disciplineIds().size ? [...this.disciplineIds()] : null,
        facets: this.facetKinds().size ? [...this.facetKinds()] : null,
        tagIds: this.tagIds().size ? [...this.tagIds()] : null,
        headline: v.headline.trim() || null,
        bio: v.bio.trim() || null
      }));
      this.created.set(created);
    } catch (e) {
      const p = e as ApiProblem;
      this.note.set(p.detail || p.title);
    } finally { this.busy.set(false); }
  }
}
