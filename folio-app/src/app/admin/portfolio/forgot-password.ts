import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PortfolioApi } from './portfolio-api';

/**
 * Locked out: the address in, a link out by email. The answer is the same whether or not the
 * address has an account - the API answers 204 either way so nobody can use this form to find
 * out who is registered - and the screen does not pretend to know more than the API told it.
 * The link works once and expires; it opens the reset screen at `/reset-password`.
 */
@Component({
  selector: 'folio-admin-forgot',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="gate">
      <form class="gate__form panel" (submit)="$event.preventDefault(); send()">
        <h1 class="gate__title">Forgot the password</h1>
        @if (sent()) {
          <p class="note note--ok" role="status">If {{ email() }} has an account, a link to set a new password is on its way. It works once and expires within the hour.</p>
          <div class="actions"><a class="button button--quiet" routerLink="/admin/login">Back to sign in</a></div>
        } @else {
          <p class="screen__lead">The address you sign in with. A link to set a new password goes there.</p>
          <label class="field"><span class="field__label">Email</span>
            <input class="input" type="email" required autocomplete="username" [value]="email()" (input)="email.set(asInput($event).value)" /></label>
          @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
          <div class="actions">
            <button class="button" type="submit" [disabled]="busy() || !email().includes('@')">{{ busy() ? 'Sending…' : 'Send the link' }}</button>
            <a class="button button--quiet" routerLink="/admin/login">Back to sign in</a>
          </div>
        }
      </form>
    </div>
  `,
  styles: `
    .gate { min-block-size: 100svh; display: grid; place-items: center; padding: var(--folio-space-4); }
    .gate__form { inline-size: min(100%, 26rem); }
    .gate__title { font-size: var(--folio-step-3); }
  `
})
export class ForgotPassword {
  private readonly api = inject(PortfolioApi);

  readonly email = signal('');
  readonly busy = signal(false);
  readonly sent = signal(false);
  readonly problem = signal<string | null>(null);

  async send(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.api.forgotPassword(this.email().trim()));
      this.sent.set(true);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      // Only the rate limit and the network fail here; the address itself never does.
      this.problem.set(p.code === 'network.unavailable' ? 'The API could not be reached.' : p.detail || p.title || 'That did not go through.');
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
