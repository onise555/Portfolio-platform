import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AdminNav } from './nav';

/**
 * The open section's screens, as tabs under the screen's head (the sheet, section 16: "All work 9
 * · From a repository · Bin 1"): 40 tall, the open one underlined in the ink, a count beside the
 * ones that have one, wrapping on a narrow screen rather than scrolling. Draws nothing on a screen
 * whose section has no tabs, or on a detail screen inside one.
 */
@Component({
  selector: 'folio-admin-tabs',
  imports: [RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (nav.tabs(); as t) {
      <nav class="tabs" [attr.aria-label]="nav.current()?.label">
        @for (tab of t; track tab.path) {
          <a class="tabs__tab" [routerLink]="tab.path" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: !!tab.exact }" ariaCurrentWhenActive="page">
            {{ tab.label }}@if (nav.count(tab); as n) { <small>{{ n }}</small> }
          </a>
        }
      </nav>
    }
  `,
  styles: `
    /* No box of its own: on a screen without tabs nothing takes a row of the screen's grid. */
    :host { display: contents; }
    .tabs { display: flex; flex-wrap: wrap; gap: 2px; border-block-end: 1px solid var(--folio-border); }
    .tabs__tab {
      position: relative; display: inline-flex; align-items: center; gap: 6px; block-size: 40px; padding: 0 12px;
      color: var(--folio-text-muted); font-size: 14px; font-weight: 500; text-decoration: none; white-space: nowrap;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .tabs__tab::before { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    .tabs__tab:first-child { padding-inline-start: 8px; }
    .tabs__tab small { font-family: var(--folio-font-mono); font-size: 11px; font-weight: 500; color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
    .tabs__tab:hover { color: var(--folio-text-title); }
    .tabs__tab.on { color: var(--folio-text-title); }
    .tabs__tab.on::after { content: ""; position: absolute; inset-inline: 10px; inset-block-end: -1px; block-size: 2px; border-radius: 2px; background: var(--folio-text-title); }
    .tabs__tab:first-child.on::after { inset-inline-start: 6px; }
    .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: 6px; }
    @media (max-width: 600px) { .tabs__tab { block-size: 36px; padding: 0 10px; font-size: 13.5px; } }
  `
})
export class SectionTabs {
  readonly nav = inject(AdminNav);
}
