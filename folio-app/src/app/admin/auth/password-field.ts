import { ChangeDetectionStrategy, Component, ElementRef, inject, signal } from '@angular/core';

/**
 * A password input with a Show button beside it.
 *
 * The input is the page's own, projected in, so it keeps its form binding, its autocomplete and
 * its validation; this only flips its `type` between password and text. Twelve characters typed
 * blind on a phone keyboard is how a password gets mistyped twice and the account locked, and
 * the confirmation field elsewhere catches a typo only after the fact.
 *
 * ```html
 * <folio-password-field><input class="input" type="password" formControlName="password" /></folio-password-field>
 * ```
 */
@Component({
  selector: 'folio-password-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <ng-content />
    <button class="button button--quiet" type="button" (click)="toggle()" [attr.aria-pressed]="shown()"
            [attr.aria-label]="shown() ? 'Hide the password' : 'Show the password'">{{ shown() ? 'Hide' : 'Show' }}</button>
  `,
  styles: `:host { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: var(--folio-space-2); align-items: center; }`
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
