import { DatePipe, DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, WritableSignal, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom, map, startWith } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { SiteApi } from '../site/site-api';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { AudienceApi, FACETS, LENSES, SHARE_LIMITS, ShareLink, Tag } from './audience-api';
import { allWork, daysFromNow, fromLocalInput, problemText, publicUrl } from './audience-format';
import { IssuedLinks } from './issued-links';
import { SharePreview } from './share-preview';
import { ShareSettings } from './share-scope';
import { AdminEnums } from '../shared/enums';

type Filter = 'all' | 'active' | 'expired' | 'revoked';
type Note = { text: string; bad: boolean };

/**
 * The links the owner has sent, and the form that makes a new one.
 *
 * A share link is a portfolio addressed to one reader: a lens, a pitch in the owner's words for
 * that reader, the pieces to put first, and optionally a narrower reach - one piece, drafts
 * included, only some practices. The list answers "is it still live, and did they open it", and
 * the two things done most often to a live link - a month more, or stopping it - are done from
 * its row. "Make another like it" starts the form from an existing link.
 *
 * The form is two steps: who it is for and until when, which is all most links need, then -
 * only if wanted - the pitch, the pieces put first, the reach and a private note. Reach can only
 * be set here and never edited later, which the second step says. Beside the form (behind a
 * "Preview" button on a phone) the page the reader will see is drawn live from what is typed.
 *
 * The token exists only in the create response, so the full address is shown once, right after
 * creation, with a copy button and a plain warning that it will not be shown again. The address
 * is the server's own path on the site's public host (the canonical host when one is set).
 */
@Component({
  selector: 'folio-admin-share-links',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, SharePreview],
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
          @if (copyFailed()) { <p class="note note--bad">The browser would not copy it. Select the address and copy it by hand.</p> }
          @for (w of i.warnings; track $index) { <p class="note note--bad">{{ w }}</p> }
          <div class="actions">
            <a class="button" [href]="i.url" target="_blank" rel="noopener">Open as the recipient</a>
            <a class="button button--quiet" [routerLink]="['/admin/share-links', i.id]">Open its page</a>
            <button class="button button--quiet" type="button" (click)="issued.set(null)">Done</button>
          </div>
        </section>
      }

      @if (creating()) {
        <div class="compose">
        <form class="panel" [formGroup]="form" (ngSubmit)="create()" novalidate>
          <div class="screen__head">
            <h2 class="panel__title">{{ step() === 1 ? 'New link: who it is for' : 'New link: what they see' }}</h2>
            <span class="note">Step {{ step() }} of 2@if (step() === 1) { · the second is optional }</span>
          </div>

          @if (step() === 1) {
            <div class="row row--2">
              <label class="field"><span class="field__label">For <em>their name or company</em></span>
                <input class="input" formControlName="label" [attr.maxlength]="limits.label" required />
                <span class="field__help">Only you see it: it names the link in this list. The reader never sees it.</span></label>
              <label class="field"><span class="field__label">Stops working at</span>
                <input class="input" type="datetime-local" formControlName="expiresAt" required /></label>
            </div>
            <label class="field"><span class="field__label">Lens <em>which sections lead</em></span>
              <select class="input" formControlName="lens">
                @for (l of lenses; track l) { <option [value]="l" [selected]="l === form.controls.lens.value">{{ lensLabel(l) }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Intro message <em>{{ form.controls.introMessage.value.length }}/{{ limits.intro }}, shown at the top</em></span>
              <textarea class="input input--area" rows="3" formControlName="introMessage" [attr.maxlength]="limits.intro"></textarea></label>
          } @else {
            <fieldset class="group">
              <legend class="field__label">The pitch <em>leave empty and the portfolio's own words stand</em></legend>
              <label class="field"><span class="field__label">Headline <em>{{ form.controls.headline.value.length }}/{{ limits.headline }}</em></span>
                <input class="input" formControlName="headline" [attr.maxlength]="limits.headline" /></label>
              <label class="field"><span class="field__label">Bio <em>{{ form.controls.bio.value.length }}/{{ limits.bio }}</em></span>
                <textarea class="input input--area" rows="5" formControlName="bio" [attr.maxlength]="limits.bio"></textarea></label>
            </fieldset>

            <fieldset class="group">
              <legend class="field__label">Put first <em>{{ highlighted().length }}/{{ limits.highlighted }}, in the order you tick them</em></legend>
              @if (work().length) {
                <div class="picks">
                  @for (w of work(); track w.id) {
                    <label class="check">
                      <input type="checkbox" [checked]="highlighted().includes(w.id)" (change)="toggleHighlight(w.id)"
                        [disabled]="!highlighted().includes(w.id) && highlighted().length >= limits.highlighted" />
                      <span>{{ order(w.id) }}{{ w.title }} @if (w.state !== 'Published') { <small class="note">(not on the site yet)</small> }</span>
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
              <label class="check"><input type="checkbox" formControlName="includesDrafts" /> Let this link see pieces that are not on the site yet</label>
              <label class="field"><span class="field__label">Shows</span>
                <select class="input" formControlName="scopedTo">
                  <option value="" [selected]="!form.controls.scopedTo.value">The whole portfolio</option>
                  @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === form.controls.scopedTo.value">Only “{{ w.title }}”</option> }
                </select></label>
              <label class="field"><span class="field__label">Focus <em>leans the order towards one practice, hides nothing</em></span>
                <select class="input" formControlName="focus">
                  <option value="" [selected]="!form.controls.focus.value">No focus</option>
                  @for (d of disciplines(); track d.id) { <option [value]="d.id" [selected]="d.id === form.controls.focus.value">{{ d.name }}</option> }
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
              <textarea class="input input--area" rows="2" formControlName="privateNote" [attr.maxlength]="limits.privateNote"></textarea></label>
          }

          @if (createError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
          <div class="actions">
            @if (step() === 2) { <button class="button button--quiet" type="button" (click)="step.set(1)" [disabled]="busy()">Back</button> }
            <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Creating…' : 'Create the link' }}</button>
            @if (step() === 1) { <button class="button button--quiet" type="button" (click)="step.set(2)" [disabled]="busy()">More: pitch, pieces, reach</button> }
            <button class="button button--quiet" type="button" (click)="cancelCreate()" [disabled]="busy()">Cancel</button>
            <button class="button button--quiet preview-toggle" type="button" [attr.aria-expanded]="showPreview()" (click)="showPreview.set(!showPreview())">{{ showPreview() ? 'Hide the preview' : 'Preview' }}</button>
          </div>
        </form>
        <div class="compose__preview" [class.is-open]="showPreview()">
          <folio-share-preview [settings]="preview()" [work]="work()" [practices]="disciplines()" />
        </div>
        </div>
      }

      @if (listError(); as e) {
        <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="reload()">Try again</button></p>
      } @else if (links(); as all) {
        @if (all.length) {
          <div class="actions" role="group" aria-label="Show">
            @for (f of filters; track f.key) {
              <button class="button" type="button" [class.button--quiet]="filter() !== f.key" [attr.aria-pressed]="filter() === f.key" (click)="filter.set(f.key)">
                {{ f.label }} <span class="count">{{ tally()[f.key] }}</span></button>
            }
          </div>
          @if (rowNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          @if (shown().length) {
            <div class="scroll">
              <table class="table">
                <thead>
                  <tr><th>For</th><th>Lens</th><th>Expires</th><th>State</th><th>Opened</th><th><span class="visually-hidden">Actions</span></th></tr>
                </thead>
                <tbody>
                  @for (l of shown(); track l.id) {
                    <tr>
                      <td>
                        <a [routerLink]="['/admin/share-links', l.id]">{{ l.label }}</a>
                        <br /><small class="note">Made {{ l.createdAt | date: 'd MMM yyyy' }}</small>
                        @if (l.privateNote) { <br /><small class="note">{{ l.privateNote }}</small> }
                      </td>
                      <td>{{ lensLabel(l.lens) }}</td>
                      <td>{{ l.expiresAt | date: 'd MMM yyyy, HH:mm' }}</td>
                      <td><span class="state" [class.state--published]="l.isActive">{{ stateOf(l) }}</span></td>
                      <td>
                        {{ times(l.viewCount) }}
                        @if (l.lastViewedAt) { <br /><small class="note">last {{ l.lastViewedAt | date: 'd MMM, HH:mm' }}</small> }
                      </td>
                      <td class="row-actions">
                        @if (confirmRevoke() === l.id) {
                          <span class="note">The address stops working; its history stays.</span>
                          <div class="actions">
                            <button class="button button--danger" type="button" (click)="revoke(l)" [disabled]="rowBusy() === l.id">Yes, revoke</button>
                            <button class="button button--quiet" type="button" (click)="confirmRevoke.set(null)">Keep it</button>
                          </div>
                        } @else {
                          <div class="actions">
                            @if (!l.revokedAt) {
                              <button class="button button--quiet" type="button" (click)="extend(l)" [disabled]="rowBusy() === l.id"
                                [attr.title]="'Works until ' + (extended(l) | date: 'd MMM yyyy')">+30 days</button>
                            }
                            @if (l.isActive) {
                              <button class="button button--danger" type="button" (click)="confirmRevoke.set(l.id)" [disabled]="rowBusy() === l.id">Revoke</button>
                            }
                            <button class="button button--quiet" type="button" (click)="startCreate(l)" [disabled]="creating()">Make another like it</button>
                          </div>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          } @else {
            <p class="empty">No {{ filterName() }} links.</p>
          }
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
    .compose { display: grid; gap: var(--folio-space-4); align-items: start; }
    .compose__preview { display: none; min-inline-size: 0; }
    .compose__preview.is-open { display: block; }
    @media (min-width: 1200px) {
      .compose { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); }
      .compose__preview { display: block; position: sticky; inset-block-start: var(--folio-space-4); }
      .preview-toggle { display: none; }
    }
    .scroll { overflow-x: auto; }
    .row-actions { min-inline-size: 14rem; }
    .row-actions .note { display: block; margin-block-end: var(--folio-space-1); }
    .count { font-variant-numeric: tabular-nums; opacity: 0.7; }
    .visually-hidden { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
  `
})
export class ShareLinks {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(AudienceApi);
  private readonly admin = inject(AdminApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly doc = inject(DOCUMENT);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly limits = SHARE_LIMITS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get lenses() { return this.enums.values('AudienceLens', LENSES); }
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get facets() { return this.enums.values('FacetKind', FACETS); }

  readonly filters: readonly { key: Filter; label: string }[] = [
    { key: 'active', label: 'Active' }, { key: 'expired', label: 'Expired' }, { key: 'revoked', label: 'Revoked' }, { key: 'all', label: 'All' }
  ];

  readonly links = signal<ShareLink[] | null>(null);
  readonly listError = signal<string | null>(null);
  readonly filter = signal<Filter>('active');
  readonly tally = computed<Record<Filter, number>>(() => {
    const all = this.links() ?? [];
    const t: Record<Filter, number> = { all: all.length, active: 0, expired: 0, revoked: 0 };
    for (const l of all) t[stateKey(l)]++;
    return t;
  });
  readonly shown = computed(() => {
    const f = this.filter();
    const all = this.links() ?? [];
    return f === 'all' ? all : all.filter(l => stateKey(l) === f);
  });
  readonly filterName = computed(() => (this.filter() === 'all' ? '' : this.filter()));

  readonly rowBusy = signal<string | null>(null);
  readonly rowNote = signal<Note | null>(null);
  readonly confirmRevoke = signal<string | null>(null);

  readonly creating = signal(false);
  readonly step = signal<1 | 2>(1);
  readonly busy = signal(false);
  readonly createError = signal<string | null>(null);
  readonly issued = signal<{ id: string; label: string; url: string; warnings: string[] } | null>(null);
  readonly copied = signal(false);
  readonly copyFailed = signal(false);
  /** The public host from Site settings, when one is set; the address is made on it. */
  private readonly canonicalHost = signal<string | null>(null);

  readonly work = signal<WorkItemSummary[]>([]);
  readonly workLoaded = signal(false);
  readonly disciplines = signal<Discipline[]>([]);
  readonly tags = signal<Tag[]>([]);
  private optionsLoaded = false;

  readonly highlighted = signal<string[]>([]);
  readonly disciplineIds = signal<string[]>([]);
  readonly facetNames = signal<string[]>([]);
  readonly tagIds = signal<string[]>([]);
  private readonly picksTouched = signal(false);
  private readonly issuedLinks = inject(IssuedLinks);
  /** On a narrow screen the preview is behind a button; on a wide one it stands beside the form. */
  readonly showPreview = signal(false);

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

  /** The form's values as a signal, so the preview follows every keystroke. */
  private readonly values = toSignal(this.form.valueChanges.pipe(startWith(null), map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() });

  /** What the reader would see if the link were made now. */
  readonly preview = computed<ShareSettings>(() => {
    const v = this.values();
    return {
      lens: v.lens, introMessage: v.introMessage.trim() || null, headline: v.headline.trim() || null, bio: v.bio.trim() || null,
      expiresAt: fromLocalInput(v.expiresAt), includesDrafts: v.includesDrafts, scopedTo: v.scopedTo || null, focus: v.focus || null,
      highlighted: this.highlighted(), facets: this.facetNames(), disciplineIds: this.disciplineIds(), tagIds: this.tagIds()
    };
  });

  private readonly guard = unsavedGuard(() => this.creating() && !this.busy() && (this.form.dirty || this.picksTouched()), 'the new link');
  askLeave() { return this.guard.ask(); }

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) {
        void this.load(p.id);
        firstValueFrom(this.site.settings(p.id)).then(s => this.canonicalHost.set(s.canonicalHost ?? null), () => { /* the admin's own origin stands in */ });
      }
    });
  }

  reload(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  private async load(portfolioId: string): Promise<void> {
    this.listError.set(null);
    try {
      const all = await firstValueFrom(this.api.shareLinks(portfolioId));
      this.links.set(all);
      // Nothing live but something made: start where there is something to see.
      if (this.filter() === 'active' && all.length && !all.some(l => l.isActive)) this.filter.set('all');
    } catch (e) {
      this.listError.set(problemText(e));
    }
  }

  /** A blank form, or one that starts from an existing link (its reach and pitch, a fresh expiry). */
  async startCreate(from?: ShareLink): Promise<void> {
    if (this.creating() && !(await this.guard.confirmDiscard())) return;
    this.form.reset({
      label: '', expiresAt: daysFromNow(30), lens: from?.lens ?? 'None', focus: from?.focus ?? '',
      introMessage: from?.introMessage ?? '', headline: from?.headline ?? '', bio: from?.bio ?? '',
      includesDrafts: from?.includesDrafts ?? false, scopedTo: from?.scopedTo ?? '', privateNote: ''
    });
    this.highlighted.set([...(from?.highlighted ?? [])]);
    this.disciplineIds.set([...(from?.filter?.disciplineIds ?? [])]);
    this.facetNames.set([...(from?.filter?.facets ?? [])]);
    this.tagIds.set([...(from?.filter?.tagIds ?? [])]);
    this.picksTouched.set(false);
    this.createError.set(null);
    this.step.set(1);
    this.creating.set(true);
    void this.loadOptions();
  }

  async cancelCreate(): Promise<void> {
    if (!(await this.guard.confirmDiscard())) return;
    this.form.markAsPristine();
    this.picksTouched.set(false);
    this.creating.set(false);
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
      this.createError.set(`The pieces, practices and tags could not be read: ${problemText(e)}`);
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
      this.step.set(1);
      this.createError.set('The expiry must be in the future.');
      return;
    }
    // A link copied from an older one can lean towards a practice deleted since; the API would
    // refuse it as an unknown practice, so it is said here, where it can be changed.
    if (v.focus && this.optionsLoaded && !this.disciplines().some(d => d.id === v.focus)) {
      this.step.set(2);
      this.createError.set('The practice this link leans towards no longer exists. Choose another, or no focus.');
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
      const url = publicUrl(made.url, this.canonicalHost(), this.doc.location.origin);
      this.issuedLinks.remember(made.shareLinkId, url);
      this.issued.set({ id: made.shareLinkId, label: v.label.trim(), url, warnings: made.warnings ?? [] });
      this.copied.set(false);
      this.copyFailed.set(false);
      this.form.markAsPristine();
      this.picksTouched.set(false);
      this.creating.set(false);
      this.filter.set('active');
      await this.load(id);
    } catch (e) {
      this.createError.set(problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** Thirty days on from the later of now and the current expiry. */
  extended(l: ShareLink): Date {
    const from = Math.max(Date.now(), Date.parse(l.expiresAt));
    return new Date(from + 30 * 86_400_000);
  }

  /** A month more, keeping everything else: the pitch and the private note are left as they are by sending null. */
  async extend(l: ShareLink): Promise<void> {
    const until = this.extended(l);
    await this.onRow(l, async () => {
      await firstValueFrom(this.api.updateShareLink(l.id, {
        label: l.label, expiresAt: until.toISOString(), lens: l.lens,
        introMessage: l.introMessage ?? null, highlightedWorkItems: l.highlighted,
        headline: null, bio: null, privateNote: null
      }));
      return `“${l.label}” now works until ${until.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })}.`;
    });
  }

  async revoke(l: ShareLink): Promise<void> {
    await this.onRow(l, async () => {
      await firstValueFrom(this.api.revokeShareLink(l.id));
      this.confirmRevoke.set(null);
      return `“${l.label}” is revoked. Its address no longer opens anything.`;
    });
  }

  private async onRow(l: ShareLink, work: () => Promise<string>): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    this.rowBusy.set(l.id);
    this.rowNote.set(null);
    try {
      const done = await work();
      await this.load(id);
      this.rowNote.set({ text: done, bad: false });
    } catch (e) {
      this.rowNote.set({ text: `“${l.label}”: ${problemText(e)}`, bad: true });
    } finally {
      this.rowBusy.set(null);
    }
  }

  async copy(url: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(url);
      this.copied.set(true);
      this.copyFailed.set(false);
    } catch {
      this.copied.set(false);
      this.copyFailed.set(true);
    }
  }

  selectAll(e: Event): void { (e.target as HTMLInputElement).select(); }

  toggleHighlight(id: string): void {
    this.picksTouched.set(true);
    this.highlighted.update(h => (h.includes(id) ? h.filter(x => x !== id) : h.length < SHARE_LIMITS.highlighted ? [...h, id] : h));
  }

  toggle(list: WritableSignal<string[]>, value: string): void {
    this.picksTouched.set(true);
    list.update(l => (l.includes(value) ? l.filter(x => x !== value) : [...l, value]));
  }

  order(id: string): string {
    const i = this.highlighted().indexOf(id);
    return i < 0 ? '' : `${i + 1}. `;
  }

  lensLabel(lens: string): string { return lens === 'None' ? 'No lens' : `For a ${lens.toLowerCase()}`; }
  times(n: number): string { return n ? count(n, 'time') : 'Not yet'; }

  stateOf(l: ShareLink): string {
    const k = stateKey(l);
    return k.charAt(0).toUpperCase() + k.slice(1);
  }
}

function stateKey(l: ShareLink): Exclude<Filter, 'all'> {
  if (l.revokedAt) return 'revoked';
  return l.isActive ? 'active' : 'expired';
}
