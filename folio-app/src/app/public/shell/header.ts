import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, effect, inject, signal, viewChild
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { Icon } from 'design';
import { PROFESSION_PARAM, SiteStore } from '../../core/site/site';
import { ThemeModeStore } from '../../core/site/theme-mode';
import { LanguageSwitch } from './language-switch';
import { LocalTime } from './local-time';
import { TPipe } from '../copy-pipe';

/**
 * The header: one line, 64px (56 on a phone), in three parts.
 *
 * The name at the left. In the middle an island: Work · About · Contact (and the owner's header
 * pages) inside one rounded capsule with a hairline edge, where the page you are on sits on a
 * raised pill that slides to the word you chose - measured, not guessed, so it fits a long title
 * as well as a short one. At the right the faces as a segmented control (from 1024px), the
 * languages as two small codes and light or dark as one icon. Nothing opens on a wide screen;
 * search has no control here (Ctrl/⌘K opens it from anywhere).
 *
 * Transparent over the top of the page; past 24px of scroll it takes the page's own ground and a
 * hairline under it. Its sides sit on the page gutter, so the name starts where the content does.
 *
 * On a phone: the name, the theme icon and "Menu" - a full-screen sheet (a modal <dialog>, so
 * focus stays in it and Escape closes it) with the four pages large, the owner's other pages, the
 * languages, the email and the local time.
 *
 * Every link is a route carrying the face and the language (`SiteStore.carried`).
 */
@Component({
  selector: 'folio-header',
  imports: [RouterLink, RouterLinkActive, LanguageSwitch, LocalTime, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.header--solid]': 'scrolled()', '[class.header--tight]': 'tight()' },
  template: `
    <div #inner class="header__inner">
      <a class="header__name" routerLink="/" [queryParams]="site.carried()">
        @if (site.ownerName(); as name) {
          <span class="header__word--full">{{ name }}</span>
          <span class="header__word--short" aria-hidden="true">{{ firstName() }}</span>
        } @else {
          Home
        }
      </a>

      <nav #island class="island" [attr.aria-label]="'Site' | t" [class.island--measured]="measured()" [class.island--glide]="glide()" [style.--x.px]="pill().x" [style.--w.px]="pill().w">
        <a class="island__link" routerLink="/work" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Work</a>
        <a class="island__link" routerLink="/about" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">About</a>
        <a class="island__link" routerLink="/contact" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Contact</a>
        @for (page of site.headerPages(); track page.id) {
          <a class="island__link" [routerLink]="['/', page.slug]" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page" [attr.lang]="page.language">{{ page.title }}</a>
        }
      </nav>

      <div class="header__tools">
        @if (site.professions().length > 1) {
          <nav class="faces" [attr.aria-label]="'Viewing as' | t">
            @for (f of site.professions(); track f.slug) {
              <a class="faces__link" [routerLink]="[]" [queryParams]="faceQuery(f.slug)" queryParamsHandling="merge"
                 [attr.aria-current]="site.profession()?.slug === f.slug ? 'true' : null" [class.is-on]="site.profession()?.slug === f.slug"
                 [attr.title]="f.title" [attr.aria-label]="f.title"><span class="faces__long">{{ f.title }}</span>@if (site.faceLabel(f) !== f.title) {<span class="faces__short" aria-hidden="true">{{ site.faceLabel(f) }}</span>}</a>
            }
          </nav>
        }
        <folio-language-switch class="header__langs" [compact]="true" />
        <button type="button" class="header__theme" (click)="theme.toggle()"
                [attr.aria-label]="theme.mode() === 'dark' ? ('Switch to the light theme' | t) : ('Switch to the dark theme' | t)"
                [attr.aria-pressed]="theme.mode() === 'dark'">
          <folio-icon [name]="theme.mode() === 'dark' ? 'sun' : 'moon'" />
        </button>
        <button #menuButton type="button" class="header__menu" aria-haspopup="dialog" [attr.aria-expanded]="sheetOpen()" (click)="openSheet()">Menu</button>
      </div>
    </div>

    <dialog #sheet class="sheet" aria-label="Menu" (close)="closed()" (cancel)="closed()">
      <!-- The sheet's contents once the page is idle, or the moment it opens: closed, nothing of it
           is drawn, and built with the page its links and clock were a third of the header's
           hydration on a phone. -->
      @defer (on idle; when sheetOpen()) {
      <div class="sheet__inner">
        <div class="sheet__top">
          <a class="header__name" routerLink="/" [queryParams]="site.carried()">{{ site.ownerName() || 'Home' }}</a>
          <button type="button" class="header__theme sheet__close" [attr.aria-label]="'Close the menu' | t" (click)="closeSheet()"><folio-icon name="close" /></button>
        </div>

        <nav class="sheet__nav" [attr.aria-label]="'Site' | t">
          <ul class="sheet__links">
            <li><a class="sheet__link" routerLink="/" [queryParams]="site.carried()" routerLinkActive="is-active" [routerLinkActiveOptions]="{ exact: true }" ariaCurrentWhenActive="page">Home</a></li>
            <li><a class="sheet__link" routerLink="/work" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Work</a></li>
            <li><a class="sheet__link" routerLink="/about" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">About</a></li>
            <li><a class="sheet__link" routerLink="/contact" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Contact</a></li>
          </ul>
          <ul class="sheet__more">
            @for (page of site.headerPages(); track page.id) {
              <li><a [routerLink]="['/', page.slug]" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page" [attr.lang]="page.language">{{ page.title }}</a></li>
            }
            <li><a routerLink="/cv" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">CV</a></li>
            <li><a routerLink="/threads" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Throughlines</a></li>
            <li><a routerLink="/architecture" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">{{ 'How this site is built' | t }}</a></li>
          </ul>
        </nav>

        @if (site.professions().length > 1) {
          <section class="sheet__faces" aria-labelledby="sheet-faces">
            <h2 class="sheet__label" id="sheet-faces">{{ 'Viewing as' | t }}</h2>
            <div class="sheet__facelist">
              @for (f of site.professions(); track f.slug) {
                <a class="sheet__face" [routerLink]="[]" [queryParams]="faceQuery(f.slug)" queryParamsHandling="merge"
                   [attr.aria-current]="site.profession()?.slug === f.slug ? 'true' : null" [class.is-on]="site.profession()?.slug === f.slug">{{ f.title }}</a>
              }
            </div>
          </section>
        }

        <div class="sheet__foot">
          <folio-language-switch />
          @if (site.portfolio()?.contact?.email; as email) {
            <a class="sheet__email" [href]="'mailto:' + email">{{ email }}</a>
          }
          <folio-local-time class="sheet__time" />
        </div>
      </div>
      }
    </dialog>
  `,
  styles: `
    :host {
      position: sticky;
      inset-block-start: 0;
      z-index: 10;
      display: block;
      block-size: var(--folio-header-height);
      background-color: transparent;
      border-block-end: 1px solid transparent;
      transition:
        background-color var(--folio-duration-small) var(--folio-ease),
        border-color var(--folio-duration-small) var(--folio-ease);
    }
    /* Past the first 24px, as the sheet has it: the page's ground at 86% over a blur, and a hairline. */
    :host(.header--solid) {
      background-color: color-mix(in oklab, var(--folio-bg) 86%, transparent);
      backdrop-filter: blur(14px);
      -webkit-backdrop-filter: blur(14px);
      border-block-end-color: var(--folio-border);
    }

    /* The sheet's .hd: three columns with the island in the middle one, so the parts can never lie
       on each other. The side columns are as wide as their contents at least: when the tools are
       wider than the name's side, the island gives way rather than sliding under them. */
    .header__inner {
      position: relative;
      display: grid;
      grid-template-columns: minmax(max-content, 1fr) auto minmax(max-content, 1fr);
      align-items: center;
      gap: 16px;
      block-size: 100%;
      inline-size: 100%;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding-inline: var(--folio-gutter);
    }

    .header__name {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      min-inline-size: 0;
      color: var(--folio-text-title);
      font-size: 0.9375rem;
      font-weight: 600;
      letter-spacing: -0.01em;
      text-decoration: none;
      line-height: 1.2;
      overflow-wrap: anywhere;
    }
    .header__word--short { display: none; }
    @media (max-width: 1023.98px) { .header__word--full { display: none; } .header__word--short { display: inline; } }

    /* ---- the island: the pages in one capsule, the current one on a pill that slides ------ */
    .header__name { grid-column: 1; justify-self: start; }
    .island {
      position: relative;
      grid-column: 2;
      justify-self: center;
      display: none;
      align-items: center;
      gap: 2px;
      padding: 4px;
      border: 1px solid var(--folio-edge);
      border-radius: 999px;
      background: var(--folio-surface);
      box-shadow: var(--folio-shadow-card);
      isolation: isolate;
    }
    /* The pill appears where it belongs (a fade, on the first page or from Home) and glides
       from one link to the next after that - it never grows out of the island's left end. */
    .island::before {
      content: '';
      position: absolute;
      inset-block: 4px;
      inset-inline-start: 0;
      inline-size: var(--w, 0);
      border-radius: 999px;
      background: var(--folio-raised);
      opacity: 0;
      translate: var(--x, 0) 0;
      z-index: -1;
      transition: opacity var(--folio-duration-small) var(--folio-ease);
    }
    .island--measured::before { opacity: 1; }
    .island--glide::before {
      transition: opacity var(--folio-duration-small) var(--folio-ease), translate var(--folio-duration-medium) var(--folio-ease), inline-size var(--folio-duration-medium) var(--folio-ease);
    }
    .island__link {
      position: relative;
      display: inline-flex;
      align-items: center;
      block-size: 36px;
      padding: 0 14px;
      border-radius: 999px;
      color: var(--folio-text-muted);
      font-size: 0.9375rem;
      font-weight: 500;
      text-decoration: none;
      white-space: nowrap;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .island__link:hover, .island__link.is-active { color: var(--folio-text-title); }
    .island__link.is-active::after {
      content: '';
      position: absolute;
      inset-inline-start: 50%;
      inset-block-end: 5px;
      inline-size: 4px;
      block-size: 4px;
      margin-inline-start: -2px;
      border-radius: 50%;
      background: var(--folio-accent);
    }
    .island__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }

    .header__tools { grid-column: 3; justify-self: end; display: flex; align-items: center; gap: 6px; }
    /* Too little room for the faces by their full names: their short ones, whatever the width. */
    :host(.header--tight) .faces__long:has(+ .faces__short) { display: none; }
    :host(.header--tight) .faces__short { display: inline; }
    .header__langs { display: none; }

    /* ---- the faces: who the reader is looking at, as a segmented control --------------------
       The current face on the surface pill, the others as muted words; a face is an address
       (?as=), so the back button undoes it. Shown from 1024px; on a phone it is in the sheet. */
    .faces { display: none; align-items: center; gap: 2px; padding: 3px; margin-inline-end: 6px; border-radius: 10px; background: var(--folio-raised); }
    /* A face by its short name - the compact header the owner asked for; the full one is its title
       and what a screen reader hears. A face with no short name keeps its own. */
    .faces__short { display: inline; }
    .faces__long:has(+ .faces__short) { display: none; }
    .header__inner--probe .faces__long { display: inline !important; }
    .header__inner--probe .faces__short { display: none !important; }

    .faces__link {
      display: inline-flex;
      align-items: center;
      block-size: 30px;
      padding: 0 11px;
      border-radius: 8px;
      color: var(--folio-text-muted);
      font-size: 0.8125rem;
      font-weight: 500;
      white-space: nowrap;
      text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease), background-color var(--folio-duration-small) var(--folio-ease);
    }
    .faces__link:hover { color: var(--folio-text-title); }
    .faces__link.is-on { background: var(--folio-surface); color: var(--folio-text-title); box-shadow: 0 1px 2px rgb(0 0 0 / 0.08); }
    .faces__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    @media (min-width: 1024px) { .faces { display: inline-flex; } }

    /* Light or dark: an icon, no edge; the ground comes up under the pointer. */
    .header__theme {
      display: inline-grid;
      place-items: center;
      flex-shrink: 0;
      inline-size: 36px;
      block-size: 36px;
      padding: 0;
      border: 0;
      border-radius: 10px;
      background: transparent;
      color: var(--folio-text-title);
      cursor: pointer;
      transition: background-color var(--folio-duration-small) var(--folio-ease), scale 120ms var(--folio-ease);
    }
    .header__theme:active { scale: 0.94; background: var(--folio-raised); }
    .header__theme folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; transition: rotate 450ms cubic-bezier(0.2, 0, 0, 1); }
    :host-context([data-theme='dark']) .header__theme:not(.sheet__close) folio-icon { rotate: 180deg; }
    .header__theme:hover { background: var(--folio-raised); }
    .header__theme:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }

    .header__menu {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      padding: 0 2px;
      border: 0;
      background: none;
      color: var(--folio-text-title);
      font: inherit;
      font-size: 0.9375rem;
      font-weight: 500;
      cursor: pointer;
    }
    .header__menu:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: var(--folio-radius-1); }

    @media (min-width: 601px) {
      .island { display: inline-flex; }
      .header__langs { display: contents; }
      .header__menu { display: none; }
    }

    /* ---- the phone menu: the whole screen, the page's own ground --------------------- */
    .sheet {
      position: fixed;
      inset: 0;
      inline-size: 100%;
      max-inline-size: none;
      block-size: 100dvh;
      max-block-size: none;
      margin: 0;
      padding: 0;
      border: 0;
      background: var(--folio-bg);
      color: var(--folio-text);
      overflow-y: auto;
      overscroll-behavior: contain;
    }
    .sheet::backdrop { background: transparent; }
    .sheet[open] { animation: sheet-in 280ms cubic-bezier(0.2, 0, 0, 1) both; }
    @keyframes sheet-in { from { translate: 0 -100%; } to { translate: 0 0; } }
    .sheet[open] .sheet__links > li { animation: sheet-link 240ms cubic-bezier(0.2, 0, 0, 1) both; }
    .sheet[open] .sheet__links > li:nth-child(1) { animation-delay: 160ms; }
    .sheet[open] .sheet__links > li:nth-child(2) { animation-delay: 200ms; }
    .sheet[open] .sheet__links > li:nth-child(3) { animation-delay: 240ms; }
    .sheet[open] .sheet__links > li:nth-child(4) { animation-delay: 280ms; }
    .sheet[open] .sheet__links > li:nth-child(n + 5) { animation-delay: 320ms; }
    @keyframes sheet-link { from { opacity: 0; translate: 0 8px; } }
    @media (prefers-reduced-motion: reduce) { .sheet[open], .sheet[open] .sheet__links > li { animation: none; } }

    .sheet__inner {
      display: grid;
      grid-template-rows: auto 1fr auto;
      min-block-size: 100%;
      padding: 0 var(--folio-gutter) calc(24px + env(safe-area-inset-bottom, 0px));
    }
    .sheet__top { display: flex; align-items: center; justify-content: space-between; gap: 12px; block-size: var(--folio-header-height); }

    .sheet__nav { display: grid; align-content: start; gap: 28px; padding-block-start: 20px; }
    .sheet__links, .sheet__more { display: grid; margin: 0; padding: 0; list-style: none; }
    .sheet__link {
      position: relative;
      display: inline-flex;
      align-items: center;
      min-block-size: 56px;
      padding-inline-start: 18px;
      color: var(--folio-text-title);
      font-size: 2.125rem;
      font-weight: 500;
      line-height: 1.15;
      letter-spacing: -0.03em;
      text-decoration: none;
    }
    .sheet__link.is-active::before {
      content: '';
      position: absolute;
      inset-inline-start: 0;
      inset-block-start: 50%;
      inline-size: 6px;
      block-size: 6px;
      margin-block-start: -3px;
      border-radius: 50%;
      background: var(--folio-accent);
    }
    .sheet__more { padding-block-start: 24px; border-block-start: 1px solid var(--folio-border); }
    .sheet__more a {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      color: var(--folio-text-muted);
      font-size: 1rem;
      font-weight: 500;
      text-decoration: none;
    }
    .sheet__more a.is-active { color: var(--folio-text-title); }
    .sheet a:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: var(--folio-radius-1); }

    .sheet__faces { display: grid; gap: 10px; padding-block: 24px; border-block-start: 1px solid var(--folio-border); }
    .sheet__label { margin: 0; font-family: var(--folio-font-mono); font-size: 0.75rem; font-weight: 500; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .sheet__facelist { display: flex; flex-wrap: wrap; gap: 8px; }
    .sheet__face {
      display: inline-flex; align-items: center;
      min-block-size: 40px; padding: 0 14px;
      border: 1px solid var(--folio-edge); border-radius: 999px;
      color: var(--folio-text-muted); font-size: 0.9375rem; font-weight: 500; text-decoration: none;
    }
    .sheet__face.is-on { background: var(--folio-text-title); border-color: var(--folio-text-title); color: var(--folio-bg); }

    .sheet__foot { display: grid; gap: 8px; justify-items: start; align-self: end; padding-block-start: 24px; }
    .sheet__time { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .sheet__email { color: var(--folio-text-title); font-weight: 500; overflow-wrap: anywhere; text-decoration: none; }
  `
})
export class Header {
  readonly site = inject(SiteStore);
  readonly theme = inject(ThemeModeStore);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly sheet = viewChild<ElementRef<HTMLDialogElement>>('sheet');
  private readonly menuButton = viewChild<ElementRef<HTMLButtonElement>>('menuButton');
  private readonly island = viewChild<ElementRef<HTMLElement>>('island');

  /** Past 24px of scroll: the header takes the page's ground and a hairline. */
  readonly scrolled = signal(false);
  /** The header's parts do not fit with the faces by their full names (an owner's page in the island, a long name). */
  readonly tight = signal(false);
  private readonly inner = viewChild<ElementRef<HTMLElement>>('inner');
  readonly sheetOpen = signal(false);

  /** Where the island's pill sits: the current link's offset and width, measured in the browser. */
  readonly pill = signal({ x: 0, w: 0 });
  readonly measured = signal(false);
  /** The pill was in place before this move: it glides. From nowhere, it only fades in. */
  readonly glide = signal(false);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map(e => e.urlAfterRedirects),
      startWith(this.router.url)
    ),
    { initialValue: this.router.url }
  );

  /** The first word of the name, for the narrowest header. */
  readonly firstName = computed(() => (this.site.ownerName() ?? '').split(/\s+/)[0]);

  /** The address of a face: the page stays, `?as=` changes. */
  faceQuery(slug: string): Record<string, string> {
    return { [PROFESSION_PARAM]: slug };
  }

  constructor() {
    // A choice in the sheet is a navigation; the sheet goes with it.
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => this.closeSheet(false));

    const destroy = inject(DestroyRef);
    // Only a browser scrolls; the server renders the top of the page, where the header is clear.
    afterNextRender(() => {
      const win = this.document.defaultView;
      if (!win) return;
      const read = () => this.scrolled.set(win.scrollY > 24);
      // The pill again whenever a font lands and changes the widths. Asking `fonts.ready` instead
      // made the browser work out the page's styles there and then, inside hydration.
      const fonts = this.document.fonts;
      win.addEventListener('scroll', read, { passive: true });
      win.addEventListener('resize', this.measureSoon, { passive: true });
      fonts?.addEventListener('loadingdone', this.measureSoon);
      destroy.onDestroy(() => {
        win.removeEventListener('scroll', read);
        win.removeEventListener('resize', this.measureSoon);
        fonts?.removeEventListener('loadingdone', this.measureSoon);
        if (this.frame) win.cancelAnimationFrame(this.frame);
      });
      // The first reading in the next frame, on the layout that frame makes anyway: read here,
      // inside hydration, scrollY alone forced the whole page's styles on a phone.
      win.requestAnimationFrame(read);
      // The pill after the first paint.
      this.measureSoon();
    });

    // After every navigation, and when the owner's pages change the links: the pill moves.
    effect(() => {
      this.url();
      this.site.headerPages();
      this.site.professions();
      this.measureSoon();
    });
  }

  /** The frame a measurement waits for; a second request in the same frame joins it. */
  private frame = 0;

  /**
   * Measure in the next frame, once, however many reasons ask: a navigation, the fonts, a resize.
   * Measuring the moment each asked forced a layout of the whole page three and four times while
   * it hydrated - on a throttled phone that was 20 to 40 ms of a task the reader waits behind.
   */
  private readonly measureSoon = (): void => {
    const win = this.document.defaultView;
    if (!win || typeof win.requestAnimationFrame !== 'function' || this.frame) return;
    this.frame = win.requestAnimationFrame(() => {
      this.frame = 0;
      this.fit();
      this.placePill();
    });
  };

  /** Whether a media query of this header's own holds now - read without a layout. */
  private wide(query: string): boolean {
    return this.document.defaultView?.matchMedia(query).matches ?? false;
  }

  /**
   * Whether the parts fit with the faces by their full names. Measured with the long names shown,
   * so widening the window gives them back: the grid's side columns grow to their contents, and
   * a row wider than the header is the sign there is no room.
   */
  private fit(): void {
    const row = this.inner()?.nativeElement;
    if (!row) return;
    // The faces are in the bar from 1024px (`.faces` below); narrower, they live in the sheet and
    // there is nothing to fit.
    if (!this.wide('(min-width: 1024px)')) {
      if (this.tight()) this.tight.set(false);
      return;
    }
    row.classList.add('header__inner--probe');
    const over = row.scrollWidth > row.clientWidth + 1;
    row.classList.remove('header__inner--probe');
    if (over !== this.tight()) this.tight.set(over);
  }

  /** Measure the current link and put the pill under it; none current: the pill fades. */
  private placePill(): void {
    const nav = this.island()?.nativeElement;
    // The island is in the bar from 601px; on a phone the links are in the sheet.
    const link = this.wide('(min-width: 601px)') ? nav?.querySelector<HTMLElement>('.island__link.is-active') : null;
    if (!nav || !link) { this.measured.set(false); this.glide.set(false); return; }
    this.glide.set(this.measured());
    this.pill.set({ x: link.offsetLeft, w: link.offsetWidth });
    this.measured.set(true);
  }

  openSheet(): void {
    const dialog = this.sheet()?.nativeElement;
    if (!dialog || dialog.open) return;
    dialog.showModal();
    this.sheetOpen.set(true);
    // The page under the sheet stays where it was.
    this.document.documentElement.style.overflow = 'hidden';
  }

  closeSheet(returnFocus = true): void {
    const dialog = this.sheet()?.nativeElement;
    if (dialog?.open) dialog.close();
    this.closed(returnFocus);
  }

  /** The dialog closed - by Close, by Escape or by a navigation. */
  closed(returnFocus = true): void {
    if (!this.sheetOpen()) return;
    this.sheetOpen.set(false);
    this.document.documentElement.style.overflow = '';
    if (returnFocus) this.menuButton()?.nativeElement.focus();
  }
}
