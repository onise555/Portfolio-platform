import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, inject, signal, viewChild
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { Icon } from 'design';
import { filter } from 'rxjs';
import { SiteStore } from '../../core/site/site';

/**
 * The navigation on a phone: five tabs in a glass capsule at the bottom of the screen, under
 * the thumb, each a glyph and its word. Home, Work, About and Contact are the site's shape; the
 * fifth, More, opens a small sheet above the bar with the rest of what the header links - the
 * pages the owner put in the header and how this site is built - so nothing the header offers on
 * a desktop is out of reach on a phone. The header keeps the name and the face chip and nothing
 * else. Shown under 768px only; the header's own links take over above that.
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
    :host { display: none; }
    @media (max-width: 767px) {
      :host {
        display: grid;
        gap: var(--folio-space-2);
        position: fixed;
        inset-inline: var(--folio-space-3);
        inset-block-end: calc(var(--folio-space-3) + env(safe-area-inset-bottom, 0px));
        z-index: 10;
      }
    }
    .bar__list, .sheet {
      border: 1px solid var(--folio-border);
      border-radius: 28px;
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge), 0 16px 40px -18px rgba(0, 0, 0, 0.6);
    }
    .bar__list {
      display: grid;
      grid-template-columns: repeat(5, minmax(0, 1fr));
      gap: 2px;
      margin: 0;
      padding: 6px;
      list-style: none;
    }
    .bar__tab {
      display: grid;
      justify-items: center;
      align-content: center;
      gap: 2px;
      inline-size: 100%;
      min-block-size: 44px;
      padding: 6px 0 5px;
      border: 0;
      border-radius: 22px;
      background: none;
      text-decoration: none;
      color: var(--folio-text-muted);
      font: inherit;
      font-size: 11px;
      font-weight: 500;
      line-height: 1;
      cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .bar__tab folio-icon { font-size: 20px; }
    .bar__tab--active { color: var(--folio-text); background: var(--folio-surface); box-shadow: inset 0 0 0 1px var(--folio-border); }
    .bar__tab:focus-visible, .sheet__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    /* The rest of the header's links, in a panel of the same glass above the bar. */
    .sheet { padding: var(--folio-space-2); border-radius: var(--folio-radius-2); }
    .sheet__list { display: grid; gap: 2px; margin: 0; padding: 0; list-style: none; }
    .sheet__link {
      display: flex;
      align-items: center;
      min-block-size: 44px;
      padding-inline: var(--folio-space-3);
      border-radius: var(--folio-radius-2);
      text-decoration: none;
      color: var(--folio-text);
      font-weight: 500;
    }
    .sheet__link:hover { background: color-mix(in oklab, var(--folio-text) 6%, transparent); }
    .sheet__link--active { background: var(--folio-surface); box-shadow: inset 0 0 0 1px var(--folio-border); }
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
