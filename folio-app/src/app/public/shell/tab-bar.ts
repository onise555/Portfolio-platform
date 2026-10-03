import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { Icon } from 'design';

/**
 * The navigation on a phone: four tabs in a glass capsule at the bottom of the screen, under
 * the thumb, each a glyph and its word. The header keeps the name and the face chip and
 * nothing else, so the top of a small screen is not three rows of controls. Shown under
 * 768px only; the header's own links take over above that.
 */
@Component({
  selector: 'folio-tab-bar',
  imports: [RouterLink, RouterLinkActive, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="bar" aria-label="Site">
      <ul class="bar__list">
        <li><a routerLink="/" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" [routerLinkActiveOptions]="{ exact: true }" queryParamsHandling="preserve" class="bar__tab"><folio-icon name="home" /><span>Home</span></a></li>
        <li><a routerLink="/work" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" queryParamsHandling="preserve" class="bar__tab"><folio-icon name="layers" /><span>Work</span></a></li>
        <li><a routerLink="/about" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" queryParamsHandling="preserve" class="bar__tab"><folio-icon name="user" /><span>About</span></a></li>
        <li><a routerLink="/contact" routerLinkActive="bar__tab--active" ariaCurrentWhenActive="page" queryParamsHandling="preserve" class="bar__tab"><folio-icon name="mail" /><span>Contact</span></a></li>
      </ul>
    </nav>
  `,
  styles: `
    :host { display: none; }
    @media (max-width: 767px) {
      :host {
        display: block;
        position: fixed;
        inset-inline: var(--folio-space-3);
        inset-block-end: calc(var(--folio-space-3) + env(safe-area-inset-bottom, 0px));
        z-index: 10;
      }
    }
    .bar__list {
      display: grid;
      grid-template-columns: repeat(4, minmax(0, 1fr));
      gap: 2px;
      margin: 0;
      padding: 6px;
      list-style: none;
      border: 1px solid var(--folio-border);
      border-radius: 28px;
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge), 0 16px 40px -18px rgba(0, 0, 0, 0.6);
    }
    .bar__tab {
      display: grid;
      justify-items: center;
      gap: 2px;
      padding: 6px 0 5px;
      border-radius: 22px;
      text-decoration: none;
      color: var(--folio-text-muted);
      font-size: 11px;
      font-weight: 500;
      line-height: 1;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .bar__tab folio-icon { font-size: 20px; }
    .bar__tab--active { color: var(--folio-text); background: var(--folio-surface); box-shadow: inset 0 0 0 1px var(--folio-border); }
    .bar__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class TabBar {}
