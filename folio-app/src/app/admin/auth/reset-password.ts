import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PASSWORD_MIN_LENGTH } from '../account/password-panel';
import { AuthApi, TOO_MANY } from './auth-api';
import { AuthFrame, GATE_STYLES } from './auth-frame';
import { PasswordField } from './password-field';

/**
 * Where the reset email lands: `/reset-password?token=…`, exactly the address the email
 * contains. The token comes from the address, never from a field; the email is asked for because
 * the link does not carry it and the API redeems a token only with the address it was sent to.
 *
 * The token is read once, when the page opens, and kept; after it has worked the address bar is
 * replaced with one that carries no token, so the spent link is not left in the history for the
 * next person at this computer. Every other session of the account ends with the change.
 *
 * Refusals are told apart by their code, because each has a different remedy: a link that ran
 * out or was used needs a new one, a mistyped address needs the address corrected, a short
 * password needs a longer one - and only the first two offer "Ask for a new link".
 */
@Component({
  selector: 'folio-reset-password',
  imports: [RouterLink, PasswordField, AuthFrame],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <folio-auth-frame>
      <form class="gate__form panel" (submit)="$event.preventDefault(); reset()" novalidate>
        <header class="gate__head">
          <h1 class="gate__title">A new password</h1>
        </header>
        @if (done()) {
          <p class="note note--ok gate__done" role="status">Your password is changed, and every other session has been signed out. Sign in with the new one.</p>
          <a class="button gate__submit" routerLink="/admin/login" [queryParams]="{ email: email().trim() }">Sign in</a>
        } @else if (!token) {
          <p class="note note--bad gate__problem">This address has no reset code in it. Open the link from the email exactly as it is, or ask for a new one.</p>
          <a class="button gate__submit" routerLink="/admin/forgot">Ask for a new link</a>
        } @else {
          <label class="field"><span class="field__label">Email <em>the address the link was sent to</em></span>
            <input class="input" type="email" required autocomplete="username" autofocus [value]="email()" (input)="email.set(asInput($event).value)"
                   [attr.aria-invalid]="errors()['email'] ? true : null" />
            @if (errors()['email']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }</label>
          <label class="field"><span class="field__label">New password <em>at least {{ min }} characters</em></span>
            <folio-password-field><input class="input" type="password" required autocomplete="new-password" [attr.minlength]="min" [value]="password()" (input)="password.set(asInput($event).value)" /></folio-password-field>
            @if (password() && password().length < min) { <span class="field__help">{{ password().length }} of {{ min }} characters.</span> }
            @if (errors()['password']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }</label>
          <label class="field"><span class="field__label">New password, again</span>
            <folio-password-field><input class="input" type="password" required autocomplete="new-password" [value]="again()" (input)="again.set(asInput($event).value)"
                   [attr.aria-invalid]="again() && again() !== password() ? true : null" /></folio-password-field>
            @if (again() && again() !== password()) { <span class="note note--bad">The two passwords differ.</span> }</label>
          @if (errors()['form']; as p) {
            <p class="note note--bad gate__problem" role="alert">{{ p }}</p>
          }
          <button class="button gate__submit" type="submit" [disabled]="!ready() || busy()" [attr.aria-busy]="busy() || null">{{ busy() ? 'Changing…' : 'Set the password' }}</button>
          @if (spent()) {
            <div class="gate__ways"><a class="gate__link" routerLink="/admin/forgot" [queryParams]="{ email: email().trim() }">Ask for a new link</a></div>
          }
        }
      </form>
    </folio-auth-frame>
  `,
  styles: [GATE_STYLES]
})
export class ResetPassword {
  private readonly api = inject(AuthApi);
  private readonly router = inject(Router);

  readonly min = PASSWORD_MIN_LENGTH;
  /** Read once: the address bar loses it after success, and the page must not lose it with it. */
  readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token') ?? '';
  readonly email = signal('');
  readonly password = signal('');
  readonly again = signal('');
  readonly busy = signal(false);
  readonly done = signal(false);
  readonly errors = signal<Record<string, string>>({});
  /** The link itself is the problem: offer a new one. */
  readonly spent = signal(false);

  readonly ready = computed(() => this.email().includes('@') && this.password().length >= this.min && this.password() === this.again());

  async reset(): Promise<void> {
    if (!this.ready() || this.busy()) return;
    this.busy.set(true);
    this.errors.set({});
    this.spent.set(false);
    try {
      await firstValueFrom(this.api.resetPassword(this.email().trim(), this.token, this.password()));
      this.done.set(true);
      this.password.set('');
      this.again.set('');
      await this.router.navigate([], { queryParams: { token: null }, replaceUrl: true });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      switch (p.code) {
        case 'auth.reset_expired':
          this.spent.set(true);
          this.errors.set({ form: 'This link has run out - links last an hour. Ask for a new one.' });
          break;
        case 'auth.reset_not_requested':
          this.spent.set(true);
          this.errors.set({ form: 'There is no reset waiting for this address. The link may have been used already; ask for a new one if you still need it.' });
          break;
        case 'auth.reset_invalid':
          this.spent.set(true);
          this.errors.set({ email: 'This link does not match that address. Check it is the one the email was sent to; if it is, ask for a new link.' });
          break;
        case 'user.password_weak':
          this.errors.set({ password: p.detail || `At least ${this.min} characters.` });
          break;
        default:
          this.errors.set({ form: p.status === 429 ? p.detail ?? TOO_MANY
            : p.code === 'network.unavailable' ? 'The server could not be reached. Check the connection and try again.'
            : p.detail || p.title || 'That did not go through. Try again.' });
      }
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
