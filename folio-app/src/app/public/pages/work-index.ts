import { NgTemplateOutlet, isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, PLATFORM_ID, computed, effect, inject, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon, Ring, RingItem } from 'design';
import { cardCover } from '../media/cover';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Page, WorkItemSummary } from '../../core/api/models';
import { ALL_FACES, SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { FACET, FACET_ICON, facetKinds, label } from '../sections/labels';
import { WorkRows } from '../sections/work-rows';
import { PageState } from './page-state';

/** One filter pill: its words, whether it is the chosen one, and the query it sets. */
interface Pill { label: string; on: boolean; params: Record<string, string | null>; remove?: boolean }
interface FilterGroup { key: 'facet' | 'discipline' | 'tag'; label: string; pills: Pill[] }

/**
 * The index - FRONTEND-DESIGN §2, §10, as the owner set it on 2026-10-08.
 *
 * The title and the real count; then the filters as 36px pills on a glass bar that stays under
 * the header while the index scrolls - Type, Practice and Tag as three labelled rows on a wide
 * screen, one scrolling row on a phone with a Filters button that opens the whole set in a sheet;
 * then the pieces as the same editorial rows Home uses (every row uniform here, no lead), or, with
 * the Grid toggle, as a plain grid of covers; then the pages as numbered pills.
 *
 * Every choice is the address: `?facet=`, `?discipline=`, `?tag=`, `?view=grid`, `?page=` - so a
 * filtered index can be sent, the server renders it, and Back steps back through it. The chips are
 * the vocabulary's names; only what something is filed under is offered, so no chip leads to an
 * empty index.
 */
@Component({
  selector: 'folio-work-index',
  imports: [WorkRows, RouterLink, PageState, Icon, Ring, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'folio-container' },
  template: `
    <header class="index__head">
      <div class="index__titles">
        <h1 class="index__title">Work</h1>
        @if (page(); as p) {
          <p class="index__count">{{ p.totalCount }} {{ p.totalCount === 1 ? 'piece' : 'pieces' }}</p>
        } @else if (!problem()) {
          <span class="index__count index__count--sk folio-skeleton" aria-hidden="true"></span>
        }
      </div>
      <nav class="index__views" aria-label="Show the work as">
        <a class="folio-chip" routerLink="/work" [queryParams]="{ view: null }" queryParamsHandling="merge" [attr.aria-current]="view() === 'list' ? 'true' : null"><folio-icon name="menu" />List</a>
        <a class="folio-chip" routerLink="/work" [queryParams]="{ view: 'grid' }" queryParamsHandling="merge" [attr.aria-current]="view() === 'grid' ? 'true' : null"><folio-icon name="layout" />Grid</a>
      </nav>
    </header>

    <!-- The ring: the face's work turning, before the index narrows it. -->
    @if (!filtered() && ringItems().length > 2) {
      <folio-ring class="index__ring" [items]="ringItems()" label="The work" open="Open" />
    }

    <ng-template #pillsOf let-group>
      @for (pill of group.pills; track pill.label) {
        <a class="folio-chip" routerLink="/work" [queryParams]="pill.params" queryParamsHandling="merge"
           [attr.aria-current]="pill.on ? 'true' : null">{{ pill.label }}</a>
      }
    </ng-template>

    @if (groups().length) {
      <div class="index__bar">
        <!-- A wide screen: a labelled row for each kind of filter. -->
        <nav class="filters filters--wide" aria-label="Narrow the work">
          @for (g of groups(); track g.key) {
            <div class="filters__group" role="group" [attr.aria-label]="g.label">
              <span class="filters__label" aria-hidden="true">{{ g.label }}</span>
              <div class="filters__pills"><ng-container *ngTemplateOutlet="pillsOf; context: { $implicit: g }" /></div>
            </div>
          }
          @if (filtered()) {
            <a class="folio-button folio-button--ghost folio-button--small filters__clear" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge">Clear filters</a>
          }
        </nav>

        <!-- A phone: one row that scrolls sideways - the sheet's button, the kinds, and whatever else is chosen. -->
        <nav class="filters filters--narrow" aria-label="Narrow the work">
          <button type="button" class="folio-chip filters__open" aria-haspopup="dialog" (click)="openSheet()">
            <folio-icon name="filter" />Filters@if (activeCount()) {<span class="filters__n">{{ activeCount() }}</span>}
          </button>
          <div class="filters__scroll">
            @if (typeGroup(); as t) { <ng-container *ngTemplateOutlet="pillsOf; context: { $implicit: t }" /> }
            @for (pill of chosen(); track pill.label) {
              <a class="folio-chip" routerLink="/work" [queryParams]="pill.params" queryParamsHandling="merge" aria-current="true"
                 [attr.aria-label]="'Remove ' + pill.label">{{ pill.label }}<folio-icon name="close" /></a>
            }
          </div>
        </nav>
      </div>

      <dialog #sheet class="sheet" aria-labelledby="sheet-title" (click)="backdrop($event)">
        <div class="sheet__inner">
          <header class="sheet__head">
            <h2 class="sheet__title" id="sheet-title">Filters</h2>
            <button type="button" class="folio-button folio-button--ghost folio-button--icon" aria-label="Close the filters" (click)="closeSheet()"><folio-icon name="close" /></button>
          </header>
          <div class="sheet__body">
            @for (g of groups(); track g.key) {
              <section class="sheet__group" [attr.aria-labelledby]="'sheet-' + g.key">
                <h3 class="filters__label" [id]="'sheet-' + g.key">{{ g.label }}</h3>
                <div class="sheet__pills"><ng-container *ngTemplateOutlet="pillsOf; context: { $implicit: g }" /></div>
              </section>
            }
          </div>
          <footer class="sheet__foot">
            @if (filtered()) {
              <a class="folio-button folio-button--ghost" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge">Clear</a>
            }
            <button type="button" class="folio-button folio-button--primary" (click)="closeSheet()">
              @if (page(); as p) { Show {{ p.totalCount }} {{ p.totalCount === 1 ? 'piece' : 'pieces' }} } @else { Show the work }
            </button>
          </footer>
        </div>
      </dialog>
    }

    @if (unknown(); as u) {
      <div class="index__empty">
        <p class="index__empty-line">There is no {{ u.what }} called “{{ u.slug }}” here.</p>
        <p class="index__empty-note">It may have been renamed since the link was made.</p>
        <a class="folio-button folio-button--secondary" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge">Show every piece</a>
      </div>
    } @else if (page(); as p) {
      @if (p.items.length) {
        <folio-work-rows class="index__rows" [items]="p.items" [view]="view()" [level]="2" [eager]="p.pageNumber === 1" />

        @if (pages().length) {
          <nav class="pager" aria-label="Pages of work">
            @if (p.hasPrevious) {
              <a class="folio-button folio-button--secondary folio-button--small folio-button--icon" routerLink="/work" [queryParams]="{ page: p.pageNumber - 1 === 1 ? null : p.pageNumber - 1 }" queryParamsHandling="merge" rel="prev" aria-label="Previous page"><folio-icon name="chevron-left" /></a>
            } @else {
              <span class="folio-button folio-button--secondary folio-button--small folio-button--icon" aria-disabled="true" aria-hidden="true"><folio-icon name="chevron-left" /></span>
            }
            <ol class="pager__pages">
              @for (n of pages(); track $index) {
                <li>
                  @if (n === null) {
                    <span class="pager__gap" aria-hidden="true">…</span>
                  } @else {
                    <a class="folio-chip pager__page" routerLink="/work" [queryParams]="{ page: n === 1 ? null : n }" queryParamsHandling="merge"
                       [attr.aria-current]="n === p.pageNumber ? 'page' : null" [attr.aria-label]="'Page ' + n">{{ n }}</a>
                  }
                </li>
              }
            </ol>
            @if (p.hasNext) {
              <a class="folio-button folio-button--secondary folio-button--small folio-button--icon" routerLink="/work" [queryParams]="{ page: p.pageNumber + 1 }" queryParamsHandling="merge" rel="next" aria-label="Next page"><folio-icon name="chevron-right" /></a>
            } @else {
              <span class="folio-button folio-button--secondary folio-button--small folio-button--icon" aria-disabled="true" aria-hidden="true"><folio-icon name="chevron-right" /></span>
            }
            <p class="pager__where" aria-live="polite">{{ range() }} of {{ p.totalCount }}</p>
          </nav>
        }
      } @else {
        <div class="index__empty">
          @if (filtered()) {
            <p class="index__empty-line">Nothing under {{ filterWords() }} yet.</p>
            <p class="index__empty-note">The filters are narrower than the work. Clear them to see every piece.</p>
            <a class="folio-button folio-button--secondary" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge">Clear the filters</a>
          } @else if (site.profession(); as face) {
            <p class="index__empty-line">Nothing is published as {{ face.title }} yet.</p>
            <p class="index__empty-note">The other sides of the portfolio have work up.</p>
            <a class="folio-button folio-button--secondary" routerLink="/work" [queryParams]="everyFace()">See every piece</a>
          } @else {
            <p class="index__empty-line">Nothing is published yet.</p>
            <p class="index__empty-note">The rest of the portfolio is a page away.</p>
            <a class="folio-button folio-button--secondary" routerLink="/about" [queryParams]="site.carried()">About</a>
          }
        </div>
      }
    } @else if (problem()) {
      <folio-page-state [problem]="problem()" [retry]="again" shape="grid" />
    } @else {
      <p class="folio-visually-hidden" role="status">Loading the work</p>
      <folio-work-rows class="index__rows" [skeleton]="6" [view]="view()" [level]="2" />
    }
  `,
  styles: `
    :host { display: block; padding-block-end: var(--folio-section); }

    /* ---- the head: the title, the count, the view -------------------------------------------- */
    .index__head {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-end;
      justify-content: space-between;
      gap: 16px 24px;
      padding-block: 40px 24px;
    }
    @media (min-width: 960px) { .index__head { padding-block: 64px 32px; } }
    .index__titles { display: flex; align-items: baseline; gap: 16px; flex-wrap: wrap; }
    .index__title { margin: 0; font-size: var(--folio-step-4); letter-spacing: -0.025em; color: var(--folio-text-title); }
    .index__count {
      margin: 0;
      font-family: var(--folio-font-mono);
      font-size: 0.8125rem;
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
    .index__count--sk { display: inline-block; block-size: 1.1em; inline-size: 5rem; }
    .index__views { display: flex; gap: 8px; }
    .index__ring { display: block; margin-block: 0 40px; }

    /* ---- the bar: glass, under the header, the gutter wide ------------------------------------ */
    .index__bar {
      position: sticky;
      inset-block-start: var(--folio-header-height);
      z-index: 5;
      margin-inline: calc(-1 * var(--folio-gutter));
      margin-block-end: 24px;
      padding: 12px var(--folio-gutter);
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge);
      border-block: 1px solid var(--folio-border);
    }
    @media (min-width: 960px) { .index__bar { margin-block-end: 32px; } }

    .filters--wide { display: none; }
    .filters--narrow { display: flex; align-items: center; gap: 8px; }
    @media (min-width: 768px) {
      .filters--wide { display: grid; gap: 8px; }
      .filters--narrow { display: none; }
    }
    .filters__group { display: grid; grid-template-columns: 5.5rem minmax(0, 1fr); align-items: center; gap: 12px; }
    .filters__label { margin: 0; font-family: var(--folio-font-text); font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text-muted); }
    .filters__pills, .sheet__pills { display: flex; flex-wrap: wrap; gap: 8px; padding-block: 4px; }
    .filters__clear { justify-self: end; }

    .filters__scroll {
      display: flex;
      gap: 8px;
      min-inline-size: 0;
      overflow-x: auto;
      overscroll-behavior-x: contain;
      scrollbar-width: none;
      padding-block: 4px;
    }
    .filters__scroll::-webkit-scrollbar { display: none; }
    .filters__open { flex-shrink: 0; }
    .filters__n {
      display: inline-grid;
      place-items: center;
      min-inline-size: 20px;
      block-size: 20px;
      padding-inline: 6px;
      border-radius: var(--folio-radius-pill);
      background: var(--folio-text-title);
      color: var(--folio-bg);
      font-size: 0.75rem;
      font-variant-numeric: tabular-nums;
    }

    /* ---- the sheet: the whole set of filters, from the bottom edge ---------------------------- */
    .sheet {
      position: fixed;
      inset: auto 0 0 0;
      margin: 0;
      inline-size: 100%;
      max-inline-size: none;
      max-block-size: 85dvh;
      padding: 0;
      border: 0;
      border-start-start-radius: var(--folio-radius-control);
      border-start-end-radius: var(--folio-radius-control);
      background: var(--folio-surface);
      color: var(--folio-text);
      box-shadow: var(--folio-shadow-float);
    }
    .sheet[open] { animation: sheet-rise var(--folio-duration-medium) var(--folio-ease); }
    @keyframes sheet-rise { from { translate: 0 24px; opacity: 0.4; } }
    .sheet::backdrop { background: color-mix(in oklab, var(--folio-text-title) 45%, transparent); }
    .sheet__inner { display: grid; grid-template-rows: auto minmax(0, 1fr) auto; max-block-size: 85dvh; }
    .sheet__head { display: flex; align-items: center; justify-content: space-between; padding: 8px 8px 8px var(--folio-gutter); border-block-end: 1px solid var(--folio-border); }
    .sheet__title { margin: 0; font-size: var(--folio-step-1); }
    .sheet__body { display: grid; gap: 24px; padding: 24px var(--folio-gutter); overflow-y: auto; }
    .sheet__group { display: grid; gap: 8px; }
    .sheet__foot { display: flex; justify-content: flex-end; gap: 12px; padding: 12px var(--folio-gutter); border-block-start: 1px solid var(--folio-border); }

    /* ---- empty: one line that says what happened, one that says why, one way on --------------- */
    .index__empty { display: grid; gap: 12px; justify-items: start; padding-block: 48px 64px; }
    .index__empty-line {
      margin: 0;
      max-inline-size: 24ch;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-3);
      font-weight: 600;
      line-height: 1.15;
      letter-spacing: -0.02em;
      color: var(--folio-text-title);
      text-wrap: balance;
    }
    .index__empty-note { margin: 0 0 12px; color: var(--folio-text-muted); }

    /* ---- the pages, as numbered pills ---------------------------------------------------------- */
    .pager { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding-block-start: 40px; }
    .pager__pages { display: flex; flex-wrap: wrap; gap: 8px; margin: 0; padding: 0; list-style: none; }
    .pager__page { min-inline-size: var(--folio-control-height-small); justify-content: center; font-variant-numeric: tabular-nums; }
    .pager__gap { display: inline-grid; place-items: center; min-inline-size: 24px; color: var(--folio-text-faint); }
    .pager__where {
      margin: 0 0 0 auto;
      font-family: var(--folio-font-mono);
      font-size: 0.8125rem;
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
  `
})
export class WorkIndex {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  private static readonly KINDS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'];

  /** The query that clears every filter (and the page), leaving the face, the language and the view. */
  readonly cleared = { facet: null, discipline: null, tag: null, page: null };

  private readonly query = toSignal(this.route.queryParamMap.pipe(map(q => ({
    facet: q.get('facet'),
    discipline: q.get('discipline'),
    tag: q.get('tag'),
    view: q.get('view') === 'grid' ? 'grid' as const : 'list' as const,
    page: Math.max(1, Number(q.get('page') ?? '1') || 1)
  }))), { initialValue: { facet: null, discipline: null, tag: null as string | null, view: 'list' as const, page: 1 } });

  readonly facet = computed(() => this.query().facet);
  readonly discipline = computed(() => this.query().discipline);
  readonly tag = computed(() => this.query().tag);
  /** Rows, or the plain grid of covers: `?view=grid`. */
  readonly view = computed<'list' | 'grid'>(() => this.query().view);

  readonly filtered = computed(() => !!(this.facet() || this.discipline() || this.tag()));

  /**
   * Every piece this face shows, unfiltered, read once per face and language: the Type chips
   * offer only the kinds something is published under, so no chip leads to an empty index.
   */
  private readonly everything = toSignal(
    toObservable(computed(() => ({ face: this.site.disciplineIds(), lang: this.site.language() }))).pipe(
      switchMap(r => this.api.work(this.site.slug, { disciplineIds: r.face }, 1, 100, r.lang).pipe(catchError(() => of(null))))
    ),
    { initialValue: null }
  );

  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  /** The face's pieces on the ring, twelve at most, each with its cover and its mono line. */
  readonly ringItems = computed<RingItem[]>(() =>
    (this.everything()?.items ?? []).slice(0, 12).map(item => {
      const c = cardCover(item.coverImage, this.inBrowser);
      const q = Object.entries(this.site.carried()).filter((e): e is [string, string] => !!e[1]);
      return {
        id: item.id,
        title: item.title,
        summary: item.summary,
        href: `/work/${item.slug}` + (q.length ? '?' + new URLSearchParams(q).toString() : ''),
        meta: [
          item.facets.map(f => label(FACET, f)).join(' · ') || null,
          item.publishedAt?.slice(0, 4) ?? null,
          this.site.disciplineNames(item.disciplineIds)[0] ?? null
        ].filter((m): m is string => !!m).join(' · '),
        coverUrl: c?.url ?? null,
        coverAlt: c?.alt ?? '',
        coverWidth: c?.width ?? null,
        coverHeight: c?.height ?? null,
        coverSources: c?.sources ?? [],
        color: c?.color ?? null
      };
    }));

  /** The kinds published under this face, in the vocabulary's order; the chosen one always stays. */
  readonly facets = computed(() => {
    const used = new Set((this.everything()?.items ?? []).flatMap(i => i.facets));
    const current = this.facet();
    return WorkIndex.KINDS.filter(k => used.has(k) || k === current);
  });

  /** The owner's tags, as chips - only the ones at least one listed piece is filed under. */
  readonly tags = computed(() => {
    const all = this.site.vocabulary()?.tags ?? [];
    const used = new Set((this.page()?.items ?? []).flatMap(i => i.tagIds ?? []));
    const current = this.tag();
    return all.filter(t => used.has(t.id) || t.slug === current);
  });

  /** The tag chip is by slug in the URL - readable - and by id on the wire. */
  private readonly tagId = computed(() => {
    const slug = this.tag();
    return slug ? this.site.vocabulary()?.tags.find(t => t.slug === slug)?.id ?? null : null;
  });

  /** The practices a reader can narrow to: the face's own when there is a face, else all. */
  readonly practices = computed(() => {
    const all = this.site.vocabulary()?.disciplines ?? [];
    const face = this.site.disciplineIds();
    return face ? face.map(id => all.find(d => d.id === id)).filter((d): d is (typeof all)[number] => !!d) : all;
  });

  readonly practiceName = computed(() => this.practices().find(d => d.slug === this.discipline())?.name ?? '');

  /** The discipline chip is by slug in the URL - readable - and by id on the wire. */
  private readonly disciplineId = computed(() => {
    const slug = this.discipline();
    return slug ? this.site.vocabulary()?.disciplines.find(d => d.slug === slug)?.id ?? null : null;
  });

  /**
   * The filters as groups of pills, each only when there is something to choose between - the
   * same data for the wide bar, the phone's row and the sheet.
   */
  readonly groups = computed<FilterGroup[]>(() => {
    const groups: FilterGroup[] = [];
    const facet = this.facet();
    if (this.facets().length > 1 || facet) {
      groups.push({ key: 'facet', label: 'Type', pills: [
        { label: 'All', on: !facet, params: { facet: null, page: null } },
        ...this.facets().map(f => ({ label: this.facetLabel(f), on: facet === f, params: { facet: f, page: null } }))
      ] });
    }
    const discipline = this.discipline();
    if (this.practices().length > 1) {
      groups.push({ key: 'discipline', label: 'Practice', pills: [
        { label: 'All', on: !discipline, params: { discipline: null, page: null } },
        ...this.practices().map(d => ({ label: d.name, on: discipline === d.slug, params: { discipline: d.slug, page: null } }))
      ] });
    }
    const tag = this.tag();
    if (this.tags().length) {
      groups.push({ key: 'tag', label: 'Tag', pills: [
        { label: 'All', on: !tag, params: { tag: null, page: null } },
        ...this.tags().map(t => ({ label: t.name, on: tag === t.slug, params: { tag: t.slug, page: null } }))
      ] });
    }
    return groups;
  });

  /** On a phone the kinds stay in the row; the practice and the tag live in the sheet. */
  readonly typeGroup = computed(() => this.groups().find(g => g.key === 'facet') ?? null);

  /** A practice or a tag chosen in the sheet, shown in the phone's row so it can be taken off. */
  readonly chosen = computed<Pill[]>(() =>
    this.groups()
      .filter(g => g.key !== 'facet')
      .flatMap(g => g.pills.filter(p => p.on && p.label !== 'All').map(p => ({ ...p, params: { [g.key]: null, page: null }, remove: true })))
  );

  readonly activeCount = computed(() => [this.facet(), this.discipline(), this.tag()].filter(Boolean).length);

  /**
   * Re-queried when the route's query changes and when the vocabulary arrives - a discipline
   * chip is a slug in the address and an id on the wire, and the id is not known until the
   * vocabulary is. The view is not part of the read: rows and grid show the same page.
   */
  private readonly request = computed(() => {
    const { facet, discipline, tag, page } = this.query();
    return {
      facet, discipline, tag, page, disciplineId: this.disciplineId(), tagId: this.tagId(),
      face: this.site.disciplineIds(), lang: this.site.language()
    };
  }, { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) });

  /** "Try again" on a failed read asks it again. */
  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  private readonly loaded = toSignal(
    combineLatest([toObservable(this.request), toObservable(this.attempt)]).pipe(
      switchMap(([r]) =>
        (r.discipline && !r.disciplineId) || (r.tag && !r.tagId)
          ? of(EMPTY_READ) // the slug is known, the id is not yet: wait rather than show everything
          : this.api.work(this.site.slug, {
              facets: r.facet ? [r.facet] : null,
              // A chip narrows to one discipline; otherwise the face decides.
              disciplineIds: r.disciplineId ? [r.disciplineId] : r.face,
              tagIds: r.tagId ? [r.tagId] : null
            }, r.page, 12, r.lang).pipe(
              map(p => ({ page: p as Page<WorkItemSummary> | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ page: null as Page<WorkItemSummary> | null, problem })),
              startWith(EMPTY_READ)
            )
      )
    ),
    { initialValue: EMPTY_READ }
  );

  readonly page = computed(() => this.loaded().page);
  /** This page's own failure first; the portfolio's when the site itself could not be read. */
  readonly problem = computed(() => this.loaded().problem ?? this.site.problem());

  /** The page numbers to offer: the first, the last, and the ones either side of this one. */
  readonly pages = computed<(number | null)[]>(() => {
    const p = this.page();
    if (!p || p.totalPages <= 1) return [];
    const n = p.totalPages;
    const c = p.pageNumber;
    const want = [...new Set([1, c - 1, c, c + 1, n])].filter(x => x >= 1 && x <= n).sort((a, b) => a - b);
    const out: (number | null)[] = [];
    let last = 0;
    for (const x of want) {
      if (x - last > 1) out.push(null);
      out.push(x);
      last = x;
    }
    return out;
  });

  /** "13–24": the pieces on this page, counted from the size the server paged by. */
  readonly range = computed(() => {
    const p = this.page();
    if (!p || p.items.length === 0) return '0';
    const from = (p.pageNumber - 1) * p.pageSize + 1;
    return `${from}–${from + p.items.length - 1}`;
  });

  /**
   * A tag or a practice in the address that the vocabulary does not have - an old link, a typo.
   * Known only once the vocabulary has arrived; until then the page waits, and after it the
   * reader is told, rather than waiting for ever on an id that will never come.
   */
  readonly unknown = computed<{ what: string; slug: string } | null>(() => {
    const v = this.site.vocabulary();
    if (!v) return null;
    const d = this.discipline();
    if (d && !this.disciplineId()) return { what: 'practice', slug: d };
    const t = this.tag();
    if (t && !this.tagId()) return { what: 'tag', slug: t };
    return null;
  });

  /** The index with every face's work: the face switched off for this one link. */
  readonly everyFace = computed(() => ({ ...this.site.carried(), as: ALL_FACES }));

  /** "Game, Backend, Unity" - what the filters narrowed to, in words. */
  readonly filterWords = computed(() => {
    const words = [
      this.facet() ? this.facetLabel(this.facet()!) : '',
      this.discipline() ? this.practiceName() : '',
      this.tag() ? this.site.vocabulary()?.tags.find(t => t.slug === this.tag())?.name ?? this.tag()! : ''
    ].filter(Boolean);
    return words.join(', ') || 'that';
  });

  private readonly sheet = viewChild<ElementRef<HTMLDialogElement>>('sheet');

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(null, { title: `Work – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }

  openSheet(): void {
    this.sheet()?.nativeElement.showModal();
  }

  closeSheet(): void {
    this.sheet()?.nativeElement.close();
  }

  /** A press on the dimmed page around the sheet closes it. */
  backdrop(event: MouseEvent): void {
    if (event.target === this.sheet()?.nativeElement) this.closeSheet();
  }

  facetLabel(f: string): string {
    return label(FACET, f);
  }

  facetIcon(f: string) {
    return FACET_ICON[f] ?? 'link';
  }

  facetKinds = facetKinds;
}

const EMPTY_READ = { page: null as Page<WorkItemSummary> | null, problem: null as ApiProblem | null };
