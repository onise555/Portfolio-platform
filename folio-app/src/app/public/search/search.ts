import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injectable, Injector, afterNextRender, computed, effect, inject, signal, viewChild
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi, problemText } from '../../core/api/portfolio-api';
import { ApiProblem, Page, SearchHit } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { TPipe } from '../copy-pipe';
import { cardCover } from '../media/cover';
import { orgBrand, orgLetters, workKind } from '../sections/labels';
import { copy } from '../copy';

/** Open or closed, shared by the trigger in the header and the overlay in the shell. */
@Injectable({ providedIn: 'root' })
export class SearchState {
  readonly open = signal(false);
}

interface Group { kind: string; label: string; hits: SearchHit[] }

const PAGE_SIZE = 10;

/**
 * Search - the published work, its titles, summaries and every block's words, through
 * `/public/portfolios/{slug}/search` (by meaning when the embeddings endpoint is configured). FRONTEND-DESIGN §2 makes it an overlay rather than a page:
 * a reader asks from wherever they are and goes back there if nothing fits.
 *
 * The query waits a quarter of a second after the last key, so a word is one request and not
 * five. Hits are grouped by kind, each a link to the path the API names - the site's own
 * addresses - with its snippet beneath. The total says how many there are; past the first ten,
 * the reader pages. Enter opens the first hit, Escape closes, Tab stays inside the dialog, and
 * focus returns to the trigger.
 */
@Component({
  selector: 'folio-search',
  imports: [RouterLink, Icon, Brand, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown)': 'key($event)'
  },
  template: `
    @if (state.open()) {
      <div class="scrim" (click)="close()" aria-hidden="true"></div>
      <section #dialog class="search" role="dialog" aria-modal="true" [attr.aria-label]="'Search the work' | t" (keydown.tab)="trap($event)" (keydown.shift.tab)="trap($event)">
        <form class="search__form" role="search" (submit)="first($event)">
          <folio-icon class="search__icon" name="search" />
          <input #box class="search__box" type="search" name="q" autocomplete="off" spellcheck="false"
                 [placeholder]="'Search the work: a technology, a tool, a client' | t"
                 [attr.aria-label]="'Search' | t" [value]="query()" (input)="type($event)" />
          <button type="button" class="folio-button folio-button--ghost folio-button--small search__close" (click)="close()" [attr.aria-label]="'Close search' | t"><kbd>Esc</kbd></button>
        </form>

        <div class="search__results" aria-live="polite">
          @if (problem(); as p) {
            <p class="search__note search__note--bad" role="alert"><folio-icon name="alert" />{{ problemText(p) }}</p>
          } @else if (result(); as r) {
            @if (r.totalCount === 0) {
              <p class="search__note">{{ 'Nothing published mentions “{q}”. Try a technology, a tool, a discipline or a tag.' | t: { q: query() } }}</p>
            } @else {
              @for (g of groups(); track g.kind) {
                <h2 class="search__kind">{{ g.label | t }}</h2>
                <ul class="search__list">
                  @for (h of g.hits; track h.id) {
                    <li>
                      <a class="search__hit" [class.search__hit--on]="h.id === activeId()" [routerLink]="h.path" queryParamsHandling="preserve"
                         (click)="close()" (mouseenter)="activate(h.id)">
                        <span class="search__thumb" [class.search__thumb--tile]="!!orgOf(h)" aria-hidden="true">
                          @if (thumb(h); as src) { <img [src]="src" alt="" loading="lazy" /> }
                          @else if (orgOf(h); as org) { @if (markOf(h, org); as b) { <folio-brand [icon]="b" [name]="org" /> } @else { {{ lettersOf(org) }} } }
                          @else { {{ h.title.charAt(0) }} }
                        </span>
                        <span class="search__words">
                          <span class="search__title">{{ h.title }}</span>
                          @if (h.snippet) {
                            <span class="search__snippet">@for (m of marks(h.snippet); track $index) {@if (m.hit) {<mark>{{ m.text }}</mark>} @else {{{ m.text }}}}</span>
                          }
                        </span>
                        @if (kindOf(h); as k) { <span class="search__what">{{ k }}</span> }
                      </a>
                    </li>
                  }
                </ul>
              }
              @if (r.hasPrevious || r.hasNext) {
                <nav class="search__pager" [attr.aria-label]="'Results pages' | t">
                  <button type="button" class="folio-button folio-button--small" [disabled]="!r.hasPrevious" (click)="page.set(r.pageNumber - 1)"><folio-icon name="chevron-left" />{{ 'Previous' | t }}</button>
                  <span>{{ '{n} of {total}, {size} a page' | t: { n: r.items.length, total: r.totalCount, size: r.pageSize } }}</span>
                  <button type="button" class="folio-button folio-button--small" [disabled]="!r.hasNext" (click)="page.set(r.pageNumber + 1)">{{ 'Next' | t }}<folio-icon name="chevron-right" /></button>
                </nav>
              }
            }
          } @else if (query().trim().length >= 2) {
            <div class="search__waiting" aria-busy="true">
              <p class="folio-visually-hidden" role="status">{{ 'Searching' | t }}</p>
              @for (n of [0, 1, 2]; track n) {
                <div class="search__sk"><span class="folio-skeleton" style="inline-size: 45%; block-size: 1em"></span><span class="folio-skeleton" style="inline-size: 80%; block-size: 0.8em"></span></div>
              }
            </div>
          } @else {
            <p class="search__note">{{ 'Two letters or more. Enter opens the first result.' | t }}</p>
          }
        </div>

        <!-- The sheet's foot: the keys on the left, how many on the right. -->
        <footer class="search__foot">
          <span><kbd>↑↓</kbd> {{ 'Move' | t }} · <kbd>↵</kbd> {{ 'Open' | t }}</span>
          @if (result(); as r) {
            @if (r.totalCount) { <span>{{ r.totalCount }} {{ r.totalCount === 1 ? ('result' | t) : ('results' | t) }}@if (r.totalPages > 1) {{{ ', page {n} of {total}' | t: { n: r.pageNumber, total: r.totalPages } }}}</span> }
          }
        </footer>
      </section>
    }
  `,
  styles: `
    .scrim { position: fixed; inset: 0; z-index: 40; background: color-mix(in oklab, var(--folio-text-title) 40%, transparent); }
    @media (prefers-reduced-transparency: no-preference) { .scrim { backdrop-filter: blur(4px); } }
    .search {
      position: fixed; z-index: 41; inset-inline: var(--folio-gutter); inset-block-start: 10vh;
      max-inline-size: 40rem; margin-inline: auto; max-block-size: 75vh; display: flex; flex-direction: column;
      background: var(--folio-surface); color: var(--folio-text);
      border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2);
      box-shadow: var(--folio-shadow-float);
    }
    .search__form { display: flex; align-items: center; gap: var(--folio-space-2); padding: var(--folio-space-2) var(--folio-space-2) var(--folio-space-2) var(--folio-space-3); border-block-end: 1px solid var(--folio-border); }
    .search__icon { inline-size: 20px; block-size: 20px; color: var(--folio-text-faint); flex-shrink: 0; }
    .search__box {
      flex: 1; min-inline-size: 0; min-block-size: 48px;
      font: inherit; font-size: var(--folio-step-1); color: var(--folio-text-title);
      border: 0; background: none; outline: none;
    }
    .search__box::placeholder { color: var(--folio-text-faint); }
    .search__box::-webkit-search-cancel-button { display: none; }
    .search__form:has(.search__box:focus-visible) { box-shadow: inset 0 -2px 0 var(--folio-accent); }
    .search__close kbd { font-family: var(--folio-font-mono); font-size: 0.75rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-muted); }

    .search__results { overflow: auto; padding: var(--folio-space-2) var(--folio-space-2) var(--folio-space-3); display: grid; gap: var(--folio-space-1); align-content: start; }
    .search__note, .search__count { margin: 0; padding: var(--folio-space-2); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .search__note--bad { display: flex; gap: 6px; align-items: flex-start; color: var(--folio-error); }
    .search__note--bad folio-icon { inline-size: 16px; block-size: 16px; flex-shrink: 0; }
    .search__count { color: var(--folio-text-faint); padding-block-end: 0; }
    .search__kind { margin: var(--folio-space-3) 0 2px; padding-inline: var(--folio-space-2); font-family: var(--folio-font-mono); font-size: 11px; font-weight: 500; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .search__list { list-style: none; margin: 0; padding: 0; display: grid; }
    .search__hit {
      display: grid; grid-template-columns: 40px minmax(0, 1fr) auto; align-items: center; gap: 12px; min-block-size: 44px; padding: 8px var(--folio-space-2);
      border-radius: var(--folio-radius-1); text-decoration: none; color: var(--folio-text-title);
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .search__hit:hover, .search__hit:focus-visible, .search__hit--on { background: var(--folio-raised); outline: none; }
    .search__thumb {
      display: grid; place-items: center; inline-size: 40px; aspect-ratio: 4 / 3; overflow: hidden; border-radius: 6px;
      background: var(--folio-ground); box-shadow: inset 0 0 0 1px var(--folio-edge, rgb(0 0 0 / 0.06));
      font-size: 13px; font-weight: 600; color: var(--folio-text-muted);
    }
    .search__thumb img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    /* A history hit's tile, as the sheet's .tile--s: 32 square, 8 round, the issuer's mark or its letters. */
    .search__thumb--tile { inline-size: 32px; aspect-ratio: 1; justify-self: center; border-radius: 8px; background: var(--folio-surface); font-size: 11.5px; --brand-size: 32px; --brand-radius: 8px; }
    .search__thumb--tile:has(folio-brand) { box-shadow: none; }
    .search__words { display: grid; gap: 2px; min-inline-size: 0; }
    /* The sheet's right-hand word: what the hit is - "Code", "Film", "Experience". */
    .search__what { font-family: var(--folio-font-mono); font-size: 0.6875rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); white-space: nowrap; }
    @media (max-width: 480px) { .search__what { display: none; } .search__hit { grid-template-columns: 40px minmax(0, 1fr); } }
    .search__snippet mark { padding: 0 2px; border-radius: 3px; background: var(--folio-accent-soft, color-mix(in oklab, var(--folio-accent) 14%, transparent)); color: var(--folio-text-title); }
    .search__hit:focus-visible { box-shadow: inset 2px 0 0 var(--folio-accent); }
    .search__title { font-weight: 600; }
    .search__snippet { font-size: var(--folio-step--1); color: var(--folio-text-muted); line-height: 1.45; }
    .search__pager { display: flex; align-items: center; justify-content: space-between; gap: var(--folio-space-2); margin-block-start: var(--folio-space-3); padding-inline: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .search__waiting { display: grid; gap: var(--folio-space-1); padding-block-start: var(--folio-space-2); }
    .search__sk { display: grid; gap: 6px; padding: var(--folio-space-2); }
    .search__foot {
      display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px 16px; padding: 10px var(--folio-space-3);
      border-block-start: 1px solid var(--folio-border);
      font-family: var(--folio-font-mono); font-size: 11px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint);
    }
    .search__foot kbd { font-family: inherit; }
  `
})
export class Search {
  /** For afterNextRender outside the constructor: a focus moved once the view is drawn. */
  private readonly injector = inject(Injector);
  readonly state = inject(SearchState);
  private readonly api = inject(PortfolioApi);
  private readonly site = inject(SiteStore);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly box = viewChild<ElementRef<HTMLInputElement>>('box');
  private readonly dialog = viewChild<ElementRef<HTMLElement>>('dialog');

  readonly problemText = (p: ApiProblem) => problemText(p, 'Search is not answering just now. Try again in a moment.');

  readonly query = signal('');
  readonly page = signal(1);
  private returnTo: HTMLElement | null = null;

  /** One request per settled query and page; nothing under two letters. */
  private readonly loaded = toSignal(
    toObservable(computed(() => ({ q: this.query().trim(), page: this.page() }))).pipe(
      debounceTime(250),
      distinctUntilChanged((a, b) => a.q === b.q && a.page === b.page),
      switchMap(({ q, page }) =>
        q.length < 2
          ? of({ result: null as Page<SearchHit> | null, problem: null as ApiProblem | null })
          : this.api.search(this.site.slug, q, page, PAGE_SIZE).pipe(
              map(result => ({ result: result as Page<SearchHit> | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ result: null as Page<SearchHit> | null, problem })),
              startWith({ result: null as Page<SearchHit> | null, problem: null as ApiProblem | null })
            )
      )
    ),
    { initialValue: { result: null as Page<SearchHit> | null, problem: null as ApiProblem | null } }
  );

  readonly result = computed(() => this.loaded().result);
  readonly problem = computed(() => this.loaded().problem);

  /** The hit the arrows are on - the one Enter opens; the first until the reader moves. */
  readonly activeId = signal<string | null>(null);
  private readonly flat = computed(() => this.groups().flatMap(g => g.hits));

  activate(id: string): void { this.activeId.set(id); }

  /** The query's words, marked where they appear in a snippet - the whole snippet, nothing cut. */
  marks(text: string): { text: string; hit: boolean }[] {
    const words = this.query().trim().split(/\s+/).filter(w => w.length >= 2).map(w => w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
    if (!words.length) return [{ text, hit: false }];
    const split = new RegExp(`(${words.join('|')})`, 'gi');
    const whole = new RegExp(`^(${words.join('|')})$`, 'i');
    return text.split(split).filter(part => part.length).map(part => ({ text: part, hit: whole.test(part) }));
  }

  /**
   * Every published piece, read once the first time the search opens - the face's own list holds
   * only its pieces, and a hit from another face would show a letter where its picture belongs.
   */
  private readonly everyPiece = toSignal(
    toObservable(this.state.open).pipe(
      distinctUntilChanged(),
      switchMap(open => (open ? this.api.work(this.site.slug, {}, 1, 100, this.site.language()).pipe(map(p => p.items), catchError(() => of([]))) : of(null))),
      startWith(null)
    ),
    { initialValue: null }
  );
  private readonly pieces = computed(() => new Map([...(this.everyPiece() ?? []), ...this.site.work()].map(w => [w.id, w])));

  /** A piece's picture; a page or a throughline shows its letter. */
  thumb(h: SearchHit): string | null {
    if (h.kind !== 'work') return null;
    const w = this.pieces().get(h.id);
    return w?.coverImage ? cardCover(w.coverImage, true)?.url ?? null : null;
  }

  /** What the hit is, on the right: a piece's kind, else the kind of thing it is. */
  kindOf(h: SearchHit): string | null {
    if (h.kind === 'work') {
      const w = this.pieces().get(h.id);
      return w ? workKind(w.facets) : null;
    }
    const label = ABOUT_KINDS[h.kind] ?? KIND_LABEL[h.kind];
    return label ? copy(label) : null;
  }

  /**
   * The hits by kind, in the order the API ranked the first of each. The history on About - a
   * job, a school, a certificate, an award - is one group, "About", as the sheet's ⌘K sets it,
   * each hit saying on the right which of them it is.
   */
  readonly groups = computed<Group[]>(() => {
    const groups = new Map<string, Group>();
    for (const h of this.result()?.items ?? []) {
      const kind = ABOUT_KINDS[h.kind] ? 'about' : h.kind;
      const g = groups.get(kind) ?? { kind, label: KIND_LABEL[kind] ?? h.kind, hits: [] };
      g.hits.push(h);
      groups.set(kind, g);
    }
    return [...groups.values()];
  });

  /**
   * Whose a history hit is - the company, the school, the issuer - for its tile: the words after
   * the dot in "Backend Engineer · Lumen Studio", or the issuer the line under a certificate starts with.
   */
  orgOf(h: SearchHit): string | null {
    if (!ABOUT_KINDS[h.kind]) return null;
    const after = h.title.split(' · ')[1];
    if (after) return after;
    return (h.snippet ?? '').split(' · ')[0] || h.title;
  }

  /**
   * The tile's mark, as About draws the same row: the organisation's own when the set knows it,
   * else - for a job - the first of its tools that has one (the sheet's .NET on Backend Engineer).
   */
  markOf(h: SearchHit, org: string): string | null {
    const own = orgBrand(org);
    if (own || h.kind !== 'experience') return own;
    const job = this.site.portfolio()?.experience.find(e => `${e.role} · ${e.company}` === h.title);
    const all = this.site.vocabulary()?.technologies ?? [];
    return (job?.technologyIds ?? []).map(id => all.find(t => t.id === id)?.icon).find((i): i is string => !!i) ?? null;
  }
  lettersOf(name: string): string { return orgLetters(name); }

  constructor() {
    // Opening remembers where focus was, puts it in the box, and starts from the first page.
    // A new answer puts the arrows back on its first hit.
    effect(() => this.activeId.set(this.flat()[0]?.id ?? null));
    effect(() => {
      if (!this.state.open()) return;
      this.returnTo = this.document.activeElement as HTMLElement | null;
      this.page.set(1);
      afterNextRender(() => this.box()?.nativeElement.focus(), { injector: this.injector });
    });
  }

  type(e: Event): void {
    this.query.set((e.target as HTMLInputElement).value);
    this.page.set(1);
  }

  /** Enter: the hit the arrows are on - the first, if the reader has not moved. */
  first(e: Event): void {
    e.preventDefault();
    const hit = this.flat().find(h => h.id === this.activeId()) ?? this.flat()[0];
    if (!hit) return;
    this.close();
    void this.router.navigateByUrl(hit.path);
  }

  close(): void {
    this.state.open.set(false);
    const back = this.returnTo;
    this.returnTo = null;
    setTimeout(() => back?.focus?.());
  }

  /**
   * Tab and Shift+Tab go round the dialog and never out of it: `aria-modal` tells a screen reader
   * the page behind is inert, and the keyboard has to agree, or focus walks off under the scrim.
   */
  trap(e: Event): void {
    const ev = e as KeyboardEvent;
    const root = this.dialog()?.nativeElement;
    if (!root) return;
    const focusable = [...root.querySelectorAll<HTMLElement>('input, button:not([disabled]), a[href], [tabindex]:not([tabindex="-1"])')]
      .filter(el => el.offsetParent !== null || el === this.document.activeElement);
    if (!focusable.length) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    const here = this.document.activeElement;
    if (ev.shiftKey && (here === first || !root.contains(here))) { ev.preventDefault(); last.focus(); }
    else if (!ev.shiftKey && (here === last || !root.contains(here))) { ev.preventDefault(); first.focus(); }
  }

  /** ⌘K / Ctrl+K toggles; Escape closes. */
  key(e: KeyboardEvent): void {
    if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (this.state.open()) this.close();
      else this.state.open.set(true);
      return;
    }
    if (e.key === 'Escape' && this.state.open()) this.close();
    if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && this.state.open()) {
      const list = this.flat();
      if (!list.length) return;
      e.preventDefault();
      const at = Math.max(0, list.findIndex(h => h.id === this.activeId()));
      const next = e.key === 'ArrowDown' ? Math.min(list.length - 1, at + 1) : Math.max(0, at - 1);
      this.activeId.set(list[next].id);
      setTimeout(() => this.dialog()?.nativeElement.querySelector('.search__hit--on')?.scrollIntoView({ block: 'nearest' }));
    }
  }
}

/** The API names a hit's kind in lower case; a kind it adds later shows under its own name. */
const KIND_LABEL: Record<string, string> = {
  work: 'Work',
  thread: 'Throughlines',
  page: 'Pages',
  about: 'About'
};

/** The About page's kinds of hit, and the word each says on the right. */
const ABOUT_KINDS: Record<string, string> = {
  experience: 'Experience',
  education: 'Education',
  certificate: 'Certificate',
  award: 'Award'
};
