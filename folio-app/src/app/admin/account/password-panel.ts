import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AccountApi } from './account-api';

/**
 * The server's floor (SetPasswordHandler.MinimumLength). Length only, no composition rules: the
 * API's own reasoning is that length beats symbol classes. No route reports it, so it is
 * repeated here; the server still has the last word and says the same thing when it refuses.
 */
export const PASSWORD_MIN_LENGTH = 12;

/**
 * Changing your own password. The API asks for the current one - a session picked up from an
 * unlocked laptop must not be enough to lock the real owner out - and ends every other session
 * while keeping this one, so the form says that before and after. The confirmation field never
 * leaves the browser; it exists only to catch a typo in a value nobody can see.
 *
 * An account that signs in with a passkey alone has no current password to give, and the API
 * sets a first one without it (`AccountDto.hasPassword`). The form asked for one regardless, so
 * such an account could never add a password; it now asks only when there is one.
 */
@Component({
  selector: 'folio-account-password',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate>
      <h2 class="panel__title">Password</h2>
      @if (hasPassword()) {
        <p class="field__help">At least {{ min }} characters. Length is the only rule. Changing it signs out every other session; this one stays signed in.</p>
        <label class="field">
          <span class="field__label">Current password</span>
          <input class="input" type="password" formControlName="current" autocomplete="current-password" required />
          @if (errors()['current']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
      } @else {
        <p class="field__help">This account signs in with a passkey and has no password. Setting one adds a second way in; at least {{ min }} characters.</p>
      }
      <div class="row row--2">
        <label class="field">
          <span class="field__label">New password</span>
          <input class="input" type="password" formControlName="next" autocomplete="new-password" [attr.minlength]="min" required />
          @if (form.controls.next.touched && form.controls.next.hasError('minlength')) {
            <span class="note note--bad">{{ form.controls.next.value.length }} of {{ min }} characters.</span>
          }
          @if (errors()['next']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
        <label class="field">
          <span class="field__label">New password, again</span>
          <input class="input" type="password" formControlName="confirm" autocomplete="new-password" required />
          @if (form.controls.confirm.touched && form.hasError('mismatch')) {
            <span class="note note--bad">The two new passwords differ.</span>
          }
        </label>
      </div>

      @if (errors()['form']; as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
      @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }

      <div class="actions">
        <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Saving…' : hasPassword() ? 'Change password' : 'Set a password' }}</button>
      </div>
    </form>
  `
})
export class PasswordPanel {
  private readonly api = inject(AccountApi);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly min = PASSWORD_MIN_LENGTH;
  readonly form = this.fb.group(
    {
      current: ['', Validators.required],
      next: ['', [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH)]],
      confirm: ['', Validators.required]
    },
    { validators: (g: AbstractControl): ValidationErrors | null => (g.get('next')?.value === g.get('confirm')?.value ? null : { mismatch: true }) }
  );

  readonly busy = signal(false);
  readonly done = signal<string | null>(null);
  readonly errors = signal<Record<string, string>>({});

  /** Whether there is a current password to ask for. Assumed until the account read says otherwise. */
  private readonly known = signal<boolean | null>(null);
  readonly hasPassword = computed(() => this.known() ?? true);

  constructor() {
    void firstValueFrom(this.api.me()).then(a => this.learn(a.hasPassword), () => { /* the form asks, as it always did */ });
  }

  private learn(has: boolean): void {
    this.known.set(has);
    const current = this.form.controls.current;
    current.setValidators(has ? [Validators.required] : []);
    current.updateValueAndValidity();
  }

  async save(): Promise<void> {
    if (this.form.invalid || this.busy()) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.done.set(null);
    this.errors.set({});
    try {
      await firstValueFrom(this.api.setPassword({ newPassword: v.next, currentPassword: this.hasPassword() ? v.current : null }));
      this.form.reset();
      this.done.set(this.hasPassword() ? 'Password changed. Other sessions are signed out.' : 'Password set. Other sessions are signed out.');
      this.learn(true);
    } catch (e) {
      const p = e as ApiProblem;
      const text = p.detail || p.title || 'The password was not changed.';
      // The API answers the same code for a missing and a wrong current password.
      const where = p.code === 'auth.current_password_required' ? 'current' : p.code === 'user.password_weak' ? 'next' : 'form';
      this.errors.set({ [where]: text });
    } finally {
      this.busy.set(false);
    }
  }
}
