import { ChangeDetectionStrategy, Component, computed, inject, output, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PASSWORD_MIN_LENGTH } from '../account/password-panel';
import { AdminSession } from '../admin-session';
import { AuthApi, TOO_MANY } from './auth-api';
import { GATE_STYLES } from './auth-frame';
import { PasswordField } from './password-field';

/**
 * First-run setup: shown in place of the sign-in form while the instance has no account at all
 * (`GET /auth/setup` answers open). The first account becomes the administrator whatever role
 * is asked for, so the form asks only for a name, an address and a password; it then signs in
 * with them and goes to the admin, which offers to make the first portfolio. If somebody else
 * finished setup first, the server refuses and the form hands back to the sign-in form.
 */
@Component({
  selector: 'folio-admin-first-run',
  imports: [PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <form class="gate__form" (submit)="$event.preventDefault(); create()" novalidate>
      <header class="gate__head">
        <h1 class="gate__title">Set up this site</h1>
        <p class="gate__lead">There is no account yet. The first one runs the site.</p>
      </header>
      <div class="field">
        <label class="field__label" for="setup-name">Your name <em>as the admin addresses you</em></label>
        <input id="setup-name" class="input" type="text" required autocomplete="name" maxlength="80" autofocus [value]="name()" (input)="name.set(asInput($event).value)" />
      </div>
      <div class="field">
        <label class="field__label" for="setup-email">Email <em>you sign in with it</em></label>
        <input id="setup-email" class="input" type="email" required autocomplete="username" [value]="email()" (input)="email.set(asInput($event).value)" />
      </div>
      <div class="field">
        <label class="field__label" for="setup-password">Password <em>at least {{ min }} characters</em></label>
        <folio-password-field><input id="setup-password" class="input" type="password" required autocomplete="new-password" [attr.minlength]="min" [value]="password()" (input)="password.set(asInput($event).value)" /></folio-password-field>
        @if (password() && password().length < min) { <p class="gate__hint">{{ password().length }} of {{ min }} characters.</p> }
      </div>
      <div class="field">
        <label class="field__label" for="setup-again">Password, again</label>
        <input id="setup-again" class="input" type="password" required autocomplete="new-password" [value]="again()" (input)="again.set(asInput($event).value)"
               [attr.aria-invalid]="again() && again() !== password() ? true : null" />
        @if (again() && again() !== password()) { <p class="gate__err">The two passwords differ.</p> }
      </div>
      @if (problem(); as p) { <p class="gate__err" role="alert">{{ p }}</p> }
      <button class="button gate__submit" type="submit" [disabled]="!ready() || busy()" [attr.aria-busy]="busy() || null">{{ busy() ? 'Setting up…' : 'Create the account' }}</button>
    </form>
  `,
  styles: [GATE_STYLES]
})
export class FirstRun {
  private readonly api = inject(AuthApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  /** Somebody finished setup first: the sign-in form takes over. */
  readonly closed = output<void>();

  readonly min = PASSWORD_MIN_LENGTH;
  readonly name = signal('');
  readonly email = signal('');
  readonly password = signal('');
  readonly again = signal('');
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  readonly ready = computed(() => !!this.name().trim() && /^\S+@\S+\.\S+$/.test(this.email().trim())
    && this.password().length >= this.min && this.again() === this.password());

  async create(): Promise<void> {
    if (!this.ready() || this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    const email = this.email().trim();
    try {
      await firstValueFrom(this.api.registerFirst({ email, displayName: this.name().trim(), password: this.password() }));
    } catch (e) {
      const p = e as ApiProblem;
      if (p.status === 401 || p.status === 403) {
        this.closed.emit();
        return;
      }
      this.problem.set(p.status === 429 ? p.detail ?? TOO_MANY : p.detail || p.title || 'The account was not created. Try again.');
      this.busy.set(false);
      return;
    }
    try {
      await this.session.signIn(email, this.password(), null, false);
      await this.router.navigateByUrl('/admin');
    } catch {
      this.closed.emit();
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
