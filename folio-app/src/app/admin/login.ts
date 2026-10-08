import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiProblem } from '../core/api/models';
import { PasskeySignIn } from './account/passkey-sign-in';
import { AdminSession } from './admin-session';
import { firstValueFrom } from 'rxjs';
import { AuthApi, TOO_MANY } from './auth/auth-api';
import { FirstRun } from './auth/first-run';
import { AuthFrame, GATE_STYLES } from './auth/auth-frame';
import { ForgotPassword } from './auth/forgot-password';
import { PasswordField } from './auth/password-field';

/** The second step's code: six digits from the app, or a recovery code ("xxxxx-xxxxx", spaces and case forgiven). */
const CODE = /^\d{6}$/;
const RECOVERY = /^[a-z0-9]{5}[\s-]?[a-z0-9]{5}$/i;

/**
 * Sign in. Email and password, then - only when the account asks for it - the code from the
 * authenticator app, as a step of its own rather than an error. The API answers one failure code
 * for a wrong address, a wrong password and a locked account alike, so the form cannot be used to
 * enumerate accounts or to learn that guessing is working; the form says the same thing back,
 * and after a second miss adds what a person who is not guessing needs: that a lock exists, and
 * the way to reset.
 *
 * Arriving signed in goes straight on. Arriving with `reason=expired` (the interceptor sends the
 * owner here when a session ends mid-work) says so, and signing in returns to `?to=`.
 */
@Component({
  selector: 'folio-admin-login',
  imports: [ReactiveFormsModule, PasskeySignIn, PasswordField, AuthFrame, ForgotPassword, FirstRun],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <folio-auth-frame [flipped]="forgot()">
      @if (setup()) {
        <folio-admin-first-run (closed)="setup.set(false)" />
      } @else {
      <form class="gate__form panel" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <header class="gate__head">
          <h1 class="gate__title">Sign in</h1>
          @if (expired) {
            <p class="note" role="status">Your session ended. Sign in again to carry on where you were.</p>
          } @else if (everywhere) {
            <p class="note" role="status">You are signed out on every browser, this one included.</p>
          } @else {
            <p class="screen__lead">The owner's side of the site.</p>
          }
        </header>

        <label class="field">
          <span class="field__label">Email</span>
          <input class="input" type="email" formControlName="email" autocomplete="username webauthn" autofocus required />
        </label>
        <label class="field">
          <span class="field__label">Password</span>
          <folio-password-field><input class="input" type="password" formControlName="password" autocomplete="current-password" required /></folio-password-field>
        </label>
        @if (needsCode()) {
          @if (recovery()) {
            <label class="field">
              <span class="field__label">A recovery code</span>
              <input #codeInput class="input input--mono login__code login__code--recovery" type="text" formControlName="code" autocomplete="off"
                     autocapitalize="off" spellcheck="false" maxlength="13" />
              <span class="field__help">One of the ten you kept, such as abcde-fghjk. Each works once.</span>
            </label>
          } @else {
            <label class="field">
              <span class="field__label">Code from your authenticator app</span>
              <input #codeInput class="input input--mono login__code" type="text" formControlName="code" inputmode="numeric" pattern="[0-9]*"
                     autocomplete="one-time-code" maxlength="6" (input)="digitsOnly()" />
              <span class="field__help">Open the app and type the six digits it shows for this site now.</span>
            </label>
          }
          <div class="gate__ways"><button type="button" class="gate__link gate__link--button" (click)="useRecovery(!recovery())">{{ recovery() ? 'Use the code from the app' : 'Lost the phone? Use a recovery code' }}</button></div>
        }
        <label class="check login__keep">
          <input type="checkbox" formControlName="remember" />
          <span>Keep me signed in <span class="note">on a computer only you use</span></span>
        </label>

        @if (problem(); as p) {
          <p class="note note--bad login__problem" role="alert">{{ p }}
            @if (misses() >= 2) {
              After several wrong tries an account is locked for a while, even to the right password.
              Not sure of it? <button type="button" class="login__reset" (click)="forgot.set(true)">Reset it</button>.
            }
          </p>
        }

        <button class="button gate__submit" type="submit" [disabled]="form.invalid || busy()" [attr.aria-busy]="busy() || null">{{ busy() ? 'Signing in…' : needsCode() ? 'Continue' : 'Sign in' }}</button>
        <folio-passkey-sign-in [conditional]="true" (signedIn)="landed()" />
        <div class="gate__ways">
          <button type="button" class="gate__link gate__link--button" (click)="forgot.set(true)">Forgot your password?</button>
        </div>
      </form>

      }

      <!-- The back of the card: the forgotten-password form, turned round by the link above. -->
      <folio-admin-forgot back [embedded]="true" [prefill]="form.controls.email.value || null" (backToSignIn)="forgot.set(false)" />
    </folio-auth-frame>
  `,
  styles: [GATE_STYLES, `
    .login__code { max-inline-size: 10rem; letter-spacing: 0.2em; font-size: 1.0625rem; }
    .login__code--recovery { max-inline-size: 14rem; letter-spacing: 0.08em; }
    .check.login__keep { align-items: flex-start; padding-block: 12px; min-block-size: 0; }
    .check.login__keep .note { display: block; font-size: 0.8125rem; color: var(--folio-text-faint); }
    .login__problem { padding: 10px 14px; border-radius: var(--folio-radius-control, 10px); background: var(--admin-danger-soft); }
    .login__reset { padding: 0; border: 0; background: none; font: inherit; color: inherit; font-weight: 600; text-decoration: underline; text-underline-offset: 2px; cursor: pointer; }
  `]
})
export class AdminLogin {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly injector = inject(Injector);
  private readonly auth = inject(AuthApi);

  private readonly codeInput = viewChild<ElementRef<HTMLInputElement>>('codeInput');

  readonly expired = this.route.snapshot.queryParamMap.get('reason') === 'expired';
  readonly everywhere = this.route.snapshot.queryParamMap.get('reason') === 'everywhere';
  /** The instance has no account yet: first-run setup is shown in place of this form. */
  readonly setup = signal(false);
  /** The code step takes a recovery code instead of the app's six digits. */
  readonly recovery = signal(false);

  readonly form = this.fb.group({
    email: [this.route.snapshot.queryParamMap.get('email') ?? '', [Validators.required, Validators.email]],
    password: ['', Validators.required],
    code: [''],
    remember: [false]
  });

  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  readonly needsCode = signal(false);
  /** The card turned over to the forgotten-password form. */
  readonly forgot = signal(false);
  /** Wrong email-or-password answers in a row; the lock hint shows from the second. */
  readonly misses = signal(0);

  constructor() {
    // Somebody already signed in has nothing to do here.
    void this.session.ensure().then(signedIn => {
      if (signedIn) { void this.landed(); return; }
      firstValueFrom(this.auth.setupState()).then(s => this.setup.set(s.open), () => { /* sign-in stands */ });
    });

    // A code belongs to one account: a different address starts the form over.
    this.form.controls.email.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      if (!this.needsCode()) return;
      this.askForCode(false);
      this.problem.set(null);
    });
  }

  async submit(): Promise<void> {
    if (this.form.invalid || this.busy()) return;
    const v = this.form.getRawValue();
    if (this.needsCode() && !(this.recovery() ? RECOVERY : CODE).test(v.code.trim())) {
      this.problem.set(this.recovery() ? 'A recovery code is ten letters and digits, such as abcde-fghjk.' : 'The code is six digits.');
      return;
    }
    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.session.signIn(v.email.trim(), v.password, this.needsCode() ? v.code.trim() : null, v.remember);
      await this.landed();
    } catch (e) {
      this.refused(e as ApiProblem);
    } finally {
      this.busy.set(false);
    }
  }

  /** Back where the owner was sent from, or the overview. */
  async landed(): Promise<void> {
    const to = this.route.snapshot.queryParamMap.get('to');
    const safe = to && to.startsWith('/admin') && !to.startsWith('/admin/login') ? to : '/admin';
    await this.router.navigateByUrl(safe);
  }

  digitsOnly(): void {
    const c = this.form.controls.code;
    const digits = c.value.replace(/\D/g, '').slice(0, 6);
    if (digits !== c.value) c.setValue(digits);
  }

  private refused(p: ApiProblem): void {
    switch (p.code) {
      case 'auth.two_factor_required':
        // Not a failure: the password was right and the account has a second step.
        this.askForCode(true);
        return;
      case 'auth.two_factor_invalid':
        this.askForCode(true);
        this.problem.set(this.recovery()
          ? 'That recovery code is not right, or it has been used already.'
          : 'That code is not right, or it has expired. Type the newest one the app shows.');
        return;
      case 'auth.invalid_credentials':
        this.misses.update(n => n + 1);
        this.problem.set('That email and password do not match.');
        return;
    }
    this.problem.set(p.status === 429 ? p.detail ?? TOO_MANY
      : p.code === 'network.unavailable' ? 'The server could not be reached. Check the connection and try again.'
      : p.detail || p.title || 'That did not go through. Try again.');
  }

  /** Switches the code step between the app's six digits and a recovery code. */
  useRecovery(on: boolean): void {
    this.recovery.set(on);
    this.problem.set(null);
    this.askForCode(true);
  }

  /** Shows the code step, empty, with the cursor in it; or takes it away. */
  private askForCode(on: boolean): void {
    if (!on) this.recovery.set(false);
    this.form.controls.code.setValue('');
    this.form.controls.code.setValidators(on ? [Validators.required, Validators.pattern(this.recovery() ? RECOVERY : CODE)] : []);
    this.form.controls.code.updateValueAndValidity();
    this.needsCode.set(on);
    if (on) afterNextRender(() => this.codeInput()?.nativeElement.focus(), { injector: this.injector });
  }
}
