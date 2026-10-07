import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map, startWith } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi, Discipline } from '../admin-api';
import { AdminSession } from '../admin-session';
import { unsavedGuard } from '../shared/unsaved';
import { AudienceApi, LENSES, SHARE_LIMITS, ShareLink, ShareLinkView, Tag } from './audience-api';
import { IssuedLinks } from './issued-links';
import { PeopleNames } from './people';
import { SharePreview } from './share-preview';
import { ShareSettings } from './share-scope';
import { allWork, countryName, fromLocalInput, problemText, toLocalInput } from './audience-format';
import { AdminEnums } from '../shared/enums';

/**
 * One link: who opened it, and what can still be changed about it.
 *
 * The view log is the reason an owner comes here - "did they open it, and what did they read" -
 * so it leads the screen: every opening, newest first, with the country the edge reported, the
 * lens it was read through, the host it came from and the piece that was read. The API keeps no
 * address, so none is shown. The log is capped rather than paged on the server, so the screen
 * asks for the most recent 200 and offers the rest up to the server's 500.
 *
 * Below it, the edit form takes what the API lets an existing link change - label, expiry, lens,
 * intro, the pitch, the pieces put first - and keeps the token, so the address already sent
 * keeps working. Reach (drafts, scope, focus) and the private note are fixed at creation and are
 * shown, not offered. A revoked link cannot be edited; revoking keeps the history, deleting
 * removes the link and its history, and both ask for a second click.
 */
@Component({
  selector: 'folio-admin-share-link',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, SharePreview],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <a class="note" routerLink="/admin/share-links">← Share links</a>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="retry()">Try again</button></p>
      } @else if (link(); as l) {
        <header class="screen__head">
          <div>
            <h1 class="screen__title">{{ l.label }}</h1>
            <p class="screen__lead">
              <span class="state" [class.state--published]="l.isActive">{{ stateOf(l) }}</span>
              Made {{ l.createdAt | date: 'd MMM yyyy' }}
              @if (l.revokedAt) { · revoked {{ l.revokedAt | date: 'd MMM yyyy, HH:mm' }} }
              @else { · {{ l.isActive ? 'works until' : 'expired' }} {{ l.expiresAt | date: 'd MMM yyyy, HH:mm' }} }
              · opened {{ l.viewCount }} {{ l.viewCount === 1 ? 'time' : 'times' }}
              @if (l.lastViewedAt) { (last {{ l.lastViewedAt | date: 'd MMM, HH:mm' }}) }
            </p>
          </div>
          <div class="actions">
            @if (openUrl(); as u) { <a class="button button--quiet" [href]="u" target="_blank" rel="noopener">Open as the recipient</a> }
            <button class="button button--quiet" type="button" (click)="loadViews()" [disabled]="viewsBusy()">Refresh</button>
          </div>
        </header>

        <section class="panel">
          <h2 class="panel__title">Who opened it</h2>
          @if (viewsError(); as e) {
            <p class="note note--bad" role="alert">{{ e }}</p>
          } @else if (views(); as vs) {
            @if (vs.length) {
              <p class="note">{{ vs.length }} {{ vs.length === 1 ? 'entry' : 'entries' }}{{ vs.length === take() ? ' (the most recent)' : '' }} ·
                {{ openings() }} {{ openings() === 1 ? 'opening' : 'openings' }} · {{ piecesRead() }} {{ piecesRead() === 1 ? 'piece' : 'pieces' }} read ·
                {{ countryCount() }} {{ countryCount() === 1 ? 'country' : 'countries' }}</p>
              <div class="scroll">
                <table class="table">
                  <thead><tr><th>When</th><th>Where</th><th>Lens</th><th>Came from</th><th>Read</th></tr></thead>
                  <tbody>
                    @for (v of vs; track $index) {
                      <tr>
                        <td>{{ v.openedAt | date: 'd MMM yyyy, HH:mm' }}</td>
                        <td>{{ country(v.country) }}</td>
                        <td>{{ lensLabel(v.lens) }}</td>
                        <td>{{ v.referrerHost || 'direct' }}</td>
                        <td>@if (v.workSlug) { {{ v.workTitle || pieceTitle(v.workSlug) }} } @else { <span class="note">opened the link</span> }</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              @if (vs.length === take() && take() < limits.viewsMax) {
                <div class="actions"><button class="button button--quiet" type="button" (click)="more()" [disabled]="viewsBusy()">Show up to {{ limits.viewsMax }}</button></div>
              }
            } @else {
              <p class="empty">Not opened yet.</p>
            }
          } @else {
            <p class="empty">Loading…</p>
          }
        </section>

        <div class="compose">
        <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate>
          <h2 class="panel__title">Edit</h2>
          @if (l.revokedAt) { <p class="note">A revoked link cannot be edited. Make a new one instead.</p> }
          <div class="row row--2">
            <label class="field"><span class="field__label">For <em>their name or company</em></span>
              <input class="input" formControlName="label" [attr.maxlength]="limits.label" required />
              <span class="field__help">Only you see it: it names the link in your list. The reader never sees it.</span></label>
            <label class="field"><span class="field__label">Stops working at</span>
              <input class="input" type="datetime-local" formControlName="expiresAt" required /></label>
          </div>
          <label class="field"><span class="field__label">Lens</span>
            <select class="input" formControlName="lens">
              @for (x of lenses; track x) { <option [value]="x" [selected]="x === form.controls.lens.value">{{ lensLabel(x) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Intro message <em>{{ form.controls.introMessage.value.length }}/{{ limits.intro }}</em></span>
            <textarea class="input input--area" rows="3" formControlName="introMessage" [attr.maxlength]="limits.intro"></textarea></label>
          <label class="field"><span class="field__label">Headline for this reader <em>empty: the portfolio's own</em></span>
            <input class="input" formControlName="headline" [attr.maxlength]="limits.headline" /></label>
          <label class="field"><span class="field__label">Bio for this reader <em>{{ form.controls.bio.value.length }}/{{ limits.bio }} · empty: the portfolio's own</em></span>
            <textarea class="input input--area" rows="5" formControlName="bio" [attr.maxlength]="limits.bio"></textarea></label>
          <label class="field"><span class="field__label">Private note <em>{{ form.controls.privateNote.value.length }}/{{ limits.privateNote }} · for you; the reader never sees it</em></span>
            <textarea class="input input--area" rows="2" formControlName="privateNote" [attr.maxlength]="limits.privateNote"></textarea></label>

          <span class="field__label">Put first <em>{{ highlighted().length }}/{{ limits.highlighted }}, in the order you tick them</em></span>
          @if (work().length) {
            <div class="picks">
              @for (w of work(); track w.id) {
                <label class="check">
                  <input type="checkbox" [checked]="highlighted().includes(w.id)" (change)="toggleHighlight(w.id)"
                    [disabled]="!!l.revokedAt || (!highlighted().includes(w.id) && highlighted().length >= limits.highlighted)" />
                  <span>{{ order(w.id) }}{{ w.title }} @if (w.state !== 'Published') { <small class="note">(not on the site yet)</small> }</span>
                </label>
              }
            </div>
          } @else {
            <p class="note">No pieces to choose from.</p>
          }

          @if (saveNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="submit" [disabled]="form.invalid || busy() || !!l.revokedAt">Save</button>
            <button class="button button--quiet preview-toggle" type="button" [attr.aria-expanded]="showPreview()" (click)="showPreview.set(!showPreview())">{{ showPreview() ? 'Hide the preview' : 'Preview' }}</button>
          </div>
        </form>
        <div class="compose__preview" [class.is-open]="showPreview()">
          @if (!l.isActive) { <p class="note note--bad">This link no longer opens: its reader sees “This link has expired.” Below is what it showed.</p> }
          @if (preview(); as s) { <folio-share-preview [settings]="s" [work]="work()" [practices]="disciplines()" [openUrl]="openUrl()" /> }
        </div>
        </div>

        <section class="panel">
          <h2 class="panel__title">Reach <em class="note">set when the link was made</em></h2>
          <dl class="facts">
            <dt>Shows</dt><dd>{{ l.scopedTo ? 'Only “' + titleOf(l.scopedTo) + '”' : 'The whole portfolio' }}</dd>
            <dt>Pieces not on the site yet</dt><dd>{{ l.includesDrafts ? 'Visible through this link' : 'Not visible' }}</dd>
            <dt>Focus</dt><dd>{{ l.focus ? disciplineName(l.focus) : 'None' }}</dd>
            <dt>Narrowed to</dt><dd>{{ filterText(l) }}</dd>
            <dt>Made by</dt><dd>{{ people.name(l.createdBy, true) }}</dd>
          </dl>
        </section>

        <section class="panel">
          <h2 class="panel__title">Stop it</h2>
          @if (dangerError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
          @if (!l.revokedAt) {
            <div class="actions">
              @if (confirming() === 'revoke') {
                <span class="note">The address stops working; the history stays.</span>
                <button class="button button--danger" type="button" (click)="revoke()" [disabled]="busy()">Yes, revoke</button>
                <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
              } @else {
                <button class="button button--danger" type="button" (click)="confirming.set('revoke')">Revoke</button>
              }
            </div>
          }
          <div class="actions">
            @if (confirming() === 'delete') {
              <span class="note">The link and every entry in its log are removed for good.</span>
              <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Yes, delete</button>
              <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
            } @else {
              <button class="button button--danger" type="button" (click)="confirming.set('delete')">Delete</button>
            }
          </div>
        </section>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .scroll { overflow-x: auto; }
    .compose { display: grid; gap: var(--folio-space-4); align-items: start; }
    .compose__preview { display: none; min-inline-size: 0; }
    .compose__preview.is-open { display: block; }
    @media (min-width: 1200px) {
      .compose { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); }
      .compose__preview { display: block; position: sticky; inset-block-start: var(--folio-space-4); }
      .preview-toggle { display: none; }
    }
    .picks { display: grid; gap: 0; max-block-size: 18rem; overflow: auto; }
    @media (min-width: 720px) { .picks { grid-template-columns: 1fr 1fr; column-gap: var(--folio-space-3); } }
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: var(--folio-space-1) var(--folio-space-3); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; white-space: pre-line; }
    .panel__title em { font-size: var(--folio-step--1); font-style: normal; font-weight: 400; }
    .screen__lead .state { margin-inline-end: var(--folio-space-2); }
  `
})
export class ShareLinkDetail {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(AudienceApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly people = inject(PeopleNames);

  readonly limits = SHARE_LIMITS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get lenses() { return this.enums.values('AudienceLens', LENSES); }

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });

  readonly link = signal<ShareLink | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly views = signal<ShareLinkView[] | null>(null);
  readonly viewsError = signal<string | null>(null);
  readonly viewsBusy = signal(false);
  readonly take = signal(200);

  readonly work = signal<WorkItemSummary[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly tags = signal<Tag[]>([]);
  readonly highlighted = signal<string[]>([]);
  private readonly savedHighlighted = signal<string[]>([]);

  readonly busy = signal(false);
  readonly saveNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly confirming = signal<'revoke' | 'delete' | null>(null);
  readonly dangerError = signal<string | null>(null);

  readonly openings = computed(() => (this.views() ?? []).filter(v => !v.workSlug).length);
  readonly piecesRead = computed(() => (this.views() ?? []).filter(v => !!v.workSlug).length);
  readonly countryCount = computed(() => new Set((this.views() ?? []).map(v => v.country).filter(Boolean)).size);
  private readonly bySlug = computed(() => new Map(this.work().map(w => [w.slug, w.title])));
  private readonly byId = computed(() => new Map(this.work().map(w => [w.id, w.title])));

  readonly form = this.fb.group({
    label: ['', [Validators.required, Validators.maxLength(SHARE_LIMITS.label), Validators.pattern(/\S/)]],
    expiresAt: ['', Validators.required],
    lens: ['None'],
    introMessage: ['', Validators.maxLength(SHARE_LIMITS.intro)],
    headline: ['', Validators.maxLength(SHARE_LIMITS.headline)],
    bio: ['', Validators.maxLength(SHARE_LIMITS.bio)],
    privateNote: ['', Validators.maxLength(SHARE_LIMITS.privateNote)]
  });

  /** The form's values as a signal, so the preview follows every edit before it is saved. */
  private readonly values = toSignal(this.form.valueChanges.pipe(startWith(null), map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() });
  private readonly issuedLinks = inject(IssuedLinks);
  /** The real address, only when this visit made the link: the token is never shown again. */
  readonly openUrl = computed(() => this.issuedLinks.url(this.link()?.id));
  /** On a narrow screen the preview is behind a button; on a wide one it stands beside the form. */
  readonly showPreview = signal(false);

  /** The link as it would read with the edits saved: the form's fields, and the reach fixed at creation. */
  readonly preview = computed<ShareSettings | null>(() => {
    const l = this.link();
    if (!l) return null;
    const v = this.values();
    return {
      lens: v.lens, introMessage: v.introMessage.trim() || null, headline: v.headline.trim() || null, bio: v.bio.trim() || null,
      expiresAt: fromLocalInput(v.expiresAt), includesDrafts: l.includesDrafts, scopedTo: l.scopedTo ?? null, focus: l.focus ?? null,
      highlighted: this.highlighted(), facets: l.filter?.facets ?? [], disciplineIds: l.filter?.disciplineIds ?? [], tagIds: l.filter?.tagIds ?? []
    };
  });

  private readonly guard = unsavedGuard(
    () => !this.busy() && (this.form.dirty || this.highlighted().join() !== this.savedHighlighted().join()),
    'the changes to this link');
  askLeave() { return this.guard.ask(); }

  constructor() {
    void this.people.load();
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
    });
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.loadOptions(p.id);
    });
  }

  retry(): void {
    const id = this.id();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    this.link.set(null);
    this.views.set(null);
    this.confirming.set(null);
    try {
      this.fill(await firstValueFrom(this.api.shareLink(id)));
    } catch (e) {
      this.loadError.set(problemText(e));
      return;
    }
    await this.loadViews();
  }

  /** Pieces and practices, for the titles in the log and the reach, and for the edit form. */
  private async loadOptions(portfolioId: string): Promise<void> {
    try {
      const [work, disciplines, tags] = await Promise.all([
        allWork(this.admin, portfolioId), firstValueFrom(this.admin.disciplines()), firstValueFrom(this.api.tags())
      ]);
      this.work.set(work);
      this.disciplines.set(disciplines);
      this.tags.set(tags);
    } catch {
      // Titles fall back to slugs and ids; the log and the form still work.
    }
  }

  private fill(l: ShareLink): void {
    this.link.set(l);
    this.form.reset({
      label: l.label,
      expiresAt: toLocalInput(l.expiresAt),
      lens: l.lens,
      introMessage: l.introMessage ?? '',
      headline: l.headline ?? '',
      bio: l.bio ?? '',
      privateNote: l.privateNote ?? ''
    });
    this.highlighted.set([...l.highlighted]);
    this.savedHighlighted.set([...l.highlighted]);
    if (l.revokedAt) this.form.disable(); else this.form.enable();
  }

  async loadViews(): Promise<void> {
    const id = this.id();
    if (!id) return;
    this.viewsBusy.set(true);
    this.viewsError.set(null);
    try {
      const [views, link] = await Promise.all([
        firstValueFrom(this.api.shareLinkViews(id, this.take())),
        firstValueFrom(this.api.shareLink(id))
      ]);
      this.views.set(views);
      // The header's count and last-opened move with the log; the form is left as the owner has it.
      this.link.set(link);
    } catch (e) {
      this.viewsError.set(problemText(e));
    } finally {
      this.viewsBusy.set(false);
    }
  }

  more(): void {
    this.take.set(SHARE_LIMITS.viewsMax);
    void this.loadViews();
  }

  async save(): Promise<void> {
    const id = this.id();
    if (!id || this.form.invalid) return;
    const v = this.form.getRawValue();
    const expiresAt = fromLocalInput(v.expiresAt);
    if (!expiresAt || new Date(expiresAt).getTime() <= Date.now()) {
      this.saveNote.set({ text: 'The expiry must be in the future.', bad: true });
      return;
    }
    this.busy.set(true);
    this.saveNote.set(null);
    try {
      // Headline and bio go as strings, empty included: sent, they replace the pitch, and an
      // empty pair is how the owner hands the reader back to the portfolio's own words.
      await firstValueFrom(this.api.updateShareLink(id, {
        label: v.label.trim(),
        expiresAt,
        lens: v.lens,
        introMessage: v.introMessage.trim() || null,
        headline: v.headline.trim(),
        bio: v.bio.trim(),
        // Sent as a string, empty included: an empty note is how the owner clears it.
        privateNote: v.privateNote.trim(),
        highlightedWorkItems: this.highlighted()
      }));
      this.fill(await firstValueFrom(this.api.shareLink(id)));
      this.saveNote.set({ text: 'Saved. The address already sent keeps working.', bad: false });
    } catch (e) {
      this.saveNote.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }

  async revoke(): Promise<void> {
    const id = this.id();
    if (!id) return;
    this.busy.set(true);
    this.dangerError.set(null);
    try {
      await firstValueFrom(this.api.revokeShareLink(id));
      this.confirming.set(null);
      this.fill(await firstValueFrom(this.api.shareLink(id)));
    } catch (e) {
      this.dangerError.set(problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  async remove(): Promise<void> {
    const id = this.id();
    if (!id) return;
    this.busy.set(true);
    this.dangerError.set(null);
    try {
      await firstValueFrom(this.api.deleteShareLink(id));
      this.form.markAsPristine();
      this.savedHighlighted.set(this.highlighted());
      await this.router.navigate(['/admin/share-links']);
    } catch (e) {
      this.dangerError.set(problemText(e));
    } finally {
      this.busy.set(false);
    }
  }

  toggleHighlight(id: string): void {
    this.highlighted.update(h => (h.includes(id) ? h.filter(x => x !== id) : h.length < SHARE_LIMITS.highlighted ? [...h, id] : h));
  }

  order(id: string): string {
    const i = this.highlighted().indexOf(id);
    return i < 0 ? '' : `${i + 1}. `;
  }

  country(code: string | null | undefined): string { return countryName(code); }
  pieceTitle(slug: string): string { return this.bySlug().get(slug) ?? slug; }

  /** The kinds, practices and tags the link's work is narrowed to, in words; "Everything" when none. */
  filterText(l: ShareLink): string {
    const f = l.filter;
    const parts = [
      ...(f?.facets ?? []),
      ...(f?.disciplineIds ?? []).map(id => this.disciplineName(id)),
      ...(f?.tagIds ?? []).map(id => `#${this.tags().find(t => t.id === id)?.name ?? id}`)
    ];
    return parts.length ? parts.join(', ') : 'Everything';
  }
  titleOf(id: string): string { return this.byId().get(id) ?? id; }
  disciplineName(id: string): string { return this.disciplines().find(d => d.id === id)?.name ?? id; }

  lensLabel(lens: string): string { return lens === 'None' ? 'No lens' : `For a ${lens.toLowerCase()}`; }

  stateOf(l: ShareLink): string {
    if (l.revokedAt) return 'Revoked';
    return l.isActive ? 'Active' : 'Expired';
  }
}
