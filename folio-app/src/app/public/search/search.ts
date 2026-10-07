import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injectable, computed, effect, inject, signal, viewChild
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi, problemText } from '../../core/api/portfolio-api';
import { ApiProblem, Page, SearchHit } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';

/** Open or closed, shared by the trigger in the header and the overlay in the shell. */
@Injectable({ providedIn: 'root' })
export class SearchState {
  readonly open = signal(false);
}

/**
 * The header's way into search: a button that says what it does and which key does it too.
 * ⌘K or Ctrl+K anywhere on the site opens the same overlay; the overlay itself lives once, in
 * the shell, so the hotkey works on every page.
 */
@Component({
  selector: 'folio-search-trigger',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button type="button" class="trigger" (click)="state.open.set(true)" aria-haspopup="dialog" aria-keyshortcuts="Control+K Meta+K">
      <folio-icon name="search" /><span class="trigger__word">Search</span>
    </button>
  `,
  styles: `
    :host { display: inline-flex; }
    .trigger {
      display: inline-flex; align-items: center; gap: var(--folio-space-2);
      min-block-size: 44px; min-inline-size: 44px; justify-content: center; padding-inline: var(--folio-space-2);
      font: inherit; font-size: 0.875rem; font-weight: 500; color: var(--folio-text-muted);
      background: none; border: 0; border-radius: var(--folio-radius-control); cursor: pointer;
      transition: color var(--folio-duration-small) var(--folio-ease), background var(--folio-duration-small) var(--folio-ease);
    }
    .trigger folio-icon { inline-size: 18px; block-size: 18px; }
    .trigger:hover { color: var(--folio-text-title); background: var(--folio-raised); }
    .trigger:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    @media (max-width: 767px) { .trigger__word { display: none; } }
  `
})
export class SearchTrigger {
  readonly state = inject(SearchState);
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
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown)': 'key($event)'
  },
  template: `
    @if (state.open()) {
      <div class="scrim" (click)="close()" aria-hidden="true"></div>
      <section #dialog class="search" role="dialog" aria-modal="true" aria-label="Search the work" (keydown.tab)="trap($event)" (keydown.shift.tab)="trap($event)">
        <form class="search__form" role="search" (submit)="first($event)">
          <folio-icon class="search__icon" name="search" />
          <input #box class="search__box" type="search" name="q" autocomplete="off" spellcheck="false"
                 placeholder="Search the work: a technology, a tool, a client"
                 aria-label="Search" [value]="query()" (input)="type($event)" />
          <button type="button" class="folio-button folio-button--ghost folio-button--small search__close" (click)="close()" aria-label="Close search"><kbd>Esc</kbd></button>
        </form>

        <div class="search__results" aria-live="polite">
          @if (problem(); as p) {
            <p class="search__note search__note--bad" role="alert"><folio-icon name="alert" />{{ problemText(p) }}</p>
          } @else if (result(); as r) {
            @if (r.totalCount === 0) {
              <p class="search__note">Nothing published mentions “{{ query() }}”. Try a technology, a tool, a discipline or a tag.</p>
            } @else {
              <p class="search__count">{{ r.totalCount }} {{ r.totalCount === 1 ? 'result' : 'results' }}@if (r.totalPages > 1) {, page {{ r.pageNumber }} of {{ r.totalPages }}}</p>
              @for (g of groups(); track g.kind) {
                <h2 class="search__kind">{{ g.label }}</h2>
                <ul class="search__list">
                  @for (h of g.hits; track h.id) {
                    <li>
                      <a class="search__hit" [routerLink]="h.path" queryParamsHandling="preserve" (click)="close()">
                        <span class="search__title">{{ h.title }}</span>
                        @if (h.snippet) { <span class="search__snippet">{{ h.snippet }}</span> }
                      </a>
                    </li>
                  }
                </ul>
              }
              @if (r.hasPrevious || r.hasNext) {
                <nav class="search__pager" aria-label="Results pages">
                  <button type="button" class="folio-button folio-button--small" [disabled]="!r.hasPrevious" (click)="page.set(r.pageNumber - 1)"><folio-icon name="chevron-left" />Previous</button>
                  <span>{{ r.items.length }} of {{ r.totalCount }}, {{ r.pageSize }} a page</span>
                  <button type="button" class="folio-button folio-button--small" [disabled]="!r.hasNext" (click)="page.set(r.pageNumber + 1)">Next<folio-icon name="chevron-right" /></button>
                </nav>
              }
            }
          } @else if (query().trim().length >= 2) {
            <div class="search__waiting" aria-busy="true">
              <p class="folio-visually-hidden" role="status">Searching</p>
              @for (n of [0, 1, 2]; track n) {
                <div class="search__sk"><span class="folio-skeleton" style="inline-size: 45%; block-size: 1em"></span><span class="folio-skeleton" style="inline-size: 80%; block-size: 0.8em"></span></div>
              }
            </div>
          } @else {
            <p class="search__note">Two letters or more. Enter opens the first result.</p>
          }
        </div>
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
    .search__close kbd { font-family: var(--folio-font-mono); font-size: 0.75rem; color: var(--folio-text-muted); }

    .search__results { overflow: auto; padding: var(--folio-space-2) var(--folio-space-2) var(--folio-space-3); display: grid; gap: var(--folio-space-1); align-content: start; }
    .search__note, .search__count { margin: 0; padding: var(--folio-space-2); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .search__note--bad { display: flex; gap: 6px; align-items: flex-start; color: var(--folio-error); }
    .search__note--bad folio-icon { inline-size: 16px; block-size: 16px; flex-shrink: 0; }
    .search__count { color: var(--folio-text-faint); padding-block-end: 0; }
    .search__kind { margin: var(--folio-space-3) 0 0; padding-inline: var(--folio-space-2); font-size: 0.8125rem; font-weight: 600; color: var(--folio-text-faint); }
    .search__list { list-style: none; margin: 0; padding: 0; display: grid; }
    .search__hit {
      display: grid; gap: 2px; min-block-size: 44px; padding: var(--folio-space-2);
      border-radius: var(--folio-radius-1); text-decoration: none; color: var(--folio-text-title);
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .search__hit:hover, .search__hit:focus-visible { background: var(--folio-raised); outline: none; }
    .search__hit:focus-visible { box-shadow: inset 2px 0 0 var(--folio-accent); }
    .search__title { font-weight: 600; }
    .search__snippet { font-size: var(--folio-step--1); color: var(--folio-text-muted); line-height: 1.45; }
    .search__pager { display: flex; align-items: center; justify-content: space-between; gap: var(--folio-space-2); margin-block-start: var(--folio-space-3); padding-inline: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .search__waiting { display: grid; gap: var(--folio-space-1); padding-block-start: var(--folio-space-2); }
    .search__sk { display: grid; gap: 6px; padding: var(--folio-space-2); }
  `
})
export class Search {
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

  /** The hits by kind, in the order the API ranked the first of each. */
  readonly groups = computed<Group[]>(() => {
    const groups = new Map<string, Group>();
    for (const h of this.result()?.items ?? []) {
      const g = groups.get(h.kind) ?? { kind: h.kind, label: KIND_LABEL[h.kind] ?? h.kind, hits: [] };
      g.hits.push(h);
      groups.set(h.kind, g);
    }
    return [...groups.values()];
  });

  constructor() {
    // Opening remembers where focus was, puts it in the box, and starts from the first page.
    effect(() => {
      if (!this.state.open()) return;
      this.returnTo = this.document.activeElement as HTMLElement | null;
      this.page.set(1);
      setTimeout(() => this.box()?.nativeElement.focus());
    });
  }

  type(e: Event): void {
    this.query.set((e.target as HTMLInputElement).value);
    this.page.set(1);
  }

  /** Enter: the first hit, if there is one. */
  first(e: Event): void {
    e.preventDefault();
    const hit = this.result()?.items[0];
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
  }
}

/** The API names a hit's kind in lower case; a kind it adds later shows under its own name. */
const KIND_LABEL: Record<string, string> = {
  work: 'Work',
  thread: 'Throughlines',
  page: 'Pages'
};
