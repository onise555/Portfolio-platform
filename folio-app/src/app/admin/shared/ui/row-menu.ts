import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, inject, input, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';

/** One thing the menu can do: go somewhere in the admin, open a page outside it, or run. */
export interface RowMenuItem {
  label: string;
  link?: unknown[];
  href?: string;
  run?: () => void;
  danger?: boolean;
  disabled?: boolean;
  /** A rule above it: the destructive end of the list. */
  divider?: boolean;
}

/**
 * The "⋯" at the end of a row (the sheet's .tbl .ibtn): a 32px button that opens the row's
 * actions as a menu under it - or over it, when the screen ends first. The menu takes the focus,
 * arrows move through it, Escape and a click elsewhere close it and give the focus back to the
 * button. One row's actions stay one click away without a row of buttons on every line.
 */
@Component({
  selector: 'folio-row-menu',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:click)': 'outside($event)', '(document:keydown.escape)': 'escape()' },
  template: `
    <button #trigger class="rm__btn" type="button" [attr.aria-label]="label()" aria-haspopup="menu" [attr.aria-expanded]="open()" (click)="toggle()">
      <folio-icon name="more" />
    </button>
    @if (open()) {
      <div #list class="rm__list" [class.rm__list--up]="up()" role="menu" [attr.aria-label]="label()" (keydown)="key($event)">
        @for (i of items(); track i.label) {
          @if (i.divider) { <span class="rm__rule" role="separator"></span> }
          @if (i.link) {
            <a class="rm__i" role="menuitem" [routerLink]="i.link" (click)="close(false)">{{ i.label }}</a>
          } @else if (i.href) {
            <a class="rm__i" role="menuitem" [href]="i.href" target="_blank" rel="noopener" (click)="close(false)">{{ i.label }}<folio-icon name="external" /></a>
          } @else {
            <button class="rm__i" role="menuitem" type="button" [class.rm__i--danger]="i.danger" [disabled]="i.disabled" (click)="pick(i)">{{ i.label }}</button>
          }
        }
      </div>
    }
  `,
  styles: `
    :host { position: relative; display: inline-block; }
    .rm__btn {
      position: relative; display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px;
      padding: 0; border: 0; border-radius: 9px; background: transparent; color: var(--folio-text-title);
      font-size: 18px; cursor: pointer; transition: background var(--folio-duration-small) var(--folio-ease), transform 120ms var(--folio-ease);
    }
    .rm__btn::after { content: ""; position: absolute; inset: -6px; }
    .rm__btn:hover, .rm__btn[aria-expanded="true"] { background: var(--folio-raised); }
    .rm__btn:active { transform: scale(0.94); }
    .rm__btn:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .rm__list {
      position: absolute; z-index: 40; inset-block-start: calc(100% + 6px); inset-inline-end: 0;
      display: grid; min-inline-size: 208px; padding: 6px; text-align: start;
      border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-surface); box-shadow: var(--folio-shadow-float);
      animation: rm-in 140ms var(--folio-ease) both;
    }
    .rm__list--up { inset-block-start: auto; inset-block-end: calc(100% + 6px); }
    @keyframes rm-in { from { opacity: 0; translate: 0 -4px; } to { opacity: 1; translate: 0 0; } }
    .rm__i {
      display: flex; align-items: center; gap: 8px; min-block-size: 40px; padding: 0 12px; border: 0; border-radius: 8px;
      background: none; color: var(--folio-text-title); font: inherit; font-size: 14px; font-weight: 500; text-align: start;
      text-decoration: none; white-space: nowrap; cursor: pointer;
    }
    .rm__i folio-icon { margin-inline-start: auto; font-size: 14px; color: var(--folio-text-faint); }
    .rm__i:hover, .rm__i:focus-visible { background: var(--folio-raised); outline: none; }
    .rm__i:disabled { opacity: 0.45; cursor: not-allowed; background: none; }
    .rm__i--danger { color: var(--folio-error); }
    .rm__rule { display: block; block-size: 1px; margin: 4px 6px; background: var(--folio-border); }
    @media (prefers-reduced-motion: reduce) { .rm__list { animation: none; } }
  `
})
export class RowMenu {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');
  private readonly list = viewChild<ElementRef<HTMLElement>>('list');

  /** What a screen reader says for the button: "Actions for Relay". */
  readonly label = input.required<string>();
  readonly items = input.required<RowMenuItem[]>();

  readonly open = signal(false);
  /** Opens over the button when the screen ends before the menu would. */
  readonly up = signal(false);

  toggle(): void {
    if (this.open()) { this.close(true); return; }
    const r = this.trigger()?.nativeElement.getBoundingClientRect();
    const tall = this.items().length * 40 + 16;
    this.up.set(!!r && r.bottom + tall + 12 > window.innerHeight && r.top > tall + 12);
    this.open.set(true);
    afterNextRender(() => this.focusAt(0), { injector: this.injector });
  }

  pick(i: RowMenuItem): void {
    this.close(true);
    i.run?.();
  }

  close(refocus: boolean): void {
    if (!this.open()) return;
    this.open.set(false);
    if (refocus) this.trigger()?.nativeElement.focus();
  }

  outside(e: MouseEvent): void {
    if (this.open() && !this.host.nativeElement.contains(e.target as Node)) this.close(false);
  }

  escape(): void { this.close(true); }

  key(e: KeyboardEvent): void {
    const all = this.entries();
    const at = all.indexOf(document.activeElement as HTMLElement);
    if (e.key === 'ArrowDown') { e.preventDefault(); this.focusAt((at + 1) % all.length); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); this.focusAt((at - 1 + all.length) % all.length); }
    else if (e.key === 'Home') { e.preventDefault(); this.focusAt(0); }
    else if (e.key === 'End') { e.preventDefault(); this.focusAt(all.length - 1); }
    else if (e.key === 'Tab') { this.close(false); }
  }

  private entries(): HTMLElement[] {
    return Array.from(this.list()?.nativeElement.querySelectorAll<HTMLElement>('.rm__i:not(:disabled)') ?? []);
  }

  private focusAt(i: number): void { this.entries()[i]?.focus(); }
}
