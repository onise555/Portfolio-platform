import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, signal
} from '@angular/core';
import { SiteStore } from '../../core/site/site';

/**
 * The face switch where a row of four words does not fit: one chip that names the chosen
 * face - the red dot, "Fullstack" - and opens a small panel with all of them. The same
 * `chooseProfession` behind it as the segmented control, so the address and the back button
 * behave the same whichever control was used. The panel closes on a choice, on Escape and on
 * a click anywhere else; ↑ and ↓ move along it.
 */
@Component({
  selector: 'folio-face-menu',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.professions().length > 1) {
      <button
        type="button"
        class="chip"
        [attr.aria-expanded]="open()"
        aria-haspopup="menu"
        aria-label="Which of my faces to show"
        (click)="open.set(!open())"
        (keydown)="onKey($event)">
        <span class="chip__dot" aria-hidden="true"></span>
        <span class="chip__word">{{ shortTitle(site.profession()?.title ?? '') }}</span>
        <span class="chip__all" aria-hidden="true">{{ site.professions().length }}</span>
      </button>

      @if (open()) {
        <div class="menu" role="menu" (keydown)="onKey($event)">
          @for (p of site.professions(); track p.slug) {
            <button
              type="button"
              role="menuitemradio"
              class="menu__item"
              [attr.aria-checked]="site.profession()?.slug === p.slug"
              [class.menu__item--active]="site.profession()?.slug === p.slug"
              (click)="choose(p.slug)">
              <span class="chip__dot" aria-hidden="true"></span>
              <span class="menu__title">{{ p.title }}</span>
              @if (p.headline) { <span class="menu__line">{{ p.headline }}</span> }
            </button>
          }
        </div>
      }
    }
  `,
  styles: `
    :host { position: relative; display: inline-block; }

    .chip {
      display: inline-flex; align-items: center; gap: 0.5em;
      min-block-size: 36px;
      padding: 0 var(--folio-space-2) 0 var(--folio-space-3);
      border: 1px solid var(--folio-border);
      border-radius: 999px;
      background: var(--folio-surface);
      color: var(--folio-text);
      font: inherit;
      font-size: var(--folio-step--1);
      font-weight: 500;
      cursor: pointer;
      white-space: nowrap;
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .chip:hover, .chip[aria-expanded='true'] { border-color: var(--folio-text); }
    .chip:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .chip__dot { inline-size: 8px; block-size: 8px; border-radius: 50%; background: var(--folio-accent); flex-shrink: 0; }
    /* How many faces there are, on a small tile: the hint that this opens. */
    .chip__all {
      display: inline-grid; place-items: center;
      inline-size: 22px; block-size: 22px;
      border-radius: 50%;
      background: color-mix(in oklab, var(--folio-text) 8%, transparent);
      color: var(--folio-text-muted);
      font-size: 11px; font-weight: 600;
    }

    .menu {
      position: absolute;
      inset-inline-end: 0;
      inset-block-start: calc(100% + 8px);
      min-inline-size: 16rem;
      max-inline-size: min(22rem, calc(100vw - 2 * var(--folio-space-4)));
      padding: 6px;
      display: grid;
      gap: 2px;
      z-index: 20;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      /* Denser than a panel: a menu floats over text and must be read, not seen through. */
      background: color-mix(in oklab, var(--folio-surface) 94%, transparent);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge), 0 16px 40px -16px rgba(0, 0, 0, 0.6);
      animation: menu-in var(--folio-duration-medium) var(--folio-ease) both;
    }
    @keyframes menu-in { from { opacity: 0; translate: 0 -4px; } to { opacity: 1; translate: 0 0; } }

    .menu__item {
      display: grid;
      grid-template-columns: 8px minmax(0, 1fr);
      column-gap: var(--folio-space-2);
      align-items: center;
      text-align: start;
      padding: var(--folio-space-2) var(--folio-space-3);
      border: 0;
      border-radius: var(--folio-radius-1);
      background: transparent;
      color: var(--folio-text);
      font: inherit;
      cursor: pointer;
    }
    .menu__item .chip__dot { background: transparent; border: 1.5px solid currentColor; color: var(--folio-text-muted); }
    .menu__item--active .chip__dot { background: var(--folio-accent); border-color: var(--folio-accent); }
    .menu__item:hover, .menu__item:focus-visible { background: color-mix(in oklab, var(--folio-text) 8%, transparent); outline: none; }
    .menu__title { font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-0); }
    .menu__line { grid-column: 2; font-size: var(--folio-step--1); color: var(--folio-text-muted); line-height: 1.35; }
  `
})
export class FaceMenu {
  readonly site = inject(SiteStore);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroy = inject(DestroyRef);

  readonly open = signal(false);

  constructor() {
    afterNextRender(() => {
      const doc = this.host.nativeElement.ownerDocument;
      const away = (e: Event) => { if (!this.host.nativeElement.contains(e.target as Node)) this.open.set(false); };
      doc.addEventListener('pointerdown', away);
      this.destroy.onDestroy(() => doc.removeEventListener('pointerdown', away));
    });
  }

  choose(slug: string): void {
    this.open.set(false);
    this.site.chooseProfession(slug);
  }

  shortTitle(title: string): string {
    return title.split(/[\s,]+/)[0];
  }

  onKey(e: KeyboardEvent): void {
    if (e.key === 'Escape') { this.open.set(false); return; }
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
    e.preventDefault();
    if (!this.open()) { this.open.set(true); return; }
    const items = [...this.host.nativeElement.querySelectorAll<HTMLButtonElement>('.menu__item')];
    const at = items.indexOf(this.host.nativeElement.ownerDocument.activeElement as HTMLButtonElement);
    const to = (at + (e.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length;
    items[to]?.focus();
  }
}
