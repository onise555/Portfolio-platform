import { ChangeDetectionStrategy, Component, ElementRef, inject, signal } from '@angular/core';
import { Icon } from 'design';

/**
 * A password input with the eye inside it (the sheet's .inp--wrap): a 36px button at the field's
 * right edge that shows the password and hides it again.
 *
 * The input is the page's own, projected in, so it keeps its form binding, its autocomplete and
 * its validation; this only flips its `type` between password and text and keeps room for the
 * button at its end. Twelve characters typed blind on a phone keyboard is how a password gets
 * mistyped twice and the account locked, and the confirmation field elsewhere catches a typo
 * only after the fact.
 *
 * ```html
 * <folio-password-field><input class="input" type="password" formControlName="password" /></folio-password-field>
 * ```
 */
@Component({
  selector: 'folio-password-field',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <ng-content />
    <button class="reveal" type="button" (click)="toggle()" [attr.aria-pressed]="shown()"
            [attr.aria-label]="shown() ? 'Hide the password' : 'Show the password'"><folio-icon [name]="shown() ? 'eye-off' : 'eye'" /></button>
  `,
  styles: `
    :host { position: relative; display: block; min-inline-size: 0; }
    :host ::ng-deep input { padding-inline-end: 48px; }
    /* Drawn at 36 inside the 44px field, pressed at 44 - to the field's own edges. */
    .reveal::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    .reveal {
      position: absolute; inset-block-start: 4px; inset-inline-end: 4px;
      display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px;
      padding: 0; border: 0; border-radius: 9px; background: transparent; color: var(--folio-text-muted);
      font-size: 18px; cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .reveal:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .reveal:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 0; }
  `
})
export class PasswordField {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly shown = signal(false);

  toggle(): void {
    this.show(!this.shown());
  }

  /** For a page that fills the field itself - a generated password is meant to be read. */
  show(on: boolean): void {
    const input = this.host.nativeElement.querySelector('input');
    if (!input) return;
    input.type = on ? 'text' : 'password';
    this.shown.set(on);
  }
}
