import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { WorkCard } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Page, WorkItemSummary } from '../../core/api/models';
import { ALL_FACES, SiteStore } from '../../core/site/site';
import { cardCover } from '../media/cover';
import { SeoWriter } from '../../core/site/seo';
import { FACET, FACET_ICON, facetKinds, label } from '../sections/labels';
import { PageState } from './page-state';
import { Pager } from '../shell/pager';

/**
 * The index - FRONTEND-DESIGN §2, §10. Every published piece, as cards, with chips to narrow
 * by facet and by discipline and a pager underneath. The chips are the vocabulary's names; the
 * query is the route's own, so a filtered index has an address that can be sent.
 */
@Component({
  selector: 'folio-work-index',
  imports: [WorkCard, RouterLink, PageState, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="index__head">
      <h1 class="index__title">Work</h1>
      @if (page(); as p) {
        <p class="index__count">{{ p.totalCount }} {{ p.totalCount === 1 ? 'piece' : 'pieces' }}</p>
      }
    </header>

    <!-- Two rows, because "Game" is both a kind of piece and a practice: a game's case study
         and the discipline it was filed under. Labelled so the two chips never read as one. -->
    <nav class="index__chips" aria-label="Narrow by">
      @if (facets().length > 1 || facet()) {
        <p class="index__row">
          <span class="index__label">Type</span>
          <a class="chip" [class.chip--on]="!facet()" [attr.aria-current]="!facet() ? 'true' : null" routerLink="/work" [queryParams]="{ facet: null, page: null }" queryParamsHandling="merge">All</a>
          @for (f of facets(); track f) {
            <a class="chip" [class.chip--on]="facet() === f" [attr.aria-current]="facet() === f ? 'true' : null" routerLink="/work" [queryParams]="{ facet: f, page: null }" queryParamsHandling="merge">{{ facetLabel(f) }}</a>
          }
        </p>
      }
      @if (practices().length > 1) {
        <p class="index__row">
          <span class="index__label">Practice</span>
          <a class="chip" [class.chip--on]="!discipline()" [attr.aria-current]="!discipline() ? 'true' : null" routerLink="/work" [queryParams]="{ discipline: null, page: null }" queryParamsHandling="merge">All</a>
          @for (d of practices(); track d.id) {
            <a class="chip" [class.chip--on]="discipline() === d.slug" [attr.aria-current]="discipline() === d.slug ? 'true' : null" routerLink="/work" [queryParams]="{ discipline: d.slug, facet: facet() || null, page: null }" queryParamsHandling="merge">{{ d.name }}</a>
          }
        </p>
      }
      @if (tags().length) {
        <p class="index__row">
          <span class="index__label">Tag</span>
          <a class="chip" [class.chip--on]="!tag()" [attr.aria-current]="!tag() ? 'true' : null" routerLink="/work" [queryParams]="{ tag: null, page: null }" queryParamsHandling="merge">All</a>
          @for (t of tags(); track t.id) {
            <a class="chip" [class.chip--on]="tag() === t.slug" [attr.aria-current]="tag() === t.slug ? 'true' : null" routerLink="/work" [queryParams]="{ tag: t.slug, page: null }" queryParamsHandling="merge">{{ t.name }}</a>
          }
        </p>
      }
      @if (facet() || discipline() || tag()) {
        <p class="index__row index__row--clear">
          <a class="index__clear" routerLink="/work" [queryParams]="{ facet: null, discipline: null, tag: null, page: null }" queryParamsHandling="merge">Clear filters</a>
        </p>
      }
    </nav>

    @if (unknown(); as u) {
      <div class="index__empty">
        <p>There is no {{ u.what }} called “{{ u.slug }}” here. It may have been renamed.</p>
        <a routerLink="/work" [queryParams]="{ facet: null, discipline: null, tag: null, page: null }" queryParamsHandling="merge">Show every piece</a>
      </div>
    } @else if (page(); as p) {
      <div class="index__grid">
        @for (item of p.items; track item.id; let first = $first) {
          @let c = cover(item);
          <folio-work-card
            [title]="item.title"
            [summary]="item.summary"
            [kind]="kindLine(item)"
            [kinds]="facetKinds(item.facets)"
            [practices]="practiceLine(item)"
            [facts]="item.facts ?? []"
            [href]="'/work/' + item.slug"
            [coverUrl]="c?.url ?? null"
            [coverAlt]="c?.alt ?? ''"
            [coverWidth]="c?.width ?? null"
            [coverHeight]="c?.height ?? null"
            [coverSources]="c?.sources ?? []"
            [coverColor]="c?.color ?? null"
            [coverBlur]="c?.blur ?? null"
            [eager]="first && p.pageNumber === 1"
            sizes="(min-width: 1200px) 400px, (min-width: 700px) 50vw, 100vw"
            [publishedAt]="item.publishedAt ?? null"
            [language]="item.primaryLanguage"
            [style.view-transition-name]="'work-' + item.id" />
        } @empty {
          <div class="index__empty">
            @if (facet() || discipline() || tag()) {
              <p>Nothing published under {{ filterWords() }} yet.</p>
              <a routerLink="/work" [queryParams]="{ facet: null, discipline: null, tag: null, page: null }" queryParamsHandling="merge">Clear the filters</a>
            } @else if (site.profession(); as face) {
              <p>Nothing is published as {{ face.title }} yet.</p>
              <a routerLink="/work" [queryParams]="everyFace()">See every piece, whatever the face</a>
            } @else {
              <p>Nothing is published yet.</p>
            }
          </div>
        }
      </div>

      <folio-pager [page]="p" [link]="true" label="Pages of work" />
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Loading the work…" shape="grid" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); }
    .index__head { display: flex; align-items: baseline; gap: var(--folio-space-4); padding-block: var(--folio-space-5) var(--folio-space-4); }
    .index__title { font-size: var(--folio-step-4); }
    .index__count { color: var(--folio-text-muted); margin: 0; font-variant-numeric: tabular-nums; }

    /* The filters stay under the header while the index scrolls, on the same blurred paper,
       so narrowing a long index never means scrolling back up. */
    .index__chips {
      z-index: 5;
      display: grid;
      gap: var(--folio-space-2);
      margin-block-end: var(--folio-space-5);
      padding-block: var(--folio-space-3);
      background: color-mix(in oklab, var(--folio-bg) 88%, transparent);
      backdrop-filter: blur(8px);
      border-block-end: 1px solid var(--folio-border);
    }
    /* Sticky only under a one-row header; under the wrapped one it would hide a card's top. */
    @media (min-width: 1024px) { .index__chips { position: sticky; inset-block-start: 76px; } }
    .index__row { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2); margin: 0; max-inline-size: none; }
    .index__row--clear { justify-content: flex-end; }
    .index__label { font-size: var(--folio-step--1); color: var(--folio-text-muted); min-inline-size: 4.5rem; }
    .chip {
      display: inline-flex; align-items: center;
      min-block-size: 44px;
      font-size: var(--folio-step--1);
      font-weight: 500;
      padding: var(--folio-space-1) var(--folio-space-3);
      border: 1px solid var(--folio-border);
      border-radius: 999px;
      background: var(--folio-surface);
      color: var(--folio-text);
      text-decoration: none;
      transition:
        border-color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease),
        color var(--folio-duration-small) var(--folio-ease);
    }
    .chip:hover { border-color: var(--folio-text); }
    .chip--on, .chip--on:hover { color: var(--folio-bg); background: var(--folio-text); border-color: var(--folio-text); }
    .index__clear { display: inline-flex; align-items: center; min-block-size: 44px; font-size: var(--folio-step--1); color: var(--folio-text-muted); text-decoration: none; }
    .index__clear:hover { color: var(--folio-text); text-decoration: underline; }
    .index__grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(20rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .index__empty { color: var(--folio-text-muted); grid-column: 1 / -1; padding-block: var(--folio-space-5); display: grid; gap: var(--folio-space-2); justify-items: start; }
    .index__empty p { margin: 0; }
    .index__empty a { color: var(--folio-text); display: inline-flex; align-items: center; min-block-size: 44px; }
  `
})
export class WorkIndex {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly seo = inject(SeoWriter);

  private static readonly KINDS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'];

  private readonly query = toSignal(this.route.queryParamMap.pipe(map(q => ({
    facet: q.get('facet'),
    discipline: q.get('discipline'),
    tag: q.get('tag'),
    page: Math.max(1, Number(q.get('page') ?? '1') || 1)
  }))), { initialValue: { facet: null, discipline: null, tag: null as string | null, page: 1 } });

  readonly facet = computed(() => this.query().facet);
  readonly discipline = computed(() => this.query().discipline);
  readonly tag = computed(() => this.query().tag);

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
   * Re-queried when the route's query changes and when the vocabulary arrives - a discipline
   * chip is a slug in the address and an id on the wire, and the id is not known until the
   * vocabulary is.
   */
  private readonly request = computed(() => ({
    ...this.query(), disciplineId: this.disciplineId(), tagId: this.tagId(), face: this.site.disciplineIds(),
    lang: this.site.language()
  }));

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

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(null, { title: `Work – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }

  facetLabel(f: string): string {
    return label(FACET, f);
  }

  facetIcon(f: string) {
    return FACET_ICON[f] ?? 'link';
  }

  facetKinds = facetKinds;

  kindLine(item: WorkItemSummary): string {
    return item.facets.map(f => label(FACET, f)).join(' · ');
  }

  /**
   * §7, the row metadata: an engineer reads the practices first - "Backend · Games" before the
   * kind. The card used to receive this folded into its kind text, which it shows only when a
   * piece has no kinds, so the engineer's line never appeared.
   */
  practiceLine(item: WorkItemSummary): string | null {
    if (this.site.lens() !== 'Engineer') return null;
    return this.site.disciplineNames(item.disciplineIds).join(' · ') || null;
  }

  cover(item: WorkItemSummary) {
    return cardCover(item.coverImage, this.inBrowser);
  }
}

const EMPTY_READ = { page: null as Page<WorkItemSummary> | null, problem: null as ApiProblem | null };
