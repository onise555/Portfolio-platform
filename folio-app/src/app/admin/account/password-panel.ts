import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PasswordField } from '../auth/password-field';
import { sinceWords } from '../shared/ago';
import { AccountAccess } from './account-access';
import { AccountApi } from './account-api';

/**
 * The server's floor (SetPasswordHandler.MinimumLength). Length only, no composition rules: the
 * API's own reasoning is that length beats symbol classes. No route reports it, so it is
 * repeated here; the server still has the last word and says the same thing when it refuses.
 */
export const PASSWORD_MIN_LENGTH = 12;

/**
 * Changing your own password, as the sheet draws it: the current one, the new one, and when it was
 * last changed beside the title ("Changed 3 months ago", from `AccountDto.passwordChangedAt`).
 *
 * The API asks for the current one - a session picked up from an unlocked laptop must not be
 * enough to lock the real owner out - and ends every other session while keeping this one, so
 * the form says that when it is done. There is no second "again" field: both fields can be shown,
 * which catches the typo the second field was there for without asking for the password twice.
 *
 * An account that signs in with a passkey alone has no current password to give, and the API
 * sets a first one without it (`AccountDto.hasPassword`); the form asks for the current one only
 * when there is one.
 */
@Component({
  selector: 'folio-account-password',
  imports: [ReactiveFormsModule, PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate aria-labelledby="password-title">
      <div class="fset__h"><h2 class="fset__t" id="password-title">Password</h2>@if (changed(); as c) { <span class="fset__a">{{ c }}</span> }</div>
      @if (hasPassword()) {
        <label class="field">
          <span class="field__label">Current password</span>
          <folio-password-field><input class="input" type="password" formControlName="current" autocomplete="current-password" required /></folio-password-field>
          @if (errors()['current']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
      } @else {
        <p class="field__help">This account signs in with a passkey and has no password. Setting one adds a second way in.</p>
      }
      <label class="field">
        <span class="field__label">New password <em>{{ min }}+ characters</em></span>
        <folio-password-field><input class="input" type="password" formControlName="next" autocomplete="new-password" [attr.minlength]="min" required /></folio-password-field>
        @if (form.controls.next.touched && form.controls.next.hasError('minlength')) {
          <span class="note note--bad">{{ form.controls.next.value.length }} of {{ min }} characters.</span>
        }
        @if (errors()['next']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
      </label>

      <div class="actions">
        <button class="button button--quiet button--small" type="submit" [disabled]="form.invalid || busy()" [attr.aria-busy]="busy() || null">{{ busy() ? 'Saving…' : hasPassword() ? 'Change the password' : 'Set a password' }}</button>
      </div>
      @if (errors()['form']; as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
      @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }
    </form>
  `
})
export class PasswordPanel {
  private readonly api = inject(AccountApi);
  private readonly access = inject(AccountAccess);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly min = PASSWORD_MIN_LENGTH;
  readonly form = this.fb.group({
    current: ['', Validators.required],
    next: ['', [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH)]]
  });

  readonly busy = signal(false);
  readonly done = signal<string | null>(null);
  readonly errors = signal<Record<string, string>>({});

  /** Whether there is a current password to ask for. Assumed until the account says otherwise. */
  readonly hasPassword = computed(() => this.access.account()?.hasPassword ?? true);

  /** "Changed 3 months ago"; "Not set" for a passkey-only account; nothing when it was set before this was recorded. */
  readonly changed = computed(() => {
    const a = this.access.account();
    if (!a) return null;
    if (!a.hasPassword) return 'Not set';
    return a.passwordChangedAt ? `Changed ${sinceWords(a.passwordChangedAt)}` : null;
  });

  constructor() {
    effect(() => {
      const current = this.form.controls.current;
      current.setValidators(this.hasPassword() ? [Validators.required] : []);
      current.updateValueAndValidity();
    });
  }

  /** Something typed and not saved. */
  dirty(): boolean {
    const v = this.form.getRawValue();
    return !!(v.current || v.next);
  }

  async save(): Promise<void> {
    if (this.form.invalid || this.busy()) return;
    const v = this.form.getRawValue();
    const had = this.hasPassword();
    this.busy.set(true);
    this.done.set(null);
    this.errors.set({});
    try {
      await firstValueFrom(this.api.setPassword({ newPassword: v.next, currentPassword: had ? v.current : null }));
      this.form.reset();
      this.done.set(had ? 'Password changed. Every other session is signed out; this one stays.' : 'Password set. Every other session is signed out; this one stays.');
      this.access.patch({ hasPassword: true, passwordChangedAt: new Date().toISOString() });
    } catch (e) {
      const p = e as ApiProblem;
      const text = p.detail || p.title || 'The password was not changed.';
      // The API answers the same code for a missing and a wrong current password.
      const where = p.code === 'auth.current_password_required' ? 'current' : p.code === 'user.password_weak' ? 'next' : 'form';
      this.errors.set({ [where]: where === 'current' ? 'That is not the current password.' : text });
    } finally {
      this.busy.set(false);
    }
  }
}
