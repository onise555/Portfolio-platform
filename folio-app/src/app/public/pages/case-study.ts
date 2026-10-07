import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Feedback, MediaRef, Playable, RelatedWork, SystemNote, WorkItem } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Media } from '../media/media';
import { FACET, label, period } from '../sections/labels';
import { BlockHost } from '../work/blocks';
import { FacetFilm, FacetGallery, FacetPanel, FacetProvenance, Storyboard, Systems, facetKind } from '../work/facets';
import { Related } from '../work/related';
import { NotFound } from './not-found';
import { PageState } from './page-state';

/**
 * The case study - FRONTEND-DESIGN §9, the page that matters. `/work/{slug}`.
 *
 * One read brings the piece with its blocks, its facets, its awards and every picture they
 * mention, so nothing above the fold waits on a second request. The title, the kind and the
 * period, the summary as a lead; the film itself when the piece is a film, else the cover; then
 * the blocks in order (`folio-block-host`) beside the rail of what each facet knows
 * (`folio-facet-panel`). Under them the stages: the storyboard a page of panels at a time, the
 * game's systems with their code and clips, the gallery, the generation steps. Then what people
 * said about this piece (References, its own read), a way to add to them, three related
 * pieces, and the way back to the index. A slug nothing answers to is the 404 page, redirects
 * first.
 *
 * Read in the visitor's language: the title and summary come back translated when the owner
 * wrote one, the blocks stay in the language they were written in, and each is marked with its
 * own `lang`.
 */
@Component({
  selector: 'folio-case-study',
  imports: [
    RouterLink, DatePipe, Media, PageState, NotFound, BlockHost, FacetPanel, FacetFilm, FacetGallery, FacetProvenance,
    Storyboard, Systems, Related
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (item(); as w) {
      <article class="study">
        <header class="study__head" [attr.lang]="w.language ?? w.primaryLanguage">
          <p class="study__meta">
            <span>{{ kinds(w) }}</span>
            <span>{{ years(w) }}</span>
            @if (practices().length) {
              <span class="study__practices">
                @for (d of practices(); track d.id; let last = $last) {
                  <a routerLink="/work" [queryParams]="{ discipline: d.slug }">{{ d.name }}</a>@if (!last) {, }
                }
              </span>
            }
            @if (w.publishedAt) { <span>Published <time [attr.datetime]="w.publishedAt">{{ w.publishedAt | date: 'MMMM yyyy' }}</time></span> }
          </p>
          <h1 class="study__title">{{ w.title }}</h1>
          <p class="study__summary">{{ w.summary }}</p>
        </header>

        @if (film(); as f) {
          <folio-facet-film class="study__film" [facet]="f" [media]="mediaById()" [stage]="true" [style.view-transition-name]="'work-' + w.id" />
        } @else if (cover(); as c) {
          <folio-media class="study__cover" [ref]="c" sizes="(min-width: 1200px) 1200px, 100vw" [priority]="true" [style.view-transition-name]="'work-' + w.id" />
        }

        <div class="study__body">
          <folio-block-host class="study__blocks" [attr.lang]="w.primaryLanguage"
                            [blocks]="w.blocks" [media]="mediaById()" [layout]="w.customLayout"
                            empty="This piece has no content yet." />

          <aside class="study__rail" aria-label="About this piece">
            <folio-facet-panel [item]="w" [media]="mediaById()" [playable]="playable()" />

            @if (w.awards.length) {
              <section class="rail">
                <h2 class="rail__title">Awards</h2>
                <ul class="rail__list">
                  @for (a of w.awards; track a.title) {
                    <li>
                      <b>@if (a.url) { <a [href]="a.url" rel="noopener">{{ a.title }}</a> } @else { {{ a.title }} }</b>
                      <span>{{ a.issuer }}, {{ a.receivedOn | date: 'yyyy' }}</span>
                      @if (a.note) { <span class="rail__small">{{ a.note }}</span> }
                    </li>
                  }
                </ul>
              </section>
            }

            @if (tags().length) {
              <p class="rail__tags">
                @for (t of tags(); track t.id; let last = $last) {
                  <a routerLink="/work" [queryParams]="{ tag: t.slug }">{{ t.name }}</a>@if (!last) {, }
                }
              </p>
            }
          </aside>
        </div>

        @if (facetOf(w, 'Sequence')?.sequence; as s) {
          <folio-storyboard [facet]="s" [media]="mediaById()" [workSlug]="w.slug" [token]="token()" />
        }
        @if (systems().length) {
          <folio-systems [systems]="systems()" [media]="mediaById()" />
        }
        @if (facetOf(w, 'Gallery')?.gallery; as g) {
          <folio-facet-gallery [facet]="g" [media]="mediaById()" />
        }
        @if (facetOf(w, 'Provenance')?.provenance; as p) {
          <folio-facet-provenance [facet]="p" [media]="mediaById()" />
        }

        @if (references().length) {
          <section class="study__refs" aria-labelledby="refs-title">
            <h2 class="study__refs-title" id="refs-title">References</h2>
            @for (r of references(); track r.id) {
              <figure class="ref">
                <blockquote class="ref__body"><p>{{ r.body }}</p></blockquote>
                <figcaption class="ref__meta">
                  <span class="ref__author">{{ r.authorName }}</span>
                  @if (r.authorContext) { <span>{{ r.authorContext }}</span> }
                  @if (r.rating) { <span role="img" [attr.aria-label]="r.rating + ' out of 5'">{{ stars(r.rating) }}</span> }
                  <time [attr.datetime]="r.submittedAt">{{ r.submittedAt | date: 'MMMM yyyy' }}</time>
                </figcaption>
                @if (r.reply; as reply) {
                  <div class="ref__reply">
                    <p>{{ reply.text }}</p>
                    <p class="ref__meta"><span>{{ ownerFirstName() }}'s reply</span><time [attr.datetime]="reply.at">{{ reply.at | date: 'MMMM yyyy' }}</time></p>
                  </div>
                }
              </figure>
            }
          </section>
        }

        @if (!token() && acceptsFeedback()) {
          <p class="study__say">
            <a routerLink="/contact" [queryParams]="sayParams()">Say something about this piece</a>
          </p>
        }

        <folio-related [items]="related()" />

        <footer class="study__foot">
          <a [routerLink]="back()" queryParamsHandling="preserve">Back to the work</a>
        </footer>
      </article>
    } @else if (missing()) {
      <folio-not-found />
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Loading the piece…" shape="study" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); }

    .study__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5) var(--folio-space-4); max-inline-size: 60ch; }
    .study__meta { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .study__practices a { color: inherit; }
    .study__practices a:hover { color: var(--folio-text); }
    .study__title { font-size: var(--folio-step-4); }
    .study__summary { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); line-height: 1.45; }

    .study__cover, .study__film { display: block; border-radius: var(--folio-radius-2); margin-block-end: var(--folio-space-5); }

    /* Two tracks: the blocks at the measure, the facet's rail beside them from 1024. */
    .study__body { display: grid; gap: var(--folio-space-5); align-items: start; }
    @media (min-width: 1024px) { .study__body { grid-template-columns: minmax(0, 8fr) minmax(0, 4fr); gap: var(--folio-space-6); } }

    .study__rail { display: grid; gap: var(--folio-space-5); align-content: start; }
    @media (min-width: 1024px) { .study__rail { position: sticky; inset-block-start: calc(56px + var(--folio-space-4)); } }
    .rail { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .rail__title { font-size: var(--folio-step-0); font-weight: 600; }
    .rail__list { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-2); font-size: var(--folio-step--1); }
    .rail__list li { display: grid; gap: 2px; }
    .rail__small { color: var(--folio-text-muted); }
    .rail__tags { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .rail__tags a { color: inherit; }

    .study__refs { margin-block-start: var(--folio-space-6); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); display: grid; gap: var(--folio-space-4); max-inline-size: 62ch; }
    .study__refs-title { font-size: var(--folio-step-2); }
    .ref { margin: 0; display: grid; gap: var(--folio-space-2); }
    .ref__body { margin: 0; }
    .ref__body p { margin: 0; font-size: var(--folio-step-1); line-height: 1.5; }
    .ref__meta { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-3); margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .ref__author { color: var(--folio-text); font-weight: 500; }
    .ref__reply { display: grid; gap: var(--folio-space-1); padding-inline-start: var(--folio-space-3); border-inline-start: 2px solid var(--folio-border); }
    .ref__reply p { margin: 0; }
    .study__say { margin: var(--folio-space-5) 0 0; }
    .study__say a { display: inline-flex; align-items: center; min-block-size: 44px; font-weight: 500; }

    .study__foot { padding-block: var(--folio-space-6); }
    .study__foot a { font-weight: 500; display: inline-flex; align-items: center; min-block-size: 44px; }
  `
})
export class CaseStudy {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  readonly slug = toSignal(this.route.paramMap.pipe(map(p => p.get('slug') ?? '')), { initialValue: '' });
  /** On `/s/{token}/work/{slug}` the same page reads the piece through the link - drafts included when it says so. */
  readonly token = toSignal(this.route.paramMap.pipe(map(p => p.get('token'))), { initialValue: null as string | null });

  private readonly request = computed(() => ({ slug: this.slug(), token: this.token(), lang: this.site.language() }));

  /** "Try again" after a failed read asks for the piece again. */
  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  /** The piece, or the server's problem with it. */
  private readonly loaded = toSignal(
    combineLatest([toObservable(this.request), toObservable(this.attempt)]).pipe(
      switchMap(([{ slug, token, lang }]) =>
        slug
          ? (token ? this.api.shareWorkItem(token, slug) : this.api.workItem(this.site.slug, slug, lang)).pipe(
              map(item => ({ item: item as WorkItem | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ item: null as WorkItem | null, problem })),
              startWith({ item: null as WorkItem | null, problem: null as ApiProblem | null })
            )
          : of({ item: null as WorkItem | null, problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { item: null as WorkItem | null, problem: null as ApiProblem | null } }
  );

  /**
   * No piece answers to this address, or the link it came through does not open: the 404 page
   * takes it - which first asks the owner's redirects whether the piece moved (a renamed slug
   * keeps its old address) and follows the answer, and otherwise sets the response's status to
   * 404 under the server render, so a crawler drops the address instead of indexing a page that
   * says it is not there.
   */
  readonly missing = computed(() => {
    const p = this.problem();
    return !!p && (p.status === 404 || p.code === 'work.not_found' || p.code === 'sharelink.not_found');
  });

  /** The way back: the index, or the share page this piece was opened from. */
  readonly back = computed(() => (this.token() ? ['/s', this.token()] : ['/work']));

  readonly item = computed(() => this.loaded().item);
  readonly problem = computed(() => this.loaded().problem);

  /** Everything the piece mentions, by id: the cover, a block's picture, the film, a panel, a reference. */
  readonly mediaById = computed<ReadonlyMap<string, MediaRef>>(() => new Map((this.item()?.media ?? []).map(m => [m.id, m])));
  readonly cover = computed(() => {
    const id = this.item()?.coverImageId;
    return id ? this.mediaById().get(id) ?? null : null;
  });

  /** A film with a video or a poster stands where the cover would. */
  readonly film = computed(() => {
    const f = this.item()?.facets.find(x => facetKind(x.type) === 'Film')?.film;
    return f && (f.videoId || f.posterId) ? f : null;
  });

  /** The tags behind the ids, named, each linking to the index narrowed by it. */
  readonly tags = computed(() => {
    const all = this.site.vocabulary()?.tags ?? [];
    return (this.item()?.tagIds ?? []).map(id => all.find(t => t.id === id)).filter((t): t is NonNullable<typeof t> => !!t);
  });

  /**
   * The practices the piece is filed under, named, each linking to the index narrowed by it -
   * less any the kind already says: a film filed under Film reads "Film", not "Film · Film".
   */
  readonly practices = computed(() => {
    const w = this.item();
    const all = this.site.vocabulary()?.disciplines ?? [];
    const kinds = new Set((w?.facets ?? []).map(f => label(FACET, facetKind(f.type)).toLowerCase()));
    return (w?.disciplineIds ?? [])
      .map(id => all.find(d => d.id === id))
      .filter((d): d is NonNullable<typeof d> => !!d && !kinds.has(d.name.toLowerCase()));
  });

  /**
   * What people said about this piece in particular - a read of its own, not whichever page of
   * the site's references happens to be loaded, so it neither misses the ones past page one nor
   * changes when another page turns the pager.
   */
  readonly references = toSignal(
    toObservable(computed(() => this.item()?.id ?? null)).pipe(
      switchMap(id => (id ? this.api.feedbackFor(this.site.slug, id).pipe(catchError(() => of([] as Feedback[]))) : of([] as Feedback[])))
    ),
    { initialValue: [] as Feedback[] }
  );

  /** Whether the owner takes notes at all - the "say something" link goes nowhere otherwise. */
  readonly acceptsFeedback = computed(() => this.site.portfolio()?.feedbackPolicy?.acceptsFeedback ?? true);

  /** The Contact form, opened as a reference about this piece. */
  readonly sayParams = computed(() => ({ ...this.site.carried(), about: this.item()?.slug ?? null }));

  readonly ownerFirstName = computed(() => (this.site.ownerName() ?? '').split(/\s+/)[0] || 'The owner');

  /** The three the API ranks beside it, read in the visitor's language. */
  readonly related = toSignal(
    toObservable(this.request).pipe(
      switchMap(({ slug, token, lang }) =>
        slug && !token ? this.api.related(this.site.slug, slug, 3, lang).pipe(catchError(() => of([] as RelatedWork[]))) : of([] as RelatedWork[])
      )
    ),
    { initialValue: [] as RelatedWork[] }
  );

  /**
   * Keyed on the piece that has loaded, not on the address: between a click on a related piece
   * and its arrival the address is already the new one while the item is still the old, and a
   * game's facet must not send the next piece's slug to the play route.
   */
  private readonly game = computed(() => {
    const w = this.item();
    return {
      slug: w && w.slug === this.slug() ? w.slug : '',
      token: this.token(),
      game: w?.facets.some(f => facetKind(f.type) === 'Game') ?? false
    };
  }, { equal: (a, b) => a.slug === b.slug && a.token === b.token && a.game === b.game });

  readonly playable = toSignal(
    toObservable(this.game).pipe(
      switchMap(({ slug, token, game }) =>
        slug && game && !token ? this.api.play(this.site.slug, slug).pipe(catchError(() => of(null as Playable | null))) : of(null as Playable | null)
      )
    ),
    { initialValue: null as Playable | null }
  );

  /** The systems in full from their route; on a share link, what the summarised read carried. */
  private readonly fetchedSystems = toSignal(
    toObservable(this.game).pipe(
      switchMap(({ slug, token, game }) =>
        slug && game && !token ? this.api.systems(this.site.slug, slug).pipe(catchError(() => of([] as SystemNote[]))) : of([] as SystemNote[])
      )
    ),
    { initialValue: [] as SystemNote[] }
  );
  readonly systems = computed(() => {
    const fetched = this.fetchedSystems();
    if (fetched.length) return fetched;
    return this.item()?.facets.find(f => facetKind(f.type) === 'Game')?.game?.systems ?? [];
  });

  constructor() {
    effect(() => {
      const w = this.item();
      const p = this.site.portfolio();
      if (!w || !p) return;
      this.seo.write(w.seo, { title: `${w.title} – ${p.fullName}`, description: w.summary, image: this.shareImage() }, this.mediaById());
      this.seo.noindex(this.token() !== null);
      // The piece knows which languages it exists in; the shell writes the alternates from this.
      this.site.pageLanguages.set({
        languages: [...new Set([w.primaryLanguage, ...(w.translations ?? [])].map(l => l.toLowerCase()))],
        served: (w.language ?? w.primaryLanguage).toLowerCase()
      });
    });
    inject(DestroyRef).onDestroy(() => {
      this.site.pageLanguages.set(null);
      this.seo.noindex(false);
    });
  }

  /** The picture a shared link to this piece previews: its cover, else its film's poster. */
  private readonly shareImage = computed(() => {
    const f = this.film();
    return this.cover() ?? (f?.posterId ? this.mediaById().get(f.posterId) ?? null : null);
  });

  stars(rating: number): string {
    const r = Math.max(0, Math.min(5, Math.round(rating)));
    return '★'.repeat(r) + '☆'.repeat(5 - r);
  }

  kinds(w: WorkItem): string {
    return w.facets.map(f => label(FACET, facetKind(f.type))).join(', ');
  }

  years(w: WorkItem): string {
    return period(w.start, w.end);
  }

  facetOf(w: WorkItem, type: string) {
    return w.facets.find(f => facetKind(f.type) === type);
  }
}
