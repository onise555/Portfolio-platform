import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Page, WorkItemSummary } from '../../core/api/models';
import { ALL_FACES, SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { FACET, FACET_ICON, facetKinds, label } from '../sections/labels';
import { WorkRows } from '../sections/work-rows';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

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
  imports: [WorkRows, RouterLink, PageState, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'folio-container' },
  template: `
    <header class="index__head">
      <div class="index__titles">
        <h1 class="index__title">Work</h1>
        @if (page(); as p) {
          <p class="index__count">{{ p.totalCount }} {{ p.totalCount === 1 ? ('piece' | t) : ('pieces' | t) }}</p>
        } @else if (!problem()) {
          <span class="index__count index__count--sk folio-skeleton" aria-hidden="true"></span>
        }
      </div>
      <nav class="index__views" [attr.aria-label]="'Show the work as' | t">
        <a class="index__view" routerLink="/work" [queryParams]="{ view: null }" queryParamsHandling="merge" [attr.aria-current]="view() === 'grid' ? 'true' : null" [attr.aria-label]="'Grid' | t"><folio-icon name="layout" /><span class="index__view-word">{{ 'Grid' | t }}</span></a>
        <a class="index__view" routerLink="/work" [queryParams]="{ view: 'list' }" queryParamsHandling="merge" [attr.aria-current]="view() === 'list' ? 'true' : null" [attr.aria-label]="'List' | t"><folio-icon name="menu" /><span class="index__view-word">{{ 'List' | t }}</span></a>
      </nav>
    </header>

    <!-- The sheet's .filters: one panel, the kinds with their counts on the left, the practices and
         the tags on the right; everything wraps, nothing scrolls sideways. -->
    @if (kindPills().length > 1 || sidePills().length) {
      <nav class="index__bar" [attr.aria-label]="'Narrow the work' | t">
        @if (kindPills().length > 1) {
          <div class="index__set" role="group" [attr.aria-label]="'Type' | t">
            @for (pill of kindPills(); track pill.label) {
              <a class="folio-chip" routerLink="/work" [queryParams]="pill.params" queryParamsHandling="merge"
                 [attr.aria-current]="pill.on ? 'true' : null">{{ pill.label }}@if (pill.count !== null) {<small>{{ pill.count }}</small>}</a>
            }
          </div>
        }
        @if (sidePills().length || filtered()) {
          <div class="index__set index__set--side" [class.index__set--on]="sideOn()" role="group" [attr.aria-label]="'Tag' | t">
            @for (pill of sidePills(); track pill.key) {
              <a class="folio-chip" routerLink="/work" [queryParams]="pill.params" queryParamsHandling="merge"
                 [attr.aria-current]="pill.on ? 'true' : null">{{ pill.label }}</a>
            }
            @if (filtered()) {
              <a class="folio-button folio-button--ghost folio-button--small index__clear" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge"><folio-icon name="close" />{{ 'Clear filters' | t }}</a>
            }
          </div>
        }
      </nav>
    }

    @if (unknown(); as u) {
      <div class="index__empty">
        <p class="index__empty-line">{{ 'There is no {what} called “{slug}” here.' | t: { what: (u.what | t), slug: u.slug } }}</p>
        <p class="index__empty-note">{{ 'It may have been renamed since the link was made.' | t }}</p>
        <a class="folio-button folio-button--secondary" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge">{{ 'Show every piece' | t }}</a>
      </div>
    } @else if (page(); as p) {
      @if (p.items.length) {
        <folio-work-rows class="index__rows" [items]="p.items" [view]="view()" [level]="2" [eager]="p.pageNumber === 1" [lead]="leadFirst()" />

        @if (pages().length) {
          <nav class="pager" [attr.aria-label]="'Pages of work' | t">
            @if (p.hasPrevious) {
              <a class="folio-button folio-button--secondary folio-button--small folio-button--icon" routerLink="/work" [queryParams]="{ page: p.pageNumber - 1 === 1 ? null : p.pageNumber - 1 }" queryParamsHandling="merge" rel="prev" [attr.aria-label]="'Previous page' | t"><folio-icon name="chevron-left" /></a>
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
              <a class="folio-button folio-button--secondary folio-button--small folio-button--icon" routerLink="/work" [queryParams]="{ page: p.pageNumber + 1 }" queryParamsHandling="merge" rel="next" [attr.aria-label]="'Next page' | t"><folio-icon name="chevron-right" /></a>
            } @else {
              <span class="folio-button folio-button--secondary folio-button--small folio-button--icon" aria-disabled="true" aria-hidden="true"><folio-icon name="chevron-right" /></span>
            }
            <p class="pager__where" aria-live="polite">{{ '{range} of {total}' | t: { range: range(), total: p.totalCount } }}</p>
          </nav>
        }
      } @else {
        <div class="index__empty">
          @if (filtered()) {
            <p class="index__empty-line">{{ 'Nothing under {filters} yet.' | t: { filters: filterWords() } }}</p>
            <p class="index__empty-note">{{ 'The filters are narrower than the work. Clear them to see every piece.' | t }}</p>
            <a class="folio-button folio-button--secondary" routerLink="/work" [queryParams]="cleared" queryParamsHandling="merge">{{ 'Clear the filters' | t }}</a>
          } @else if (site.profession(); as face) {
            <p class="index__empty-line">{{ 'Nothing is published as {face} yet.' | t: { face: face.title } }}</p>
            <p class="index__empty-note">{{ 'The other sides of the portfolio have work up.' | t }}</p>
            <a class="folio-button folio-button--secondary" routerLink="/work" [queryParams]="everyFace()">{{ 'See every piece' | t }}</a>
          } @else {
            <p class="index__empty-line">{{ 'Nothing is published yet.' | t }}</p>
            <p class="index__empty-note">{{ 'The rest of the portfolio is a page away.' | t }}</p>
            <a class="folio-button folio-button--secondary" routerLink="/about" [queryParams]="site.carried()">About</a>
          }
        </div>
      }
    } @else if (problem()) {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Loading the work" unreadable="The work could not be read just now." shape="grid" />
    } @else {
      <p class="folio-visually-hidden" role="status">{{ 'Loading the work' | t }}</p>
      <folio-work-rows class="index__rows" [skeleton]="6" [view]="view()" [level]="2" />
    }
  `,
  styles: `
    /* The sheet's Work page: .pg (32 above, 24 to the bar), the bar 36 above the grid (28 on a
       phone), the grid 72 above the footer (56). */
    :host { display: block; padding-block-end: 72px; }
    @media (max-width: 600px) { :host { padding-block-end: 56px; } }

    /* ---- the head: the title at the sheet's h1, the count in mono beside it, the view -------- */
    .index__head {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-end;
      justify-content: space-between;
      gap: 16px 20px;
      padding-block: 32px 24px;
    }
    @media (max-width: 600px) { .index__head { padding-block: 16px 18px; } }
    .index__titles { display: flex; align-items: baseline; gap: 12px; flex-wrap: wrap; min-inline-size: 0; }
    .index__title { margin: 0; font-size: var(--folio-type-h1); font-weight: 600; line-height: 1.05; letter-spacing: -0.035em; color: var(--folio-text-title); }
    .index__count {
      margin: 0;
      font-family: var(--folio-font-mono);
      font-size: var(--folio-text-meta);
      letter-spacing: var(--folio-tracking-meta);
      text-transform: var(--folio-caps);
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
    .index__count--sk { display: inline-block; block-size: 1.1em; inline-size: 5rem; }
    /* The view: a segmented control, the chosen one on the surface pill; icons only on a phone. */
    .index__views { display: inline-flex; gap: 2px; padding: 3px; border-radius: 10px; background: var(--folio-raised); }
    .index__view {
      display: inline-flex; align-items: center; gap: 6px;
      block-size: 32px; padding: 0 12px;
      border-radius: 8px;
      color: var(--folio-text-muted);
      font-size: 0.875rem; font-weight: 500; text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease), background-color var(--folio-duration-small) var(--folio-ease);
    }
    .index__view folio-icon { inline-size: 16px; block-size: 16px; vertical-align: 0; }
    .index__view:hover { color: var(--folio-text-title); }
    .index__view[aria-current] { background: var(--folio-surface); color: var(--folio-text-title); box-shadow: 0 1px 2px rgb(0 0 0 / 0.08); }
    .index__view:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    @media (max-width: 600px) { .index__view-word { display: none; } .index__view { padding: 0 10px; } }

    /* ---- the bar: the sheet's .filters - a panel under a hairline, chips on the surface -------- */
    .index__bar {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 12px 16px;
      margin-block: 12px 36px;
      padding: 12px 14px;
      border: 1px solid var(--folio-border);
      border-radius: 14px;
      background: var(--folio-ground);
    }
    @media (max-width: 600px) { .index__bar { gap: 8px; margin-block: 10px 28px; padding: 10px 12px; } }
    .index__set { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; min-inline-size: 0; }
    .index__set--side { justify-content: flex-end; }
    /* A phone: the kinds only, as the sheet - the tags come back while one of them is chosen, so it can be let go. */
    @media (max-width: 600px) { .index__set--side { justify-content: flex-start; } .index__set--side:not(.index__set--on) { display: none; } .index__set small { display: none; } }
    .index__bar .folio-chip { background: var(--folio-surface); }
    .index__bar .folio-chip[aria-current] { background: var(--folio-text-title); color: var(--folio-bg); border-color: var(--folio-text-title); }
    .index__clear folio-icon { inline-size: 14px; block-size: 14px; }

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

  /** The kinds a reader narrows by, in the sheet's order; provenance and boards are evidence, not kinds. */
  private static readonly KINDS = ['Code', 'Film', 'Game', 'Design', 'Sequence', 'Gallery'];

  /** The query that clears every filter (and the page), leaving the face, the language and the view. */
  readonly cleared = { facet: null, discipline: null, tag: null, page: null };

  private readonly query = toSignal(this.route.queryParamMap.pipe(map(q => ({
    facet: q.get('facet'),
    discipline: q.get('discipline'),
    tag: q.get('tag'),
    view: q.get('view') === 'list' ? 'list' as const : 'grid' as const,
    page: Math.max(1, Number(q.get('page') ?? '1') || 1)
  }))), { initialValue: { facet: null, discipline: null, tag: null as string | null, view: 'grid' as const, page: 1 } });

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
      groups.push({ key: 'facet', label: copy('Type'), pills: [
        { label: copy('All'), on: !facet, params: { facet: null, page: null } },
        ...this.facets().map(f => ({ label: this.facetLabel(f), on: facet === f, params: { facet: f, page: null } }))
      ] });
    }
    const discipline = this.discipline();
    if (this.practices().length > 1) {
      groups.push({ key: 'discipline', label: copy('Practice'), pills: [
        { label: copy('All'), on: !discipline, params: { discipline: null, page: null } },
        ...this.practices().map(d => ({ label: d.name, on: discipline === d.slug, params: { discipline: d.slug, page: null } }))
      ] });
    }
    const tag = this.tag();
    if (this.tags().length) {
      groups.push({ key: 'tag', label: copy('Tag'), pills: [
        { label: copy('All'), on: !tag, params: { tag: null, page: null } },
        ...this.tags().map(t => ({ label: t.name, on: tag === t.slug, params: { tag: t.slug, page: null } }))
      ] });
    }
    return groups;
  });

  /**
   * The kinds as the sheet's chips: "All 7", "Code 4", "Film 2" - counted over this face's pieces,
   * the count of what a press would show.
   */
  readonly kindPills = computed(() => {
    const items = this.everything()?.items ?? null;
    const count = (f: string | null) => (items ? (f ? items.filter(i => i.facets.includes(f)).length : this.everything()!.totalCount) : null);
    const facet = this.facet();
    return [
      { label: copy('All'), on: !facet, params: { facet: null, page: null }, count: count(null) },
      ...this.facets().map(f => ({ label: this.facetLabel(f), on: facet === f, params: { facet: f, page: null }, count: count(f) }))
    ];
  });

  /**
   * The first piece leads, across the grid, when the rest then fill whole rows of three - seven
   * pieces read as one and two rows, never two rows and one left alone.
   */
  readonly leadFirst = computed(() => {
    const n = this.page()?.items.length ?? 0;
    return this.view() === 'grid' && n > 3 && n % 3 === 1;
  });

  readonly sideOn = computed(() => this.sidePills().some(p => p.on) || this.filtered());

  /** The practices (when the face has more than one) and the tags: a press chooses, a second press lets go. */
  readonly sidePills = computed(() => {
    const discipline = this.discipline();
    const tag = this.tag();
    // The practices only inside a face that has several: with no face, the faces themselves are the practices.
    const practices = this.site.profession() && this.practices().length > 1
      ? this.practices().map(d => ({ key: 'd:' + d.slug, label: d.name, on: discipline === d.slug, params: { discipline: discipline === d.slug ? null : d.slug, page: null } }))
      : [];
    const tags = this.tags().map(t => ({ key: 't:' + t.slug, label: t.name, on: tag === t.slug, params: { tag: tag === t.slug ? null : t.slug, page: null } }));
    return [...practices, ...tags];
  });

  /** A practice or a tag chosen in the sheet, shown in the phone's row so it can be taken off. */
  readonly chosen = computed<Pill[]>(() =>
    this.groups()
      .filter(g => g.key !== 'facet')
      .flatMap(g => g.pills.filter(p => p.on && p.label !== copy('All')).map(p => ({ ...p, params: { [g.key]: null, page: null }, remove: true })))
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
