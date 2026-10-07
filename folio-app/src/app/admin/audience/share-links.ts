import { DatePipe, DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, WritableSignal, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { AudienceApi, FACETS, LENSES, SHARE_LIMITS, ShareLink, Tag } from './audience-api';
import { allWork, daysFromNow, fromLocalInput, problemText } from './audience-format';
import { AdminEnums } from '../shared/enums';

/**
 * The links the owner has sent, and the form that makes a new one.
 *
 * A share link is a portfolio addressed to one reader: a lens, a pitch in the owner's words for
 * that reader, the pieces to put first, and optionally a narrower reach - one piece, drafts
 * included, only some practices. The list answers "is it still live, and did they open it"; the
 * form takes every field the API's create request does, because reach (drafts, scope, the
 * practice filter, focus) and the private note can only be set here and never edited later.
 *
 * The token exists only in the create response, so the full address is shown once, right after
 * creation, with a copy button and a plain warning that it will not be shown again.
 */
@Component({
  selector: 'folio-admin-share-links',
  imports: [ReactiveFormsModule, RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Share links</h1>
          <p class="screen__lead">Private links sent to one person: what they see, until when, and whether they opened it.</p>
        </div>
        @if (!creating()) { <button class="button" type="button" (click)="startCreate()">New link</button> }
      </header>

      @if (issued(); as i) {
        <section class="panel issued" aria-live="polite">
          <h2 class="panel__title">“{{ i.label }}” is ready</h2>
          <p class="note note--bad">This is the only time the address is shown. Copy it now; it cannot be shown again, only revoked.</p>
          <div class="copy">
            <input class="input input--mono" readonly [value]="i.url" (focus)="selectAll($event)" aria-label="The link's address" />
            <button class="button" type="button" (click)="copy(i.url)">{{ copied() ? 'Copied' : 'Copy' }}</button>
          </div>
          @for (w of i.warnings; track $index) { <p class="note note--bad">{{ w }}</p> }
          <div class="actions">
            <a class="button button--quiet" [routerLink]="['/admin/share-links', i.id]">Open its page</a>
            <button class="button button--quiet" type="button" (click)="issued.set(null)">Done</button>
          </div>
        </section>
      }

      @if (creating()) {
        <form class="panel" [formGroup]="form" (ngSubmit)="create()" novalidate>
          <h2 class="panel__title">New link</h2>

          <div class="row row--2">
            <label class="field"><span class="field__label">Label <em>who it is for - only you see it</em></span>
              <input class="input" formControlName="label" [maxlength]="limits.label" required /></label>
            <label class="field"><span class="field__label">Stops working at</span>
              <input class="input" type="datetime-local" formControlName="expiresAt" required /></label>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Lens <em>which sections lead</em></span>
              <select class="input" formControlName="lens">
                @for (l of lenses; track l) { <option [value]="l">{{ l === 'None' ? 'No lens' : l }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Focus <em>leans the order, hides nothing</em></span>
              <select class="input" formControlName="focus">
                <option value="">No focus</option>
                @for (d of disciplines(); track d.id) { <option [value]="d.id">{{ d.name }}</option> }
              </select></label>
          </div>
          <label class="field"><span class="field__label">Intro message <em>{{ form.controls.introMessage.value.length }}/{{ limits.intro }}</em></span>
            <textarea class="input input--area" rows="3" formControlName="introMessage" [maxlength]="limits.intro"></textarea></label>

          <fieldset class="group">
            <legend class="field__label">The pitch <em>leave empty and the portfolio's own words stand</em></legend>
            <label class="field"><span class="field__label">Headline <em>{{ form.controls.headline.value.length }}/{{ limits.headline }}</em></span>
              <input class="input" formControlName="headline" [maxlength]="limits.headline" /></label>
            <label class="field"><span class="field__label">Bio <em>{{ form.controls.bio.value.length }}/{{ limits.bio }}</em></span>
              <textarea class="input input--area" rows="5" formControlName="bio" [maxlength]="limits.bio"></textarea></label>
          </fieldset>

          <fieldset class="group">
            <legend class="field__label">Put first <em>{{ highlighted().length }}/{{ limits.highlighted }}, in the order you tick them</em></legend>
            @if (work().length) {
              <div class="picks">
                @for (w of work(); track w.id) {
                  <label class="check">
                    <input type="checkbox" [checked]="highlighted().includes(w.id)" (change)="toggleHighlight(w.id)"
                      [disabled]="!highlighted().includes(w.id) && highlighted().length >= limits.highlighted" />
                    <span>{{ order(w.id) }}{{ w.title }} @if (w.state !== 'Published') { <small class="note">({{ w.state }})</small> }</span>
                  </label>
                }
              </div>
            } @else if (workLoaded()) {
              <p class="note">No pieces yet.</p>
            } @else {
              <p class="note">Loading the pieces…</p>
            }
          </fieldset>

          <fieldset class="group">
            <legend class="field__label">Reach <em>fixed once the link exists - a wider reach is a new link</em></legend>
            <label class="check"><input type="checkbox" formControlName="includesDrafts" /> Let this link see drafts</label>
            <label class="field"><span class="field__label">Shows</span>
              <select class="input" formControlName="scopedTo">
                <option value="">The whole portfolio</option>
                @for (w of work(); track w.id) { <option [value]="w.id">Only “{{ w.title }}”</option> }
              </select></label>

            <span class="field__label">Only these practices <em>none ticked means all of them</em></span>
            <div class="actions">
              @for (d of disciplines(); track d.id) {
                <label class="check"><input type="checkbox" [checked]="disciplineIds().includes(d.id)" (change)="toggle(disciplineIds, d.id)"
                  [disabled]="!disciplineIds().includes(d.id) && disciplineIds().length >= limits.filterTerms" /> {{ d.name }}</label>
              } @empty { <span class="note">No practices defined.</span> }
            </div>
            <span class="field__label">Only these kinds of work</span>
            <div class="actions">
              @for (f of facets; track f) {
                <label class="check"><input type="checkbox" [checked]="facetNames().includes(f)" (change)="toggle(facetNames, f)" /> {{ f }}</label>
              }
            </div>
            <span class="field__label">Only work with these tags</span>
            <div class="actions">
              @for (t of tags(); track t.id) {
                <label class="check"><input type="checkbox" [checked]="tagIds().includes(t.id)" (change)="toggle(tagIds, t.id)"
                  [disabled]="!tagIds().includes(t.id) && tagIds().length >= limits.filterTerms" /> {{ t.name }}</label>
              } @empty { <span class="note">No tags defined.</span> }
            </div>
          </fieldset>

          <label class="field"><span class="field__label">Private note <em>why you sent it - never shown to the reader</em></span>
            <textarea class="input input--area" rows="2" formControlName="privateNote" [maxlength]="limits.privateNote"></textarea></label>

          @if (createError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
          <div class="actions">
            <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Creating…' : 'Create the link' }}</button>
            <button class="button button--quiet" type="button" (click)="creating.set(false)" [disabled]="busy()">Cancel</button>
          </div>
        </form>
      }

      @if (listError(); as e) {
        <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="reload()">Try again</button></p>
      } @else if (links(); as all) {
        @if (all.length) {
          <table class="table">
            <thead>
              <tr><th>Label</th><th>Lens</th><th>Created</th><th>Expires</th><th>State</th><th>Opened</th></tr>
            </thead>
            <tbody>
              @for (l of all; track l.id) {
                <tr>
                  <td>
                    <a [routerLink]="['/admin/share-links', l.id]">{{ l.label }}</a>
                    @if (l.privateNote) { <br /><small class="note">{{ l.privateNote }}</small> }
                  </td>
                  <td>{{ l.lens === 'None' ? '—' : l.lens }}</td>
                  <td>{{ l.createdAt | date: 'd MMM yyyy' }}</td>
                  <td>{{ l.expiresAt | date: 'd MMM yyyy, HH:mm' }}</td>
                  <td><span class="state" [class.state--published]="l.isActive">{{ stateOf(l) }}</span></td>
                  <td>
                    {{ l.viewCount }} {{ l.viewCount === 1 ? 'time' : 'times' }}
                    @if (l.lastViewedAt) { <br /><small class="note">last {{ l.lastViewedAt | date: 'd MMM, HH:mm' }}</small> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No links yet. Make one for the next person you send your work to.</p>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .group { border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); padding: var(--folio-space-3); margin: 0; display: grid; gap: var(--folio-space-2); }
    .group legend { padding-inline: var(--folio-space-1); }
    .picks { display: grid; gap: 0; max-block-size: 18rem; overflow: auto; }
    @media (min-width: 720px) { .picks { grid-template-columns: 1fr 1fr; column-gap: var(--folio-space-3); } }
    .copy { display: flex; gap: var(--folio-space-2); }
    .copy .input { flex: 1; min-inline-size: 0; }
    .issued { border-color: var(--folio-text); }
  `
})
export class ShareLinks {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(AudienceApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly doc = inject(DOCUMENT);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly limits = SHARE_LIMITS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get lenses() { return this.enums.values('AudienceLens', LENSES); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get facets() { return this.enums.values('FacetKind', FACETS); }

  readonly links = signal<ShareLink[] | null>(null);
  readonly listError = signal<string | null>(null);

  readonly creating = signal(false);
  readonly busy = signal(false);
  readonly createError = signal<string | null>(null);
  readonly issued = signal<{ id: string; label: string; url: string; warnings: string[] } | null>(null);
  readonly copied = signal(false);

  readonly work = signal<WorkItemSummary[]>([]);
  readonly workLoaded = signal(false);
  readonly disciplines = signal<Discipline[]>([]);
  readonly tags = signal<Tag[]>([]);
  private optionsLoaded = false;

  readonly highlighted = signal<string[]>([]);
  readonly disciplineIds = signal<string[]>([]);
  readonly facetNames = signal<string[]>([]);
  readonly tagIds = signal<string[]>([]);

  readonly form = this.fb.group({
    label: ['', [Validators.required, Validators.maxLength(SHARE_LIMITS.label), Validators.pattern(/\S/)]],
    expiresAt: [daysFromNow(30), Validators.required],
    lens: ['None'],
    focus: [''],
    introMessage: ['', Validators.maxLength(SHARE_LIMITS.intro)],
    headline: ['', Validators.maxLength(SHARE_LIMITS.headline)],
    bio: ['', Validators.maxLength(SHARE_LIMITS.bio)],
    includesDrafts: [false],
    scopedTo: [''],
    privateNote: ['', Validators.maxLength(SHARE_LIMITS.privateNote)]
  });

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.load(p.id);
    });
  }

  reload(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  private async load(portfolioId: string): Promise<void> {
    this.listError.set(null);
    try {
      this.links.set(await firstValueFrom(this.api.shareLinks(portfolioId)));
    } catch (e) {
      this.listError.set(problemText(e));
    }
  }

  startCreate(): void {
    this.form.reset({ expiresAt: daysFromNow(30) });
    this.highlighted.set([]);
    this.disciplineIds.set([]);
    this.facetNames.set([]);
    this.tagIds.set([]);
    this.createError.set(null);
    this.creating.set(true);
    void this.loadOptions();
  }

  /** The form's choices: the owner's pieces, the practices, the tags. Asked once per visit. */
  private async loadOptions(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || this.optionsLoaded) return;
    try {
      const [work, disciplines, tags] = await Promise.all([
        allWork(this.admin, id),
        firstValueFrom(this.admin.disciplines()),
        firstValueFrom(this.api.tags())
      ]);
      this.work.set(work);
      this.disciplines.set([...disciplines].sort((a, b) => a.order - b.order));
      this.tags.set([...tags].sort((a, b) => a.name.localeCompare(b.name)));
      this.optionsLoaded = true;
    } catch (e) {
      this.createError.set(`The form's choices did not load: ${problemText(e)}`);
    } finally {
      this.workLoaded.set(true);
    }
  }

  async create(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || this.form.invalid) return;
    const v = this.form.getRawValue();
    const expiresAt = fromLocalInput(v.expiresAt);
    if (!expiresAt || new Date(expiresAt).getTime() <= Date.now()) {
      this.createError.set('The expiry must be in the future.');
      return;
    }
    this.busy.set(true);
    this.createError.set(null);
    try {
      const made = await firstValueFrom(this.api.createShareLink(id, {
        label: v.label.trim(),
        expiresAt,
        lens: v.lens,
        introMessage: v.introMessage.trim() || null,
        headline: v.headline.trim() || null,
        bio: v.bio.trim() || null,
        highlightedWorkItems: this.highlighted(),
        includesDrafts: v.includesDrafts,
        scopedTo: v.scopedTo || null,
        focus: v.focus || null,
        privateNote: v.privateNote.trim() || null,
        disciplineIds: this.disciplineIds(),
        facets: this.facetNames(),
        tagIds: this.tagIds()
      }));
      this.issued.set({
        id: made.shareLinkId,
        label: v.label.trim(),
        url: `${this.doc.location.origin}/s/${made.token}`,
        warnings: made.warnings ?? []
      });
      this.copied.set(false);
      this.creating.set(false);
      await this.load(id);
    } catch (e) {
      this.createError.set(problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  async copy(url: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(url);
      this.copied.set(true);
    } catch {
      this.copied.set(false);
    }
  }

  selectAll(e: Event): void { (e.target as HTMLInputElement).select(); }

  toggleHighlight(id: string): void {
    this.highlighted.update(h => (h.includes(id) ? h.filter(x => x !== id) : h.length < SHARE_LIMITS.highlighted ? [...h, id] : h));
  }

  toggle(list: WritableSignal<string[]>, value: string): void {
    list.update(l => (l.includes(value) ? l.filter(x => x !== value) : [...l, value]));
  }

  order(id: string): string {
    const i = this.highlighted().indexOf(id);
    return i < 0 ? '' : `${i + 1}. `;
  }

  stateOf(l: ShareLink): string {
    if (l.revokedAt) return 'Revoked';
    if (!l.isActive) return 'Expired';
    return 'Active';
  }
}
