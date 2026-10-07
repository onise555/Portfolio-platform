import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, linkedSignal, signal, untracked } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, Page, WorkItemSummary } from '../core/api/models';
import { AdminApi, Discipline } from './admin-api';
import { AdminSession } from './admin-session';
import { AdminEnums } from './shared/enums';
import { count } from './shared/plural';
import { SiteApi } from './site/site-api';
import { duplicateWork } from './work/duplicate';
import { FACET_NAMES, FacetKind, FacetsApi } from './work/facets/facets-api';
import { Tag, WorkApi } from './work/work-api';
import { WorkPin } from './work/work-pin';

type Read = { page: Page<WorkItemSummary> | null; problem: string | null; loading: boolean };

/**
 * Every piece, published or not, with what can be done to it from a list: open it, publish it,
 * take it down, pin it to the front page, make a copy to start the next one from, move it to the
 * bin. Publishing needs a cover and a block; the API says so when it refuses, and the refusal is
 * shown beside the row it belongs to.
 *
 * Narrowed on the server: by words in the title or summary, state, kind of work, tag and practice
 * - "the drafts that mention Unity" is one request - and paged. A draft that will publish itself
 * says when. A read that fails says so with a way to try again, rather than "Loading…" for ever.
 *
 * The filters live in the address (`?state=Draft&kind=Film&tag=…&practice=…&q=…&page=2`), read
 * when the screen opens and written back as they change, so a filtered list can be linked to - the
 * Overview's Drafts tile does - and the back button returns to it as it was.
 */
@Component({
  selector: 'folio-admin-work-list',
  imports: [RouterLink, DatePipe, WorkPin],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Work</h1>
          <p class="screen__lead">{{ lead() }} A piece is on the site once it has a cover, some content and is published.</p>
        </div>
        <div class="actions">
          <a class="button" routerLink="/admin/work/new">New piece</a>
        </div>
      </header>

      <div class="actions" role="search">
        <input class="input" type="search" placeholder="Words in the title or summary" aria-label="Words in the title or summary"
               [value]="words()" (input)="words.set(text($event)); pageNumber.set(1)" maxlength="100" style="inline-size: min(24rem, 100%)" />
        <select class="input input--auto" aria-label="State" (change)="state.set(text($event)); pageNumber.set(1)">
          <option value="" [selected]="!state()">Any state</option>
          @for (s of states; track s) { <option [value]="s" [selected]="s === state()">{{ s }}</option> }
        </select>
        <select class="input input--auto" aria-label="Kind of work" (change)="facet.set(text($event)); pageNumber.set(1)">
          <option value="" [selected]="!facet()">Any kind</option>
          @for (f of facets; track f) { <option [value]="f" [selected]="f === facet()">{{ facetName(f) }}</option> }
        </select>
        @if (disciplines().length) {
          <select class="input input--auto" aria-label="Practice" (change)="practice.set(text($event)); pageNumber.set(1)">
            <option value="" [selected]="!practice()">Any practice</option>
            @for (d of disciplines(); track d.id) { <option [value]="d.id" [selected]="d.id === practice()">{{ d.name }}</option> }
          </select>
        }
        @if (tags().length) {
          <select class="input input--auto" aria-label="Tag" (change)="tag.set(text($event)); pageNumber.set(1)">
            <option value="" [selected]="!tag()">Any tag</option>
            @for (t of tags(); track t.id) { <option [value]="t.id" [selected]="t.id === tag()">{{ t.name }}</option> }
          </select>
        }
        @if (narrowed()) { <button class="button button--quiet" type="button" (click)="clear()">Clear</button> }
      </div>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @if (read().problem; as p) {
        <div class="actions" role="alert">
          <p class="note note--bad">The work could not be read: {{ p }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      } @else if (items().length) {
        <table class="table">
          <thead>
            <tr><th></th><th>Title</th><th>Kind</th><th>State</th><th>Published</th><th></th></tr>
          </thead>
          <tbody>
            @for (w of items(); track w.id) {
              <tr>
                <td class="thumb">
                  @if (w.coverImage; as c) { <img [src]="thumb(c.storageKey)" [alt]="c.altText ?? ''" loading="lazy" width="64" height="48" /> }
                  @else { <span class="thumb__blank" title="No cover yet">—</span> }
                </td>
                <td><a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a><br /><small class="note">/work/{{ w.slug }}</small></td>
                <td>{{ kinds(w.facets) || '—' }}</td>
                <td>
                  <span class="state" [class.state--published]="w.state === 'Published'">{{ w.state }}</span>
                  @if (w.scheduledPublishAt) { <br /><small class="note">Publishes {{ w.scheduledPublishAt | date: 'd MMM yyyy, HH:mm' }}</small> }
                </td>
                <td>{{ w.publishedAt ? (w.publishedAt | date: 'd MMM yyyy') : '—' }}</td>
                <td>
                  <div class="actions">
                    @if (w.state === 'Published') {
                      <button class="button button--quiet" type="button" (click)="unpublish(w)" [disabled]="busy() === w.id" title="It becomes a draft again">Take down</button>
                      <button class="button button--quiet" type="button" (click)="archive(w)" [disabled]="busy() === w.id" title="Finished: off the site, kept as it is, can be published again">Archive</button>
                    } @else {
                      <button class="button button--quiet" type="button" (click)="publish(w)" [disabled]="busy() === w.id">{{ w.state === 'Archived' ? 'Publish again' : 'Publish' }}</button>
                    }
                    <folio-work-pin [workItemId]="w.id" />
                    <button class="button button--quiet" type="button" (click)="duplicate(w)" [disabled]="busy() !== null">Duplicate</button>
                    @if (confirming() === w.id) {
                      <button class="button button--danger" type="button" (click)="toBin(w)" [disabled]="busy() === w.id">Yes, to the bin</button>
                      <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep</button>
                    } @else {
                      <button class="button button--danger" type="button" (click)="confirming.set(w.id)" [disabled]="busy() === w.id">Move to the bin</button>
                    }
                  </div>
                  @if (notes()[w.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                </td>
              </tr>
            }
          </tbody>
        </table>
        @if (read().page; as p) {
          @if (p.totalPages > 1) {
            <div class="actions">
              <button class="button button--quiet" type="button" [disabled]="!p.hasPrevious" (click)="pageNumber.set(p.pageNumber - 1)">Previous</button>
              <span class="note">Page {{ p.pageNumber }} of {{ p.totalPages }}</span>
              <button class="button button--quiet" type="button" [disabled]="!p.hasNext" (click)="pageNumber.set(p.pageNumber + 1)">Next</button>
            </div>
          }
        }
      } @else if (read().loading) {
        <p class="empty" role="status">Reading the work…</p>
      } @else if (narrowed()) {
        <p class="empty">Nothing matches. <button class="button button--quiet" type="button" (click)="clear()">Clear the filters</button></p>
      } @else {
        <p class="empty">No work yet. Start with a new piece, or draft one from a repository.</p>
      }
    </div>
  `,
  styles: `
    .input--auto { inline-size: auto; }
    .thumb { inline-size: 64px; }
    .thumb img { display: block; inline-size: 64px; block-size: 48px; object-fit: cover; border-radius: var(--folio-radius-1); border: 1px solid var(--folio-border); }
    .thumb__blank { display: grid; place-items: center; inline-size: 64px; block-size: 48px; border-radius: var(--folio-radius-1); border: 1px dashed var(--folio-border); color: var(--folio-text-muted); }
  `
})
export class WorkList {
  private readonly api = inject(AdminApi);
  private readonly work = inject(WorkApi);
  private readonly facetsApi = inject(FacetsApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly enums = inject(AdminEnums);

  readonly words = signal('');
  readonly state = signal('');
  readonly facet = signal('');
  readonly practice = signal('');
  readonly tag = signal('');
  readonly pageNumber = signal(1);
  readonly narrowed = computed(() => !!(this.words().trim() || this.state() || this.facet() || this.practice() || this.tag()));

  readonly tags = signal<Tag[]>([]);
  readonly disciplines = signal<Discipline[]>([]);

  get states() { return this.enums.values('PublicationState', ['Draft', 'Published', 'Archived']); }
  get facets() { return this.enums.values('FacetKind', ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance']); }

  private readonly reload = signal(0);
  readonly read = toSignal(
    toObservable(computed(() => ({
      id: this.session.portfolio()?.id, n: this.reload(), q: this.words().trim(), state: this.state(), facet: this.facet(),
      practice: this.practice(), tag: this.tag(), page: this.pageNumber()
    }))).pipe(
      // Words are typed a letter at a time; the request waits for a pause.
      debounceTime(200),
      distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
      switchMap(({ id, q, state, facet, practice, tag, page }) => !id
        ? of<Read>({ page: null, problem: null, loading: true })
        : this.work.list(id, page, 50, { q, state, facets: facet ? [facet] : null, disciplines: practice ? [practice] : null, tags: tag ? [tag] : null }).pipe(
          map(p => ({ page: p, problem: null, loading: false } as Read)),
          catchError((e: ApiProblem) => of<Read>({ page: null, problem: e.detail || e.title || 'the server did not answer', loading: false })),
          startWith<Read>({ page: null, problem: null, loading: true })
        ))
    ),
    { initialValue: { page: null, problem: null, loading: true } as Read }
  );

  /** The rows; while a fresh read is on its way the last ones stay, so an action does not blank the list. */
  readonly items = linkedSignal<Read, WorkItemSummary[]>({
    source: () => this.read(),
    computation: (r, prev) => r.page?.items ?? (r.loading && prev ? prev.value : [])
  });
  readonly lead = computed(() => {
    const p = this.read().page;
    if (!p) return '';
    return this.narrowed() ? `${count(p.totalCount, 'piece')} match.` : `${count(p.totalCount, 'piece')}.`;
  });

  readonly busy = signal<string | null>(null);
  readonly confirming = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    // The address sets the filters: on arrival, and whenever a link changes it under the screen.
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      this.words.set(q.get('q') ?? '');
      this.state.set(q.get('state') ?? '');
      this.facet.set(q.get('kind') ?? '');
      this.tag.set(q.get('tag') ?? '');
      this.practice.set(q.get('practice') ?? '');
      this.pageNumber.set(Math.max(1, Number(q.get('page')) || 1));
    });
    // ...and the filters write the address back, replacing the entry so typing is not a history.
    effect(() => {
      const params = {
        q: this.words().trim() || null, state: this.state() || null, kind: this.facet() || null,
        tag: this.tag() || null, practice: this.practice() || null, page: this.pageNumber() > 1 ? this.pageNumber() : null
      };
      untracked(() => {
        const now = this.route.snapshot.queryParamMap;
        const same = Object.entries(params).every(([k, v]) => (now.get(k) ?? null) === (v === null ? null : String(v)));
        if (!same) void this.router.navigate([], { relativeTo: this.route, queryParams: params, replaceUrl: true });
      });
    });
    void firstValueFrom(this.work.tags()).then(t => this.tags.set([...t].sort((a, b) => a.name.localeCompare(b.name))), () => { /* the tag filter stays away */ });
    void firstValueFrom(this.api.disciplines()).then(d => this.disciplines.set(d), () => { /* the practice filter stays away */ });
  }

  clear(): void {
    this.words.set('');
    this.state.set('');
    this.facet.set('');
    this.practice.set('');
    this.tag.set('');
    this.pageNumber.set(1);
  }

  retry(): void { this.reload.update(n => n + 1); }

  async publish(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.publish(w.id)); }
  async unpublish(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.unpublish(w.id)); }

  /** Files a published piece away as finished - not a draft to come back to, not a deletion. */
  async archive(w: WorkItemSummary): Promise<void> { await this.act(w, () => this.api.archive(w.id)); }

  async toBin(w: WorkItemSummary): Promise<void> {
    if (await this.act(w, () => this.work.delete(w.id))) this.note.set({ text: `${w.title} is in the bin. It can be restored from there.`, bad: false });
    this.confirming.set(null);
  }

  /** A copy to start the next piece from; the editor opens on it. */
  async duplicate(w: WorkItemSummary): Promise<void> {
    const portfolio = this.session.portfolio()?.id;
    if (!portfolio) return;
    this.busy.set(w.id);
    this.note.set(null);
    try {
      const made = await duplicateWork({ admin: this.api, work: this.work, facets: this.facetsApi, site: this.site }, portfolio, w.id);
      const note = made.missed.length
        ? `A copy of ${w.title} is made, as a draft, without ${made.missed.join(', ')} - those did not go through.`
        : `A copy of ${w.title} is made, as a draft. Change what makes it a different piece.`;
      await this.router.navigate(['/admin/work', made.id], { state: { note } });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.notes.update(n => ({ ...n, [w.id]: `No copy made: ${p.detail || p.title || 'that did not go through'}` }));
    } finally {
      this.busy.set(null);
    }
  }

  kinds(facets: readonly string[]): string { return facets.map(f => this.facetName(f)).join(', '); }
  facetName(f: string): string { return FACET_NAMES[f as FacetKind] ?? f; }
  thumb(key: string): string { return this.api.mediaUrl(key); }
  text(e: Event): string { return (e.target as HTMLInputElement).value; }

  /** Answers whether the call went through; a refusal is shown on the row. */
  private async act(w: WorkItemSummary, call: () => ReturnType<AdminApi['publish']>): Promise<boolean> {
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
