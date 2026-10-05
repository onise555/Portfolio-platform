import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PASSWORD_MIN_LENGTH } from '../account/password-panel';
import { PortfolioApi } from './portfolio-api';

/**
 * Where the reset email lands: `/reset-password?token=…`, exactly the address the email
 * contains. The token comes from the address, never from a field; the email is asked for because
 * the link does not carry it and the API redeems a token only with the address it was sent to.
 *
 * The token works once - spent the moment it succeeds - and expires. Every other session of the
 * account ends with the change. A link that has been used or has run out is told so in one
 * sentence with the remedy: ask for a new one.
 */
@Component({
  selector: 'folio-reset-password',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="gate">
      <form class="gate__form panel" (submit)="$event.preventDefault(); reset()">
        <h1 class="gate__title">A new password</h1>
        @if (!token()) {
          <p class="note note--bad">This address has no reset token in it. Open the link from the email as it is, or ask for a new one.</p>
          <div class="actions"><a class="button" routerLink="/admin/forgot">Ask for a new link</a></div>
        } @else if (done()) {
          <p class="note note--ok" role="status">The password is changed. Sign in with it.</p>
          <div class="actions"><a class="button" routerLink="/admin/login">Sign in</a></div>
        } @else {
          <label class="field"><span class="field__label">Email <em>the address the link was sent to</em></span>
            <input class="input" type="email" required autocomplete="username" [value]="email()" (input)="email.set(asInput($event).value)" /></label>
          <label class="field"><span class="field__label">New password <em>at least {{ min }} characters</em></span>
            <input class="input" type="password" required autocomplete="new-password" [attr.minlength]="min" [value]="password()" (input)="password.set(asInput($event).value)" />
            @if (password() && password().length < min) { <span class="note note--bad">{{ password().length }} of {{ min }} characters.</span> }</label>
          <label class="field"><span class="field__label">Again</span>
            <input class="input" type="password" required autocomplete="new-password" [value]="again()" (input)="again.set(asInput($event).value)" />
            @if (again() && again() !== password()) { <span class="note note--bad">The two passwords differ.</span> }</label>
          @if (problem(); as p) {
            <p class="note note--bad" role="alert">{{ p }}</p>
            @if (expired()) { <div class="actions"><a class="button button--quiet" routerLink="/admin/forgot">Ask for a new link</a></div> }
          }
          <div class="actions"><button class="button" type="submit" [disabled]="!ready() || busy()">{{ busy() ? 'Changing…' : 'Set the password' }}</button></div>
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
export class ResetPassword {
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);

  readonly min = PASSWORD_MIN_LENGTH;
  readonly token = toSignal(this.route.queryParamMap.pipe(map(q => q.get('token') ?? '')), { initialValue: '' });
  readonly email = signal('');
  readonly password = signal('');
  readonly again = signal('');
  readonly busy = signal(false);
  readonly done = signal(false);
  readonly problem = signal<string | null>(null);
  readonly expired = signal(false);

  readonly ready = computed(() => this.email().includes('@') && this.password().length >= this.min && this.password() === this.again());

  async reset(): Promise<void> {
    if (!this.ready()) return;
    this.busy.set(true);
    this.problem.set(null);
    this.expired.set(false);
    try {
      await firstValueFrom(this.api.resetPassword(this.email().trim(), this.token(), this.password()));
      this.done.set(true);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      const spent = p.code !== 'user.password_weak' && p.code !== 'network.unavailable';
      this.expired.set(spent);
      this.problem.set(p.code === 'network.unavailable' ? 'The API could not be reached.'
        : spent ? `${p.detail || p.title || 'The link was not accepted.'} Links work once and expire; ask for a new one.`
        : p.detail || p.title || 'That did not go through.');
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
