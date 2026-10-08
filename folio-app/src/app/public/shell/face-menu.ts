import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, inject, input, signal
} from '@angular/core';
import { Icon } from 'design';
import { SiteStore } from '../../core/site/site';

/**
 * Which face of the portfolio this is, as a quiet text control: the chosen face's name and a
 * chevron ("Engineer ▾"), no chip, no box. It opens a small menu of every face with its
 * headline; the chosen one carries the accent's mark. The same `chooseProfession` behind it as
 * everywhere, so the address and the back button behave the same whichever control was used.
 * The menu closes on a choice, on Escape (focus back on the button) and on a click anywhere
 * else; ↑ and ↓ move along it, Home and End go to its ends.
 *
 * `variant="list"` is the same choice laid out in place - the phone menu's sheet - as a column of
 * faces with their headlines, no popover.
 *
 * Not rendered when the owner defined fewer than two faces: a switch with one position is not one.
 */
@Component({
  selector: 'folio-face-menu',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.face--list]': "variant() === 'list'" },
  template: `
    @if (site.professions().length > 1) {
      @if (variant() === 'list') {
        <div class="list" role="group" aria-label="Viewing as">
          @for (p of site.professions(); track p.slug) {
            <button
              type="button"
              class="item"
              [class.item--on]="site.profession()?.slug === p.slug"
              [attr.aria-pressed]="site.profession()?.slug === p.slug"
              (click)="choose(p.slug)">
              <span class="item__title">{{ p.title }}</span>
              @if (p.headline) { <span class="item__line">{{ p.headline }}</span> }
            </button>
          }
        </div>
      } @else {
        <button
          type="button"
          class="trigger"
          [attr.aria-expanded]="open()"
          aria-haspopup="menu"
          [attr.aria-label]="'Viewing as ' + (site.faceLabel(site.profession()) || 'everything') + '. Change'"
          (click)="toggle()"
          (keydown)="onKey($event)">
          <span>{{ site.faceLabel(site.profession()) || 'Everything' }}</span>
          <folio-icon name="chevron-down" class="trigger__chevron" />
        </button>

        @if (open()) {
          <div class="menu" role="menu" aria-label="Viewing as" (keydown)="onKey($event)">
            @for (p of site.professions(); track p.slug) {
              <button
                type="button"
                role="menuitemradio"
                class="item"
                [class.item--on]="site.profession()?.slug === p.slug"
                [attr.aria-checked]="site.profession()?.slug === p.slug"
                (click)="choose(p.slug)">
                <span class="item__title">{{ p.title }}</span>
                @if (p.headline) { <span class="item__line">{{ p.headline }}</span> }
              </button>
            }
          </div>
        }
      }
    }
  `,
  styles: `
    :host { position: relative; display: inline-block; }
    :host(.face--list) { display: block; }

    /* A word and a chevron at the links' size and weight: muted until hovered or open. */
    /* The face as a quiet pill: a word, a chevron and an edge, so it reads as a choice to make. */
    .trigger {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      min-block-size: 40px;
      padding: 0 12px 0 14px;
      border: 1px solid var(--folio-border);
      border-radius: 999px;
      background: var(--folio-surface);
      color: var(--folio-text-title);
      font: inherit;
      font-size: 0.9375rem;
      font-weight: 500;
      white-space: nowrap;
      cursor: pointer;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .trigger:hover, .trigger[aria-expanded='true'] { border-color: var(--folio-control); }
    .trigger:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .trigger__chevron { inline-size: 16px; block-size: 16px; vertical-align: 0; transition: rotate var(--folio-duration-small) var(--folio-ease); }
    .trigger[aria-expanded='true'] .trigger__chevron { rotate: 180deg; }

    .menu {
      position: absolute;
      inset-inline-end: 0;
      inset-block-start: calc(100% + 4px);
      z-index: 20;
      display: grid;
      gap: 2px;
      min-inline-size: 16rem;
      max-inline-size: min(22rem, calc(100vw - 2 * var(--folio-gutter)));
      padding: 6px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-control);
      background: var(--folio-surface);
      box-shadow: var(--folio-shadow-float);
      animation: menu-in var(--folio-duration-medium) var(--folio-ease) both;
    }
    @keyframes menu-in { from { opacity: 0; translate: 0 -4px; } to { opacity: 1; translate: 0 0; } }

    /* One face: its title, its headline under it; the chosen one marked by a short accent rule. */
    .item {
      position: relative;
      display: grid;
      gap: 2px;
      inline-size: 100%;
      padding: 10px 12px 10px 16px;
      border: 0;
      border-radius: var(--folio-radius-1);
      background: transparent;
      color: var(--folio-text-title);
      font: inherit;
      text-align: start;
      cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .item::before {
      content: '';
      position: absolute;
      inset-inline-start: 4px;
      inset-block: 12px;
      inline-size: 2px;
      border-radius: 1px;
      background: transparent;
    }
    .item--on::before { background: var(--folio-accent); }
    .item:hover { background: var(--folio-raised); }
    .item:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    .item__title { font-size: 0.9375rem; font-weight: 500; }
    .item--on .item__title { font-weight: 600; }
    .item__line { font-size: 0.8125rem; line-height: 1.4; color: var(--folio-text-muted); }

    /* In place, in the phone sheet: the same items, a hairline between them. */
    .list { display: grid; }
    .list .item { padding-block: 12px; border-radius: 0; border-block-start: 1px solid var(--folio-border); }
    .list .item:last-child { border-block-end: 1px solid var(--folio-border); }
    .list .item::before { inset-inline-start: 0; }
    .list .item:hover { background: transparent; }
    .list .item:hover .item__title { color: var(--folio-accent); }
  `
})
export class FaceMenu {
  readonly site = inject(SiteStore);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroy = inject(DestroyRef);

  /** `menu`: the quiet text control with a popover (header). `list`: the faces in place (phone sheet). */
  readonly variant = input<'menu' | 'list'>('menu');

  readonly open = signal(false);

  constructor() {
    afterNextRender(() => {
      const doc = this.host.nativeElement.ownerDocument;
      const away = (e: Event) => { if (!this.host.nativeElement.contains(e.target as Node)) this.open.set(false); };
      doc.addEventListener('pointerdown', away);
      this.destroy.onDestroy(() => doc.removeEventListener('pointerdown', away));
    });
  }

  toggle(): void {
    this.open.update(o => !o);
    if (this.open()) setTimeout(() => this.items()[this.chosenIndex()]?.focus());
  }

  choose(slug: string): void {
    const wasOpen = this.open();
    this.open.set(false);
    this.site.chooseProfession(slug);
    if (wasOpen) setTimeout(() => this.host.nativeElement.querySelector<HTMLButtonElement>('.trigger')?.focus());
  }

  onKey(e: KeyboardEvent): void {
    if (e.key === 'Escape' && this.open()) {
      e.stopPropagation();
      this.open.set(false);
      this.host.nativeElement.querySelector<HTMLButtonElement>('.trigger')?.focus();
      return;
    }
    if (e.key === 'Tab' && this.open()) { this.open.set(false); return; }
    if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(e.key)) return;
    e.preventDefault();
    if (!this.open()) { this.toggle(); return; }
    const items = this.items();
    const at = items.indexOf(this.host.nativeElement.ownerDocument.activeElement as HTMLButtonElement);
    const to = e.key === 'Home' ? 0
      : e.key === 'End' ? items.length - 1
      : (at + (e.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length;
    items[to]?.focus();
  }

  private items(): HTMLButtonElement[] {
    return [...this.host.nativeElement.querySelectorAll<HTMLButtonElement>('.menu .item')];
  }

  private chosenIndex(): number {
    const i = this.site.professions().findIndex(p => p.slug === this.site.profession()?.slug);
    return i < 0 ? 0 : i;
  }
}
