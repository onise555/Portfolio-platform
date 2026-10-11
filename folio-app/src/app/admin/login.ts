import { ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { PasskeySignIn } from './account/passkey-sign-in';
import { passkeysSupported } from './account/webauthn';
import { AdminSession } from './admin-session';
import { AuthApi, TOO_MANY } from './auth/auth-api';
import { AuthFrame, GATE_STYLES } from './auth/auth-frame';
import { FirstRun } from './auth/first-run';
import { ForgotPassword } from './auth/forgot-password';
import { PasswordField } from './auth/password-field';

/** The second step's code: six digits from the app, or a recovery code ("xxxxx-xxxxx", spaces and case forgiven). */
const CODE = /^\d{6}$/;
const RECOVERY = /^[a-z0-9]{5}[\s-]?[a-z0-9]{5}$/i;

/**
 * Sign in, as the sheet draws it (v13, section 10): email and password, then - only when the
 * account asks for it - a step of its own for the code from the authenticator app (six boxes),
 * or one of the recovery codes in its place. The API answers one failure code for a wrong
 * address, a wrong password and a locked account alike, so the form cannot be used to enumerate
 * accounts or to learn that guessing is working; the form says the same thing back, under the
 * password, and after a second miss adds what a person who is not guessing needs: that a lock
 * exists, and the way to reset.
 *
 * A passkey is the other way in: a button under "or" (a word in the row of links on a phone),
 * and the browser's own offer in the email field's autofill. Arriving signed in goes straight
 * on. Arriving with `reason=expired` (the interceptor sends the owner here when a session ends
 * mid-work) says so, and signing in returns to `?to=`. While the instance has no account at all,
 * first-run setup stands in place of this form.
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
        <form class="gate__form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          @if (!needsCode()) {
            <header class="gate__head">
              <h1 class="gate__title">Sign in</h1>
              @if (expired) {
                <p class="gate__lead gate__lead--note" role="status">Your session ended. Sign in again to carry on where you were.</p>
              } @else if (everywhere) {
                <p class="gate__lead gate__lead--note" role="status">You are signed out on every browser, this one included.</p>
              } @else {
                <p class="gate__lead">The owner's side of Folio.</p>
              }
            </header>

            <label class="field">
              <span class="field__label">Email</span>
              <!-- A refusal marks the password alone, as the sheet's error frame does: the sentence
                   under it says the pair did not match, and the email is usually the right one. -->
              <input class="input" type="email" formControlName="email" autocomplete="username webauthn" autofocus required />
            </label>
            <div class="field" [class.gate__shake]="shaking()">
              <label class="field__label" for="login-password">Password</label>
              <folio-password-field><input id="login-password" class="input" type="password" formControlName="password" autocomplete="current-password" required
                     [attr.aria-invalid]="refused() ? true : null" [attr.aria-describedby]="problem() ? 'login-problem' : null" /></folio-password-field>
              @if (problem(); as p) {
                <p class="gate__err" id="login-problem" role="alert">{{ p }}
                  @if (misses() >= 2) { Several wrong tries lock an account for a while, even to the right password. <button type="button" (click)="forgot.set(true)">Reset it</button>. }
                </p>
              }
            </div>
            <label class="check gate__keep"><input type="checkbox" formControlName="remember" /><span>Remember me on this device</span></label>
          } @else {
            <header class="gate__head">
              <h1 class="gate__title">{{ recovery() ? 'Use a recovery code' : 'Enter the code' }}</h1>
              <p class="gate__lead">{{ recovery()
                ? 'One of the ten you saved when two-factor went on. Each works once; the app’s code is still the faster way.'
                : 'From your authenticator app. A recovery code works too.' }}</p>
            </header>
            @if (recovery()) {
              <div class="field" [class.gate__shake]="shaking()">
                <label class="field__label" for="login-recovery">Recovery code</label>
                <input #codeInput id="login-recovery" class="input input--mono login__recovery" type="text" formControlName="code" autocomplete="off"
                       autocapitalize="off" spellcheck="false" maxlength="13" placeholder="abcde-fghjk"
                       [attr.aria-invalid]="problem() ? true : null" [attr.aria-describedby]="problem() ? 'login-problem' : null" />
                @if (problem(); as p) { <p class="gate__err" id="login-problem" role="alert">{{ p }}</p> }
              </div>
            } @else {
              <div class="field" [class.gate__shake]="shaking()">
                <div class="otp" (click)="focusCode()">
                  @for (i of six; track i) {
                    <span class="otp__box" [class.otp__box--on]="codeFocused() && i === cursorAt()" aria-hidden="true">{{ digits()[i] || '' }}</span>
                  }
                  <input #codeInput class="otp__input" type="text" formControlName="code" inputmode="numeric" pattern="[0-9]*"
                         autocomplete="one-time-code" maxlength="6" aria-label="The six digits from your authenticator app"
                         (input)="digitsOnly()" (focus)="codeFocused.set(true)" (blur)="codeFocused.set(false)"
                         [attr.aria-invalid]="problem() ? true : null" [attr.aria-describedby]="problem() ? 'login-problem' : null" />
                </div>
                @if (problem(); as p) { <p class="gate__err" id="login-problem" role="alert">{{ p }}</p> }
              </div>
            }
          }

          <button class="button gate__submit" type="submit" [disabled]="form.invalid || busy()" [attr.aria-busy]="busy() || null">{{ busy() ? 'Signing in…' : needsCode() ? 'Continue' : 'Sign in' }}</button>

          @if (!needsCode()) {
            <div class="gate__links">
              <button type="button" class="gate__link" (click)="forgot.set(true)">Forgot your password?</button>
              @if (passkeys) { <span class="login__phone"><folio-passkey-sign-in look="link" (signedIn)="landed()" (failed)="passkeyProblem.set($event)" /></span> }
            </div>
            @if (passkeys) {
              <div class="login__wide">
                <p class="gate__or" aria-hidden="true">or</p>
                <folio-passkey-sign-in [conditional]="true" (signedIn)="landed()" (failed)="passkeyProblem.set($event)" />
              </div>
            }
            @if (passkeyProblem(); as p) { <p class="gate__err" role="alert">{{ p }}</p> }
          } @else {
            <div class="gate__links">
              @if (recovery()) {
                <button type="button" class="gate__link" (click)="useRecovery(false)">← Back to the code</button>
                <button type="button" class="gate__link" (click)="startOver()">Sign in another way</button>
              } @else {
                <button type="button" class="gate__link" (click)="useRecovery(true)">Use a recovery code</button>
                <button type="button" class="gate__link" (click)="startOver()">Back</button>
              }
            </div>
          }
        </form>
      }

      <!-- The back of the card: the forgotten-password form, turned round by the link above. -->
      <folio-admin-forgot back [embedded]="true" [prefill]="form.controls.email.value || null" (backToSignIn)="forgot.set(false)" />
    </folio-auth-frame>
  `,
  styles: [GATE_STYLES, `
    .login__wide { display: grid; gap: 22px; }
    .login__phone { display: none; }
    @media (max-width: 599.98px) { .login__wide { display: none; } .login__phone { display: contents; } }
    .login__recovery { letter-spacing: 0.08em; }

    /* The code: six boxes drawn behind one real input, so a pasted code, the phone's offer of
       the code it received and a screen reader all meet one ordinary field. */
    .otp { position: relative; display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 8px; cursor: text; }
    .otp__box {
      display: grid; place-items: center; block-size: 56px;
      border: 1px solid var(--folio-edge); border-radius: 10px; background: var(--folio-bg);
      font-family: var(--folio-font-mono); font-size: 22px; font-weight: 500; color: var(--folio-text-title);
      transition: border-color var(--folio-duration-small) var(--folio-ease), box-shadow var(--folio-duration-small) var(--folio-ease);
    }
    .otp__box--on { border-color: var(--folio-accent); box-shadow: var(--admin-halo); }
    .otp__input {
      position: absolute; inset: 0; inline-size: 100%; block-size: 100%; padding: 0; border: 0; margin: 0;
      background: transparent; color: transparent; caret-color: transparent; font-size: 16px; letter-spacing: 0; outline: none;
    }
    .otp__input::selection { background: transparent; }
    .otp:has(.otp__input[aria-invalid="true"]) .otp__box { border-color: var(--admin-danger); }
    .otp:has(.otp__input:focus-visible) { outline: 2px solid transparent; }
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

  readonly passkeys = passkeysSupported();
  readonly six = [0, 1, 2, 3, 4, 5];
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
  readonly passkeyProblem = signal<string | null>(null);
  /** The password was refused: both fields carry the error edge until they change. */
  readonly refused = signal(false);
  /** One shake per refusal: on, then off once the animation has run. */
  readonly shaking = signal(false);
  readonly needsCode = signal(false);
  readonly codeFocused = signal(false);
  /** The card turned over to the forgotten-password form. */
  readonly forgot = signal(false);
  /** Wrong email-or-password answers in a row; the lock hint shows from the second. */
  readonly misses = signal(0);

  private readonly code = toSignal(this.form.controls.code.valueChanges, { initialValue: '' });
  readonly digits = computed(() => (this.code() ?? '').split(''));
  /** The box the next digit goes into; the last one once all six are in. */
  readonly cursorAt = computed(() => Math.min(this.digits().length, 5));

  constructor() {
    // Somebody already signed in has nothing to do here.
    void this.session.ensure().then(signedIn => {
      if (signedIn) { void this.landed(); return; }
      firstValueFrom(this.auth.setupState()).then(s => this.setup.set(s.open), () => { /* sign-in stands */ });
    });

    // A code belongs to one account: a different address starts the form over.
    this.form.controls.email.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.refused.set(false);
      if (!this.needsCode()) return;
      this.askForCode(false);
      this.problem.set(null);
    });
    this.form.controls.password.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.refused.set(false));
  }

  async submit(): Promise<void> {
    if (this.form.invalid || this.busy()) return;
    const v = this.form.getRawValue();
    if (this.needsCode() && !(this.recovery() ? RECOVERY : CODE).test(v.code.trim())) {
      this.fail(this.recovery() ? 'A recovery code is ten letters and digits, such as abcde-fghjk.' : 'The code is six digits.');
      return;
    }
    this.busy.set(true);
    this.problem.set(null);
    this.passkeyProblem.set(null);
    try {
      await this.session.signIn(v.email.trim(), v.password, this.needsCode() ? v.code.trim() : null, v.remember);
      await this.landed();
    } catch (e) {
      this.refusedWith(e as ApiProblem);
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
    if (this.problem()) this.problem.set(null);
  }

  focusCode(): void { this.codeInput()?.nativeElement.focus(); }

  /** Switches the code step between the app's six digits and a recovery code. */
  useRecovery(on: boolean): void {
    this.recovery.set(on);
    this.problem.set(null);
    this.askForCode(true);
  }

  /** Leaves the code step for the first one: another account, or a passkey. */
  startOver(): void {
    this.problem.set(null);
    this.askForCode(false);
  }

  private refusedWith(p: ApiProblem): void {
    switch (p.code) {
      case 'auth.two_factor_required':
        // Not a failure: the password was right and the account has a second step.
        this.askForCode(true);
        return;
      case 'auth.two_factor_invalid':
        this.askForCode(true);
        this.fail(this.recovery()
          ? 'That recovery code is not right, or it has been used already.'
          : 'That code is not right, or it has expired. Type the newest one the app shows.');
        return;
      case 'auth.invalid_credentials':
        this.misses.update(n => n + 1);
        this.refused.set(true);
        this.fail('That email and password do not match.');
        return;
      case 'user.suspended':
        // Said only once the password (or the passkey) was right: a new password would not help.
        this.fail('This account is suspended. Ask the administrator of this site to let it back in.');
        return;
    }
    this.fail(p.status === 429 ? p.detail ?? TOO_MANY
      : p.code === 'network.unavailable' ? 'The server could not be reached. Check the connection and try again.'
      : p.detail || p.title || 'That did not go through. Try again.');
  }

  /** The sentence under the field, and the field shakes once. */
  private fail(text: string): void {
    this.problem.set(text);
    this.shaking.set(false);
    afterNextRender(() => {
      this.shaking.set(true);
      setTimeout(() => this.shaking.set(false), 400);
    }, { injector: this.injector });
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
