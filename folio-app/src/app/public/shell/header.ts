import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, signal, viewChild
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { SiteStore } from '../../core/site/site';
import { FaceMenu } from './face-menu';
import { LanguageSwitch } from './language-switch';
import { LocalTime } from './local-time';

/**
 * The header. Not a bar with things in it: the name and, beside it in the faint mono, where the
 * owner is and their time; at the other end Work · About · Contact as plain words and the face
 * as a quiet text control. Transparent over the top of the page; past 24px of scroll it takes the
 * page's own ground and a hairline under it - no glass, no blur, no capsule. 72px tall from 768,
 * 60 on a phone, its sides on the page gutter so the name starts where the content does.
 *
 * Every link is a route carrying the face and the language (`SiteStore.carried`). The owner's
 * pages marked `showInHeader` follow Contact; under the Engineer lens so does the colophon. The
 * active page is said by `aria-current` and drawn as a 1px accent rule under the word - a tab
 * marker, never a hover effect. Search has no control here: Ctrl/⌘K opens it from anywhere, and
 * the footer and the phone menu name it.
 *
 * On a phone: the name, and "Menu" - a full-screen sheet (a modal <dialog>, so focus stays in it
 * and Escape closes it) with the three links large, the owner's other pages, the faces, the
 * languages, the email and the local time.
 */
@Component({
  selector: 'folio-header',
  imports: [RouterLink, RouterLinkActive, FaceMenu, LanguageSwitch, LocalTime],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.header--solid]': 'scrolled()', '[class.header--share]': 'onShare()' },
  template: `
    <div class="header__inner">
      <div class="header__who">
        <a class="header__name" routerLink="/" [queryParams]="site.carried()">
          @if (site.ownerName(); as name) {
            <span class="header__word--full">{{ name }}</span>
            <span class="header__word--short" aria-hidden="true">{{ firstName() }}</span>
          } @else {
            Home
          }
        </a>
        <folio-local-time class="header__time" />
      </div>

      <nav class="header__nav" aria-label="Site">
        <ul class="header__list">
          <li><a class="header__link" routerLink="/work" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Work</a></li>
          <li><a class="header__link" routerLink="/about" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">About</a></li>
          <li><a class="header__link" routerLink="/contact" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">Contact</a></li>
          <!-- The colophon is for the engineer: here under that lens, in the footer for everyone. -->
          @if (site.lens() === 'Engineer') {
            <li><a class="header__link" routerLink="/architecture" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">How this site is built</a></li>
          }
          @for (page of site.headerPages(); track page.id) {
            <li><a class="header__link" [routerLink]="['/', page.slug]" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page" [attr.lang]="page.language">{{ page.title }}</a></li>
          }
        </ul>
      </nav>

      @if (!onShare()) { <folio-face-menu class="header__face" /> }

      <button #menuButton type="button" class="header__menu" aria-haspopup="dialog" [attr.aria-expanded]="sheetOpen()" (click)="openSheet()">Menu</button>
    </div>

    <dialog #sheet class="sheet" aria-label="Menu" (close)="closed()" (cancel)="closed()">
      <div class="sheet__inner">
        <div class="sheet__top">
          <a class="header__name" routerLink="/" [queryParams]="site.carried()">{{ site.ownerName() || 'Home' }}</a>
          <button type="button" class="header__menu sheet__close" (click)="closeSheet()">Close</button>
        </div>

        <nav class="sheet__nav" aria-label="Site">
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
            <li><a routerLink="/architecture" [queryParams]="site.carried()" routerLinkActive="is-active" ariaCurrentWhenActive="page">How this site is built</a></li>
          </ul>
        </nav>

        @if (!onShare() && site.professions().length > 1) {
          <section class="sheet__group" aria-labelledby="sheet-faces">
            <h2 class="sheet__label" id="sheet-faces">Viewing as</h2>
            <folio-face-menu variant="list" />
          </section>
        }

        <div class="sheet__langs"><folio-language-switch /></div>

        <div class="sheet__foot">
          @if (site.portfolio()?.contact?.email; as email) {
            <a class="sheet__email" [href]="'mailto:' + email">{{ email }}</a>
          }
          <folio-local-time />
        </div>
      </div>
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
    /* Past the first 24px: the page's own ground and a hairline. Nothing blurs. */
    :host(.header--solid) { background-color: var(--folio-bg); border-block-end-color: var(--folio-border); }

    .header__inner {
      display: flex;
      align-items: center;
      gap: var(--folio-space-4);
      block-size: 100%;
      inline-size: 100%;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding-inline: var(--folio-gutter);
    }

    .header__who { display: flex; align-items: baseline; gap: 12px; flex: 1 1 auto; min-inline-size: 0; }

    .header__name {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      min-inline-size: 0;
      color: var(--folio-text-title);
      font-size: 0.9375rem;
      font-weight: 500;
      letter-spacing: -0.005em;
      text-decoration: none;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .header__name:hover { color: var(--folio-text-title); }
    .header__word--short { display: none; }
    @media (max-width: 379px) { .header__word--full { display: none; } .header__word--short { display: inline; } }

    .header__time { display: none; }
    @media (min-width: 900px) { .header__time { display: inline-flex; } }

    .header__nav { display: none; }
    .header__list { display: flex; align-items: center; gap: var(--folio-space-4); margin: 0; padding: 0; list-style: none; }
    .header__link {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      color: var(--folio-text-muted);
      font-size: 0.9375rem;
      font-weight: 500;
      text-decoration: none;
      white-space: nowrap;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .header__link:hover { color: var(--folio-text-title); }
    /* The page you are on: ink, and a 1px accent rule 6px under the baseline. */
    .header__link.is-active, .sheet__link.is-active {
      color: var(--folio-text-title);
      text-decoration: underline;
      text-decoration-color: var(--folio-accent);
      text-decoration-thickness: 1px;
      text-underline-offset: 6px;
    }
    .header__link:focus-visible, .header__name:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }

    .header__face { display: none; }

    .header__menu {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      padding: 0;
      border: 0;
      background: none;
      color: var(--folio-text-title);
      font: inherit;
      font-size: 0.9375rem;
      font-weight: 500;
      cursor: pointer;
    }
    .header__menu:hover { color: var(--folio-accent); }
    .header__menu:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }

    @media (min-width: 768px) {
      .header__nav { display: block; }
      .header__face { display: inline-block; }
      .header__menu:not(.sheet__close) { display: none; }
    }
    :host(.header--share) .header__face { display: none; }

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
    .sheet[open] { animation: sheet-in var(--folio-duration-medium) var(--folio-ease) both; }
    @keyframes sheet-in { from { opacity: 0; translate: 0 8px; } to { opacity: 1; translate: 0 0; } }

    .sheet__inner {
      display: grid;
      align-content: start;
      gap: var(--folio-space-5);
      min-block-size: 100%;
      padding: 0 var(--folio-gutter) calc(var(--folio-space-5) + env(safe-area-inset-bottom, 0px));
    }
    .sheet__top { display: flex; align-items: center; justify-content: space-between; gap: var(--folio-space-3); block-size: var(--folio-header-height); }

    .sheet__nav { display: grid; gap: var(--folio-space-4); }
    .sheet__links, .sheet__more { display: grid; margin: 0; padding: 0; list-style: none; }
    .sheet__link {
      display: inline-flex;
      align-items: center;
      min-block-size: 52px;
      color: var(--folio-text-title);
      font-family: var(--folio-font-display);
      font-size: 2rem;
      font-weight: 500;
      line-height: 1.15;
      letter-spacing: -0.02em;
      text-decoration: none;
    }
    .sheet__link.is-active { text-underline-offset: 8px; }
    .sheet__more a {
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      color: var(--folio-text-muted);
      font-size: 0.9375rem;
      font-weight: 500;
      text-decoration: none;
    }
    .sheet__more a.is-active { color: var(--folio-text-title); }
    .sheet a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }

    .sheet__group { display: grid; gap: var(--folio-space-2); }
    .sheet__label { margin: 0; font-size: 0.8125rem; font-weight: 500; color: var(--folio-text-faint); letter-spacing: 0; }

    .sheet__foot { display: grid; gap: var(--folio-space-2); align-self: end; }
    .sheet__email { justify-self: start; color: var(--folio-accent); font-weight: 500; overflow-wrap: anywhere; text-decoration: none; }
  `
})
export class Header {
  readonly site = inject(SiteStore);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly sheet = viewChild<ElementRef<HTMLDialogElement>>('sheet');
  private readonly menuButton = viewChild<ElementRef<HTMLButtonElement>>('menuButton');

  /** Past 24px of scroll: the header takes the page's ground and a hairline. */
  readonly scrolled = signal(false);
  readonly sheetOpen = signal(false);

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

  /** A share link has its face chosen by the owner; the face control stays away. */
  readonly onShare = computed(() => this.url().startsWith('/s/'));

  constructor() {
    // A choice in the sheet is a navigation; the sheet goes with it.
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => this.closeSheet(false));

    const destroy = inject(DestroyRef);
    // Only a browser scrolls; the server renders the top of the page, where the header is clear.
    afterNextRender(() => {
      const win = this.document.defaultView;
      if (!win) return;
      const read = () => this.scrolled.set(win.scrollY > 24);
      read();
      win.addEventListener('scroll', read, { passive: true });
      destroy.onDestroy(() => win.removeEventListener('scroll', read));
    });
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
