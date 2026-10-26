import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, linkedSignal, signal, untracked } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { firstValueFrom } from 'rxjs';
import { API_ORIGIN } from '../core/api/api-origin';
import { ApiProblem, Page, WorkItemSummary } from '../core/api/models';
import type { components } from '../core/api/schema';
import { AdminApi, Discipline } from './admin-api';
import { AdminSession } from './admin-session';
import { AdminConfirm } from './shared/confirm';
import { AdminEnums } from './shared/enums';
import { AdminNav } from './shared/nav';
import { count } from './shared/plural';
import { SectionTabs } from './shared/section-tabs';
import { AdminPager } from './shared/ui/pager';
import { RowMenu, RowMenuItem } from './shared/ui/row-menu';
import { FACET_NAMES, FacetKind } from './work/facets/facets-api';
import { Tag, WorkApi } from './work/work-api';
import { ShowcaseStore } from './work/work-pin';

type Schemas = components['schemas'];
/** The owner's row: the public card plus when it last changed. */
type Piece = WorkItemSummary & { updatedAt?: string | null; readyAt?: string | null; readyById?: string | null };
type Profession = Schemas['ProfessionDto'];
type VisitSummary = Schemas['VisitSummaryDto'];
type Read = { page: Page<WorkItemSummary> | null; problem: string | null; loading: boolean };
/** Rows a page of the list holds. */
const SIZE = 50;

/**
 * Every piece, published or not, as the sheet lists them (v13, section 16): its cover and
 * address, the face it belongs to, its state, when it last changed and how often it was read in
 * thirty days, and its actions behind "⋯" - open it, see it on the site, publish it or take it
 * down, archive it, pin it to the front page, copy it to start the next one, move it to the bin
 * (after a question that says what that means). Ticking rows does the same to several at once.
 * Publishing needs a cover and a block; the API says so when it refuses, and the refusal is
 * shown on the row it belongs to.
 *
 * Narrowed on the server: by words in the title or summary, face, state, kind of work, tag and
 * practice - "the drafts that mention Unity" is one request - and paged, the piece worked on most
 * recently first ("9 pieces · sorted by updated", as the sheet's bar says). A face narrows to the
 * practices it is made of, and the practice list to that face's. A read that fails says so with a
 * way to try again, rather than "Loading…" for ever.
 *
 * The filters live in the address (`?face=…&state=Draft&kind=Film&tag=…&practice=…&q=…&page=2`), read
 * when the screen opens and written back as they change, so a filtered list can be linked to - the
 * Overview's doors do - and the back button returns to it as it was. On a phone each row is a
 * card: the cover and the title, the state and the views, the "⋯".
 */
@Component({
  selector: 'folio-admin-work-list',
  imports: [SectionTabs, RouterLink, Icon, RowMenu, AdminPager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Work</h1>
          <p class="screen__lead">A piece is on the site once it has a cover, some content and is published.</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/work/from-repository">From a repository</a>
          <a class="button" routerLink="/admin/work/new"><folio-icon name="plus" />New piece</a>
        </div>
      </header>
      <folio-admin-tabs />

      <div class="bar bar--grid" role="search">
        <input class="input" type="search" placeholder="Words in the title or summary" aria-label="Words in the title or summary"
               [value]="words()" (input)="words.set(text($event)); pageNumber.set(1)" maxlength="100" />
        @if (professions().length) {
          <select class="input" aria-label="Face" (change)="chooseFace(text($event))">
            <option value="" [selected]="!face()">Every face</option>
            @for (f of professions(); track f.slug) { <option [value]="f.slug" [selected]="f.slug === face()">{{ f.title }}</option> }
          </select>
        }
        <select class="input" aria-label="State" (change)="state.set(text($event)); pageNumber.set(1)">
          <option value="" [selected]="!state()">Any state</option>
          @for (s of states; track s) { <option [value]="s" [selected]="s === state()">{{ s }}</option> }
        </select>
        <select class="input" aria-label="Kind of work" (change)="facet.set(text($event)); pageNumber.set(1)">
          <option value="" [selected]="!facet()">Any kind</option>
          @for (f of facets; track f) { <option [value]="f" [selected]="f === facet()">{{ facetName(f) }}</option> }
        </select>
        @if (practices().length) {
          <select class="input" aria-label="Practice" (change)="practice.set(text($event)); pageNumber.set(1)">
            <option value="" [selected]="!practice()">Any practice</option>
            @for (d of practices(); track d.id) { <option [value]="d.id" [selected]="d.id === practice()">{{ d.name }}</option> }
          </select>
        }
        @if (tags().length) {
          <select class="input" aria-label="Tag" (change)="tag.set(text($event)); pageNumber.set(1)">
            <option value="" [selected]="!tag()">Any tag</option>
            @for (t of tags(); track t.id) { <option [value]="t.id" [selected]="t.id === tag()">{{ t.name }}</option> }
          </select>
        }
        @if (narrowed()) { <button class="button button--ghost button--small" type="button" (click)="clear()">Clear</button> }
        @if (countLine(); as c) { <span class="meta" role="status">{{ c }}</span> }
      </div>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @if (picked().size && !session.helping()) {
        <div class="pick" role="region" aria-label="With the ticked pieces">
          <b>{{ picked().size }} ticked</b>
          <button class="button button--quiet button--small" type="button" (click)="many('publish')" [disabled]="busyMany()">Publish</button>
          <button class="button button--quiet button--small" type="button" (click)="many('unpublish')" [disabled]="busyMany()">Take down</button>
          <button class="button button--quiet button--small" type="button" (click)="many('archive')" [disabled]="busyMany()">Archive</button>
          <button class="button button--quiet button--small pick__bin" type="button" (click)="many('bin')" [disabled]="busyMany()">Move to the bin</button>
          <button class="button button--ghost button--small" type="button" (click)="picked.set(emptySet())">Untick</button>
        </div>
      }

      @if (read().problem; as p) {
        <div class="actions" role="alert">
          <p class="note note--bad">The work could not be read: {{ p }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      } @else if (items().length) {
        <table class="table wl">
          <thead>
            <tr>
              <th class="wl__pick">@if (!session.helping()) {<input type="checkbox" aria-label="Tick every piece on this page" [checked]="allPicked()" [indeterminate]="somePicked()" (change)="pickAll(asBox($event).checked)" />}</th>
              <th>Piece</th><th class="wl__face">Face</th><th>State</th><th class="num wl__upd">Updated</th><th class="num">Views · 30 d</th><th><span class="sr">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            @for (w of items(); track w.id) {
              <tr [class.wl__row--on]="picked().has(w.id)">
                <td class="wl__pick">@if (!session.helping()) {<input type="checkbox" [attr.aria-label]="'Tick ' + w.title" [checked]="picked().has(w.id)" (change)="pick(w.id, asBox($event).checked)" />}</td>
                <td class="wl__piece">
                  <div class="piece">
                    @if (w.coverImage; as c) { <img [src]="thumb(c.storageKey)" alt="" width="56" height="37" loading="lazy" /> }
                    @else { <span class="piece__none" title="No cover yet" aria-hidden="true"><folio-icon name="image" /></span> }
                    <div>
                      <a [routerLink]="['/admin/work', w.id]"><b>{{ w.title }}</b></a>
                      <span>/work/{{ w.slug }}@if (kinds(w.facets); as k) { · {{ k }} }</span>
                      @if (notes()[w.id]; as n) { <span class="wl__err" role="alert">{{ n }}</span> }
                    </div>
                  </div>
                </td>
                <td class="wl__face">{{ faceOf(w) }}</td>
                <td class="wl__state"><span [class]="'state ' + stateClass(w)">{{ stateLabel(w) }}</span></td>
                <td class="num wl__upd">{{ updated(w) }}</td>
                <td class="num wl__views">{{ views(w) }}</td>
                <td class="wl__menu"><folio-row-menu [label]="'Actions for ' + w.title" [items]="menu(w)" /></td>
              </tr>
            }
          </tbody>
        </table>
        @if (read().page; as p) {
          <folio-admin-pager [page]="p.pageNumber" [size]="size" [total]="p.totalCount" noun="pieces" [busy]="read().loading" (go)="pageNumber.set($event)" />
        }
      } @else if (read().loading) {
        <p class="empty" role="status">Reading the work…</p>
      } @else if (narrowed()) {
        <p class="empty"><b>Nothing matches</b><span>No piece fits these filters.</span><button class="button button--quiet button--small" type="button" (click)="clear()">Clear the filters</button></p>
      } @else {
        <p class="empty"><b>No work yet</b><span>Start with a new piece, or draft one from a repository.</span><a class="button button--small" routerLink="/admin/work/new">New piece</a></p>
      }
    </div>
  `,
  styles: `
    /* More choices than the sheet's row holds (face, state, kind, practice, tag): a grid of equal
       columns rather than a row that wraps one select onto a line of its own. The count takes the
       cells the last row leaves, at its end, so no row has a hole: the words two columns wide,
       then four a row on a laptop (the count one cell) and three on a tablet (the count two). */
    @container admin-screen (min-width: 601px) {
      .bar--grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
      .bar--grid > input.input { grid-column: span 2; inline-size: 100%; }
      .bar--grid > select.input { inline-size: 100%; min-inline-size: 0; }
      .bar--grid > .meta { grid-column: span 2; justify-self: end; align-self: center; margin-inline-start: 0; text-align: end; }
    }
    @container admin-screen (min-width: 900px) {
      .bar--grid { grid-template-columns: repeat(4, minmax(0, 1fr)); }
      .bar--grid > .meta { grid-column: auto; }
    }
    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
    .screen > .empty { display: grid; }

    /* What to do with the ticked rows: one quiet bar over the table. */
    .pick {
      display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 8px 8px 8px 16px;
      border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-ground); font-size: 14px;
    }
    .pick b { margin-inline-end: auto; color: var(--folio-text-title); font-weight: 600; }
    .pick__bin { color: var(--admin-danger); }

    .wl__pick { inline-size: 32px; }
    .wl__row--on td { background: color-mix(in oklab, var(--folio-accent-soft) 45%, transparent); }
    .piece { display: flex; align-items: center; gap: 12px; min-inline-size: 0; }
    .piece img, .piece__none { flex: none; inline-size: 56px; aspect-ratio: 3 / 2; block-size: auto; object-fit: cover; border-radius: 6px; background: var(--folio-raised); }
    .piece__none { display: inline-grid; place-items: center; color: var(--folio-text-faint); font-size: 16px; border: 1px dashed var(--folio-edge); }
    .piece > div { display: grid; min-inline-size: 0; }
    .piece a { color: var(--folio-text-title); text-decoration: none; border-radius: 4px; }
    .piece a:hover { color: var(--folio-accent); }
    .piece a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .piece b { font-weight: 600; overflow-wrap: anywhere; }
    .piece span { font-size: 12.5px; color: var(--folio-text-faint); overflow-wrap: anywhere; }
    .piece .wl__err { color: var(--admin-danger); font-size: 13px; }
    .wl__face { color: var(--folio-text); }

    /* A phone: each row a card - the cover and the title with the "⋯", the state and the views
       under them; the face and the date wait for a wider screen. */
    @container admin-screen (max-width: 600px) {
      .table.wl tr { grid-template-columns: minmax(0, 1fr) auto; gap: 8px 12px; }
      .table.wl td::before { content: none !important; }
      .table.wl td.wl__pick, .table.wl td.wl__face, .table.wl td.wl__upd { display: none; }
      .table.wl td.wl__piece { grid-column: 1; grid-row: 1; }
      .table.wl td.wl__menu { grid-column: 2; grid-row: 1; justify-self: end; align-self: start; }
      .table.wl td.wl__state { grid-column: 1; grid-row: 2; }
      .table.wl td.wl__views { grid-column: 2; grid-row: 2; justify-self: end; align-self: center; text-align: end !important; }
    }
  `
})
export class WorkList {
  private readonly api = inject(AdminApi);
  private readonly work = inject(WorkApi);
  readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly enums = inject(AdminEnums);
  private readonly confirm = inject(AdminConfirm);
  private readonly nav = inject(AdminNav);
  private readonly showcase = inject(ShowcaseStore);
  private readonly http = inject(HttpClient);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1`;

  readonly size = SIZE;
  readonly words = signal('');
  /** The face narrowed to, by its slug: its practices, any of them. */
  readonly face = signal('');
  readonly state = signal('');
  readonly facet = signal('');
  readonly practice = signal('');
  readonly tag = signal('');
  readonly pageNumber = signal(1);
  readonly narrowed = computed(() => !!(this.words().trim() || this.face() || this.state() || this.facet() || this.practice() || this.tag()));

  readonly tags = signal<Tag[]>([]);
  readonly disciplines = signal<Discipline[]>([]);
  readonly professions = signal<Profession[]>([]);
  readonly visits = signal<VisitSummary | null>(null);
  /** The practices the chosen face is made of; every practice when no face is chosen. */
  readonly practices = computed(() => {
    const f = this.professions().find(p => p.slug === this.face());
    return f ? this.disciplines().filter(d => f.disciplineIds.includes(d.id)) : this.disciplines();
  });
  /** What the request narrows the practices to: the one chosen, else the face's, else none. */
  private readonly askedPractices = computed(() => {
    if (this.practice()) return [this.practice()];
    const f = this.professions().find(p => p.slug === this.face());
    return f ? [...f.disciplineIds] : null;
  });

  get states() { return this.enums.values('PublicationState', ['Draft', 'Published', 'Archived']); }
  get facets() { return this.enums.values('FacetKind', ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance']); }

  private readonly reload = signal(0);
  readonly read = toSignal(
    toObservable(computed(() => ({
      id: this.session.portfolio()?.id, n: this.reload(), q: this.words().trim(), state: this.state(), facet: this.facet(),
      practices: this.askedPractices(), tag: this.tag(), page: this.pageNumber()
    }))).pipe(
      // Words are typed a letter at a time; the request waits for a pause.
      debounceTime(200),
      distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
      switchMap(({ id, q, state, facet, practices, tag, page }) => !id
        ? of<Read>({ page: null, problem: null, loading: true })
        : this.work.list(id, page, SIZE, { q, state, facets: facet ? [facet] : null, disciplines: practices, tags: tag ? [tag] : null, sort: 'updated' }).pipe(
          map(p => ({ page: p, problem: null, loading: false } as Read)),
          catchError((e: ApiProblem) => of<Read>({ page: null, problem: e.detail || e.title || 'the server did not answer', loading: false })),
          startWith<Read>({ page: null, problem: null, loading: true })
        ))
    ),
    { initialValue: { page: null, problem: null, loading: true } as Read }
  );

  /** The rows; while a fresh read is on its way the last ones stay, so an action does not blank the list. */
  readonly items = linkedSignal<Read, Piece[]>({
    source: () => this.read(),
    computation: (r, prev) => (r.page?.items as Piece[] | undefined) ?? (r.loading && prev ? prev.value : [])
  });
  /** The sheet's line at the end of the bar: "9 pieces · sorted by updated". */
  readonly countLine = computed(() => {
    const p = this.read().page;
    if (!p) return '';
    return `${count(p.totalCount, 'piece')}${this.narrowed() ? ' match' : ''} · sorted by updated`;
  });

  readonly busy = signal<string | null>(null);
  readonly busyMany = signal(false);
  readonly notes = signal<Record<string, string>>({});
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly picked = signal<Set<string>>(new Set());
  readonly allPicked = computed(() => this.items().length > 0 && this.items().every(w => this.picked().has(w.id)));
  readonly somePicked = computed(() => this.picked().size > 0 && !this.allPicked());

  constructor() {
    // The address sets the filters: on arrival, and whenever a link changes it under the screen.
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      this.words.set(q.get('q') ?? '');
      this.face.set(q.get('face') ?? '');
      this.state.set(q.get('state') ?? '');
      this.facet.set(q.get('kind') ?? '');
      this.tag.set(q.get('tag') ?? '');
      this.practice.set(q.get('practice') ?? '');
      this.pageNumber.set(Math.max(1, Number(q.get('page')) || 1));
    });
    // ...and the filters write the address back, replacing the entry so typing is not a history.
    effect(() => {
      const params = {
        q: this.words().trim() || null, face: this.face() || null, state: this.state() || null, kind: this.facet() || null,
        tag: this.tag() || null, practice: this.practice() || null, page: this.pageNumber() > 1 ? this.pageNumber() : null
      };
      untracked(() => {
        const now = this.route.snapshot.queryParamMap;
        const same = Object.entries(params).every(([k, v]) => (now.get(k) ?? null) === (v === null ? null : String(v)));
        if (!same) void this.router.navigate([], { relativeTo: this.route, queryParams: params, replaceUrl: true });
      });
    });
    // Rows that left the list (another page, a filter) are not ticked any more.
    effect(() => {
      const here = new Set(this.items().map(w => w.id));
      untracked(() => {
        const kept = [...this.picked()].filter(id => here.has(id));
        if (kept.length !== this.picked().size) this.picked.set(new Set(kept));
      });
    });
    void firstValueFrom(this.work.tags()).then(t => this.tags.set([...t].sort((a, b) => a.name.localeCompare(b.name))), () => { /* the tag filter stays away */ });
    void firstValueFrom(this.api.disciplines()).then(d => this.disciplines.set(d), () => { /* the practice filter stays away */ });
    const helping = this.session.helping();
    if (!helping) void this.showcase.ensure().catch(() => { /* the pin item says "Pin" until it knows */ });
    const id = this.session.portfolio()?.id;
    if (id && !helping) {
      void firstValueFrom(this.api.portfolio(id)).then(p => this.professions.set(p.content.professions ?? []), () => { /* the face column says a dash */ });
      void firstValueFrom(this.http.get<VisitSummary>(`${this.base}/portfolios/${id}/visits/summary`, { params: new HttpParams().set('days', 30) }))
        .then(v => this.visits.set(v), () => { /* the views column says a dash */ });
    }
  }

  /** A face chosen: a practice that is not one of its own is let go. */
  chooseFace(slug: string): void {
    this.face.set(slug);
    if (this.practice() && !this.practices().some(d => d.id === this.practice())) this.practice.set('');
    this.pageNumber.set(1);
  }

  clear(): void {
    this.words.set('');
    this.face.set('');
    this.state.set('');
    this.facet.set('');
    this.practice.set('');
    this.tag.set('');
    this.pageNumber.set(1);
  }

  retry(): void { this.reload.update(n => n + 1); }

  /** The row's "⋯": what can be done to this piece, the bin last, under a rule. */
  menu(w: Piece): RowMenuItem[] {
    const busy = this.busy() !== null || this.busyMany();
    // docs/ROLES.md: someone who helps works on drafts and hands them over; the rest is the owner's.
    if (this.session.helping()) {
      const draft = w.state === 'Draft' && !w.scheduledPublishAt;
      const own: RowMenuItem[] = [{ label: draft ? 'Edit' : 'Open', link: ['/admin/work', w.id] }];
      if (w.state === 'Published') own.push({ label: 'View on the site', href: `/work/${w.slug}` });
      if (draft) own.push(w.readyAt
        ? { label: 'Take back the hand-over', run: () => void this.ready(w, false), disabled: busy }
        : { label: 'Mark ready for the owner', run: () => void this.ready(w, true), disabled: busy });
      own.push({ label: 'Duplicate as a draft', run: () => void this.duplicate(w), disabled: busy });
      return own;
    }
    const pinned = (this.showcase.ids() ?? []).includes(w.id);
    const items: RowMenuItem[] = [{ label: 'Edit', link: ['/admin/work', w.id] }];
    if (w.state === 'Published') items.push({ label: 'View on the site', href: `/work/${w.slug}` });
    if (w.state === 'Published') {
      items.push({ label: 'Take down', run: () => void this.unpublish(w), disabled: busy });
      items.push({ label: 'Archive', run: () => void this.archive(w), disabled: busy });
    } else {
      items.push({ label: w.state === 'Archived' ? 'Publish again' : 'Publish', run: () => void this.publish(w), disabled: busy });
    }
    items.push({ label: pinned ? 'Unpin from the front page' : 'Pin to the front page', run: () => void this.pin(w), disabled: busy });
    items.push({ label: 'Duplicate', run: () => void this.duplicate(w), disabled: busy });
    items.push({ label: 'Move to the bin', run: () => void this.toBin(w), danger: true, divider: true, disabled: busy });
    return items;
  }

  async publish(w: Piece): Promise<void> { await this.act(w, () => this.api.publish(w.id)); }

  /** A draft handed over to the owner, or the hand-over taken back. */
  async ready(w: Piece, on: boolean): Promise<void> {
    if (await this.act(w, () => on ? this.api.markReady(w.id) : this.api.clearReady(w.id)))
      this.note.set({ text: on ? `${w.title} is with the owner, ready to publish.` : `${w.title} is back in your hands.`, bad: false });
  }
  async unpublish(w: Piece): Promise<void> { await this.act(w, () => this.api.unpublish(w.id)); }

  /** Files a published piece away as finished - not a draft to come back to, not a deletion. */
  async archive(w: Piece): Promise<void> { await this.act(w, () => this.api.archive(w.id)); }

  async toBin(w: Piece): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Move “${w.title}” to the bin?`,
      text: w.state === 'Published'
        ? 'It leaves the site now, and its old address answers that it is gone. It can be restored from the bin for 30 days.'
        : 'It can be restored from the bin for 30 days, then it is gone for good.',
      yes: 'Move to bin', danger: true
    });
    if (!yes) return;
    if (await this.act(w, () => this.work.delete(w.id))) {
      this.note.set({ text: `${w.title} is in the bin. It can be restored from there.`, bad: false });
      void this.nav.loadCounts(true);
    }
  }

  async pin(w: Piece): Promise<void> {
    this.busy.set(w.id);
    this.notes.update(n => ({ ...n, [w.id]: '' }));
    try {
      this.note.set({ text: `${w.title}: ${await this.showcase.toggle(w.id)}`, bad: false });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.notes.update(n => ({ ...n, [w.id]: p.detail || p.title || 'That did not go through.' }));
    } finally {
      this.busy.set(null);
    }
  }

  /** A copy to start the next piece from; the editor opens on it. */
  async duplicate(w: Piece): Promise<void> {
    if (!this.session.portfolio()?.id) return;
    this.busy.set(w.id);
    this.note.set(null);
    try {
      const id = await firstValueFrom(this.work.duplicate(w.id));
      const note = `A copy of ${w.title} is made, as a draft. Its search text, awards and translations stay with the original; change what makes it a different piece.`;
      void this.nav.loadCounts(true);
      await this.router.navigate(['/admin/work', id], { state: { note } });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.notes.update(n => ({ ...n, [w.id]: `No copy made: ${p.detail || p.title || 'that did not go through'}` }));
    } finally {
      this.busy.set(null);
    }
  }

  pick(id: string, on: boolean): void {
    const next = new Set(this.picked());
    if (on) next.add(id); else next.delete(id);
    this.picked.set(next);
  }

  pickAll(on: boolean): void { this.picked.set(on ? new Set(this.items().map(w => w.id)) : new Set()); }
  emptySet(): Set<string> { return new Set(); }

  /** The same action on every ticked piece, one after another; what was refused stays ticked and says why. */
  async many(what: 'publish' | 'unpublish' | 'archive' | 'bin'): Promise<void> {
    const rows = this.items().filter(w => this.picked().has(w.id));
    if (!rows.length || this.busyMany()) return;
    if (what === 'bin') {
      const yes = await this.confirm.ask({
        title: `Move ${count(rows.length, 'piece')} to the bin?`,
        text: 'The published ones leave the site now. Each can be restored from the bin for 30 days.',
        yes: 'Move to bin', danger: true
      });
      if (!yes) return;
    }
    this.busyMany.set(true);
    this.note.set(null);
    const call = (w: Piece) => what === 'publish' ? this.api.publish(w.id)
      : what === 'unpublish' ? this.api.unpublish(w.id)
      : what === 'archive' ? this.api.archive(w.id)
      : this.work.delete(w.id);
    const refused: Piece[] = [];
    for (const w of rows) {
      try {
        await firstValueFrom(call(w) as ReturnType<AdminApi['publish']>);
        this.notes.update(n => ({ ...n, [w.id]: '' }));
      } catch (e) {
        const p = e as Partial<ApiProblem>;
        refused.push(w);
        this.notes.update(n => ({ ...n, [w.id]: p.detail || p.title || 'That did not go through.' }));
      }
    }
    const done = rows.length - refused.length;
    const verb = what === 'publish' ? 'published' : what === 'unpublish' ? 'taken down' : what === 'archive' ? 'archived' : 'moved to the bin';
    this.note.set(refused.length
      ? { text: `${count(done, 'piece')} ${verb}; ${count(refused.length, 'piece')} refused - the reason is on each row.`, bad: true }
      : { text: `${count(done, 'piece')} ${verb}.`, bad: false });
    this.picked.set(new Set(refused.map(w => w.id)));
    this.busyMany.set(false);
    this.reload.update(n => n + 1);
    void this.nav.loadCounts(true);
  }

  /** The face a piece belongs to: the profession whose disciplines it shares, by its short name. */
  faceOf(w: Piece): string {
    const own = new Set(w.disciplineIds);
    const f = this.professions().find(x => x.disciplineIds.some(d => own.has(d)));
    return f ? (f.shortLabel || f.title) : '—';
  }

  stateLabel(w: Piece): string {
    if (w.state === 'Published') return 'Published';
    if (w.state === 'Archived') return 'Archived';
    if (w.scheduledPublishAt) {
      const d = new Date(w.scheduledPublishAt);
      const soon = d.getTime() - Date.now() < 6 * 864e5;
      const day = soon ? d.toLocaleDateString('en-GB', { weekday: 'short' }) : d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
      return `Scheduled · ${day} ${d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })}`;
    }
    return 'Draft';
  }

  stateClass(w: Piece): string {
    if (w.state === 'Published') return 'state--published';
    if (w.state === 'Archived') return 'state--archived';
    return w.scheduledPublishAt ? 'state--scheduled' : 'state--draft';
  }

  /** "2 h ago", "yesterday", "3 Oct": the last change, as near as the column needs. */
  updated(w: Piece): string {
    const at = w.updatedAt ?? w.publishedAt;
    if (!at) return '—';
    const t = Date.parse(at);
    const s = Math.max(0, (Date.now() - t) / 1000);
    const day = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
    const days = Math.round((day(new Date()) - day(new Date(t))) / 864e5);
    if (days === 0) return s < 3600 ? `${Math.max(1, Math.floor(s / 60))} min ago` : `${Math.floor(s / 3600)} h ago`;
    if (days === 1) return 'yesterday';
    return new Date(t).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  /** The piece's page among the thirty days' most read, else a dash: fewer than the tenth. */
  views(w: Piece): string {
    if (w.state !== 'Published') return '—';
    const hit = this.visits()?.topPages.find(e => e.key === `/work/${w.slug}`);
    return hit ? hit.count.toLocaleString('en-GB') : '—';
  }

  kinds(facets: readonly string[]): string { return facets.map(f => this.facetName(f)).join(', '); }
  facetName(f: string): string { return FACET_NAMES[f as FacetKind] ?? f; }
  thumb(key: string): string { return this.api.mediaUrl(key); }
  text(e: Event): string { return (e.target as HTMLInputElement).value; }
  asBox(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  /** Answers whether the call went through; a refusal is shown on the row. */
  private async act(w: Piece, call: () => ReturnType<AdminApi['publish']>): Promise<boolean> {
    this.busy.set(w.id);
    this.note.set(null);
    this.notes.update(n => ({ ...n, [w.id]: '' }));
    try {
      await firstValueFrom(call());
      this.reload.update(n => n + 1);
      return true;
    } catch (e) {
      const p = e as ApiProblem;
      this.notes.update(n => ({ ...n, [w.id]: p.detail || p.title }));
      return false;
    } finally {
      this.busy.set(null);
    }
  }
}
