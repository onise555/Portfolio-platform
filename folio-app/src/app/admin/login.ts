import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ApiProblem } from '../core/api/models';
import { PasskeySignIn } from './account/passkey-sign-in';
import { AdminSession } from './admin-session';

/**
 * Sign in. Email, password, and the second-factor code when the account asks for one. The
 * API answers one failure code for every reason so the form cannot be used to enumerate
 * accounts; the form says the same thing back. A forgotten password is one link away.
 */
@Component({
  selector: 'folio-admin-login',
  imports: [ReactiveFormsModule, RouterLink, PasskeySignIn],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="login">
      <form class="login__form panel" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <h1 class="login__title">Sign in</h1>
        <p class="screen__lead">The owner's side of the site.</p>

        <label class="field">
          <span class="field__label">Email</span>
          <input class="input" type="email" formControlName="email" autocomplete="username" required />
        </label>
        <label class="field">
          <span class="field__label">Password</span>
          <input class="input" type="password" formControlName="password" autocomplete="current-password" required />
        </label>
        @if (needsCode()) {
          <label class="field">
            <span class="field__label">Code from your authenticator</span>
            <input class="input" type="text" formControlName="code" inputmode="numeric" autocomplete="one-time-code" />
          </label>
        }

        @if (problem(); as p) {
          <p class="note note--bad" role="alert">{{ message(p) }}</p>
        }

        <div class="actions">
          <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
          <a class="login__forgot" routerLink="/admin/forgot">Forgot the password</a>
        </div>
        <folio-passkey-sign-in (signedIn)="landed()" />
      </form>
    </div>
  `,
  styles: `
    .login { min-block-size: 100svh; display: grid; place-items: center; padding: var(--folio-space-4); }
    .login__form { inline-size: min(100%, 26rem); }
    .login__title { font-size: var(--folio-step-3); }
    .login__forgot { font-size: var(--folio-step--1); color: var(--folio-text-muted); min-block-size: 44px; display: inline-flex; align-items: center; }
  `
})
export class AdminLogin {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
    code: ['']
  });

  readonly busy = signal(false);
  readonly problem = signal<ApiProblem | null>(null);
  readonly needsCode = signal(false);

  async submit(): Promise<void> {
    if (this.form.invalid || this.busy()) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.session.signIn(v.email, v.password, v.code || null);
      await this.landed();
    } catch (e) {
      const p = e as ApiProblem;
      if (p.code?.includes('two_factor') || p.code?.includes('2fa') || p.code?.includes('code')) this.needsCode.set(true);
      this.problem.set(p);
    } finally {
      this.busy.set(false);
    }
  }

  /** Back where the owner was sent from, or the overview. */
  async landed(): Promise<void> {
    const to = this.route.snapshot.queryParamMap.get('to');
    await this.router.navigateByUrl(to && to.startsWith('/admin') ? to : '/admin');
  }

  message(p: ApiProblem): string {
    if (p.code === 'network.unavailable') return 'The API could not be reached.';
    return p.detail || p.title || 'Those details were not accepted.';
  }
}
