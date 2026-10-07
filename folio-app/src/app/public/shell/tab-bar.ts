import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, inject, signal, viewChild
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { Icon } from 'design';
import { filter } from 'rxjs';
import { SiteStore } from '../../core/site/site';

/**
 * The navigation on a phone: five tabs in a flat bar at the bottom of the screen, under the
 * thumb, each a glyph and its word. Home, Work, About and Contact are the site's shape; the
 * fifth, More, opens a small sheet above the bar with the rest of what the header links - the
 * pages the owner put in the header and how this site is built - so nothing the header offers on
 * a desktop is out of reach on a phone. The header keeps the name and its Menu (the faces live
 * there). Shown under 768px only; the header's own links take over above that.
 *
 * The links carry the face and the language (`SiteStore.carried`), not the whole query: the CV's
 * own lens choice stays on the CV.
 */
@Component({
  selector: 'folio-tab-bar',
  imports: [RouterLink, RouterLinkActive, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'escape()' },
  template: `
    @if (open()) {
      <div class="sheet" id="tab-more" role="region" aria-label="More pages">
        <ul class="sheet__list">
          @for (page of site.headerPages(); track page.id) {
            <li><a class="sheet__link" [routerLink]="['/', page.slug]" [queryParams]="site.carried()" routerLinkActive="sheet__link--active" ariaCurrentWhenActive="page" [attr.lang]="page.language">{{ page.title }}</a></li>
          }
          <li><a class="sheet__link" routerLink="/cv" [queryParams]="site.carried()" routerLinkActive="sheet__link--active" ariaCurrentWhenActive="page">CV</a></li>
          <li><a class="sheet__link" routerLink="/threads" [queryParams]="site.carried()" routerLinkActive="sheet__link--active" ariaCurrentWhenActive="page">Throughlines</a></li>
          <li><a class="sheet__link" routerLink="/architecture" [queryParams]="site.carried()" routerLinkActive="sheet__link--active" ariaCurrentWhenActive="page">How this site is built</a></li>
        </ul>
      </div>
    }
    <nav class="bar" aria-label="Site">
      <ul class="bar__list">
        <li><a routerLink="/" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" [routerLinkActiveOptions]="{ exact: true }" [queryParams]="site.carried()" class="bar__tab"><folio-icon name="home" /><span>Home</span></a></li>
        <li><a routerLink="/work" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" [queryParams]="site.carried()" class="bar__tab"><folio-icon name="layers" /><span>Work</span></a></li>
        <li><a routerLink="/about" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" [queryParams]="site.carried()" class="bar__tab"><folio-icon name="user" /><span>About</span></a></li>
        <li><a routerLink="/contact" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" [queryParams]="site.carried()" class="bar__tab"><folio-icon name="mail" /><span>Contact</span></a></li>
        <li>
          <button #more type="button" class="bar__tab" [class.bar__tab--active]="open()" [attr.aria-expanded]="open()" aria-controls="tab-more" (click)="toggle()">
            <folio-icon name="more" /><span>More</span>
          </button>
        </li>
      </ul>
    </nav>
  `,
  styles: `
    /* A flat bar on the page's own ground, a hairline above it - no capsule, no glass. Each tab
       a 20px icon over its word; the page you are on in ink with a 1px accent rule over it. */
    :host { display: none; }
    @media (max-width: 767px) {
      :host {
        display: block;
        position: fixed;
        inset-inline: 0;
        inset-block-end: 0;
        z-index: 10;
      }
    }
    .bar {
      border-block-start: 1px solid var(--folio-border);
      background: var(--folio-bg);
      padding-block-end: env(safe-area-inset-bottom, 0px);
    }
    .bar__list {
      display: grid;
      grid-template-columns: repeat(5, minmax(0, 1fr));
      margin: 0;
      padding: 0 var(--folio-space-2);
      list-style: none;
    }
    .bar__tab {
      position: relative;
      display: grid;
      justify-items: center;
      align-content: center;
      gap: 4px;
      inline-size: 100%;
      min-block-size: 56px;
      padding: 0;
      border: 0;
      background: none;
      text-decoration: none;
      color: var(--folio-text-muted);
      font: inherit;
      font-size: 0.6875rem;
      font-weight: 500;
      line-height: 1;
      cursor: pointer;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .bar__tab folio-icon { inline-size: 20px; block-size: 20px; vertical-align: 0; }
    .bar__tab:hover { color: var(--folio-text-title); }
    .bar__tab--active { color: var(--folio-text-title); }
    .bar__tab--active::before {
      content: '';
      position: absolute;
      inset-block-start: -1px;
      inset-inline: 30%;
      block-size: 1px;
      background: var(--folio-accent);
    }
    .bar__tab:focus-visible, .sheet__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: var(--folio-radius-1); }

    /* The rest of the header's links, on a solid panel above the bar. */
    .sheet {
      position: absolute;
      inset-inline: var(--folio-space-3);
      inset-block-end: calc(100% + var(--folio-space-2));
      padding: 6px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-control);
      background: var(--folio-surface);
      box-shadow: var(--folio-shadow-float);
      animation: more-in var(--folio-duration-medium) var(--folio-ease) both;
    }
    @keyframes more-in { from { opacity: 0; translate: 0 8px; } to { opacity: 1; translate: 0 0; } }
    .sheet__list { display: grid; gap: 2px; margin: 0; padding: 0; list-style: none; }
    .sheet__link {
      display: flex;
      align-items: center;
      min-block-size: 44px;
      padding-inline: var(--folio-space-3);
      border-radius: var(--folio-radius-1);
      text-decoration: none;
      color: var(--folio-text-title);
      font-size: 0.9375rem;
      font-weight: 500;
    }
    .sheet__link:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .sheet__link--active { color: var(--folio-text-title); text-decoration: underline; text-decoration-color: var(--folio-accent); text-decoration-thickness: 1px; text-underline-offset: 6px; }
  `
})
export class TabBar {
  readonly site = inject(SiteStore);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly more = viewChild<ElementRef<HTMLButtonElement>>('more');

  readonly open = signal(false);

  constructor() {
    // A choice in the sheet is a navigation; the sheet goes with it.
    inject(Router).events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => this.open.set(false));

    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const doc = this.host.nativeElement.ownerDocument;
      const away = (e: Event) => { if (!this.host.nativeElement.contains(e.target as Node)) this.open.set(false); };
      doc.addEventListener('pointerdown', away);
      destroy.onDestroy(() => doc.removeEventListener('pointerdown', away));
    });
  }

  toggle(): void {
    this.open.update(o => !o);
    if (this.open()) setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('.sheet__link')?.focus());
  }

  escape(): void {
    if (!this.open()) return;
    this.open.set(false);
    this.more()?.nativeElement.focus();
  }
}
