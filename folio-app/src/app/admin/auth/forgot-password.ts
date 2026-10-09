import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { passkeysSupported } from '../account/webauthn';
import { AuthApi, TOO_MANY } from './auth-api';
import { AuthFrame, GATE_STYLES } from './auth-frame';

/**
 * Locked out: the address in, a link out by email. The answer is the same whether or not the
 * address has an account - the API answers 204 either way so nobody can use this form to find
 * out who is registered - and the screen does not pretend to know more than the API told it.
 * The link works once and expires; it opens the reset screen at `/reset-password`.
 *
 * The API cannot tell a signed-out visitor whether this server can send email at all, so the
 * form says up front what still works when nothing arrives: a passkey, or a recovery code. The
 * address typed on the sign-in page comes along in `?email=`.
 *
 * Two homes: its own route, in the frame; and `embedded` on the back of the sign-in card, where
 * "Back to sign in" turns the card back round (`backToSignIn`) and `prefill` brings the address
 * the owner had typed on the front.
 */
@Component({
  selector: 'folio-admin-forgot',
  imports: [RouterLink, AuthFrame, NgTemplateOutlet, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <ng-template #gate>
      <form class="gate__form" (submit)="$event.preventDefault(); send()" novalidate>
        <header class="gate__head">
          <h1 class="gate__title">Forgot your password?</h1>
          @if (!sent()) { <p class="gate__lead">Enter the email you sign in with. If it is an owner here, a link arrives within a minute and works for one hour.</p> }
        </header>
        @if (sent()) {
          <p class="gate__done" role="status"><folio-icon name="check" /><span>If {{ email() }} has an account, a link to set a new password is on its way. It works once and expires within the hour.</span></p>
          <p class="gate__hint">Nothing after a few minutes? Look in the spam folder. If this site has no email set up, no message will come: sign in with a passkey or a recovery code instead, or ask an administrator to set a new password for you.</p>
          @if (embedded()) {
            <button class="button gate__submit" type="button" (click)="backToSignIn.emit()">Back to sign in</button>
          } @else {
            <a class="button gate__submit" routerLink="/admin/login">Back to sign in</a>
          }
          <div class="gate__links">
            <button class="gate__link" type="button" (click)="sent.set(false)">Use another address</button>
          </div>
        } @else {
          <div class="field">
            <label class="field__label" for="forgot-email">Email</label>
            <input id="forgot-email" class="input" type="email" required autocomplete="username" [attr.autofocus]="embedded() ? null : ''"
                   [value]="email()" (input)="email.set(asInput($event).value)" [attr.aria-describedby]="problem() ? 'forgot-problem' : null" />
            @if (problem(); as p) { <p class="gate__err" id="forgot-problem" role="alert">{{ p }}</p> }
          </div>
          <button class="button gate__submit" type="submit" [disabled]="busy() || !email().includes('@')" [attr.aria-busy]="busy() || null">
            {{ busy() ? 'Sending…' : 'Send the link' }}@if (!busy()) { <folio-icon name="arrow" /> }
          </button>
          <div class="gate__links">
            @if (embedded()) {
              <button class="gate__link" type="button" (click)="backToSignIn.emit()">← Back to sign in</button>
              @if (passkeys) { <button class="gate__link" type="button" (click)="backToSignIn.emit()">Use a passkey instead</button> }
            } @else {
              <a class="gate__link" routerLink="/admin/login">← Back to sign in</a>
            }
          </div>
          <p class="gate__hint">No email set up on this site? A passkey or a recovery code still gets you in.</p>
        }
      </form>
    </ng-template>

    @if (embedded()) {
      <ng-container *ngTemplateOutlet="gate" />
    } @else {
      <folio-auth-frame><ng-container *ngTemplateOutlet="gate" /></folio-auth-frame>
    }
  `,
  styles: [GATE_STYLES, `.gate__done folio-icon { flex: none; margin-block-start: 2px; color: var(--admin-ok); font-size: 16px; }`]
})
export class ForgotPassword {
  private readonly api = inject(AuthApi);

  /** On the back of the sign-in card rather than in its own frame. */
  readonly embedded = input(false);
  /** The address typed on the sign-in form, when the card is turned over. */
  readonly prefill = input<string | null>(null);
  readonly backToSignIn = output<void>();

  /** On the card's back, the passkey is one turn away: the front has its button. */
  readonly passkeys = passkeysSupported();
  readonly email = signal(inject(ActivatedRoute).snapshot.queryParamMap.get('email') ?? '');
  readonly busy = signal(false);
  readonly sent = signal(false);
  readonly problem = signal<string | null>(null);

  constructor() {
    effect(() => {
      const e = this.prefill();
      if (e) this.email.set(e);
    });
  }

  async send(): Promise<void> {
    if (this.busy() || !this.email().includes('@')) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.api.forgotPassword(this.email().trim()));
      this.sent.set(true);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      // Only the rate limit and the network fail here; the address itself never does.
      this.problem.set(p.status === 429 ? p.detail ?? TOO_MANY
        : p.code === 'network.unavailable' ? 'The server could not be reached. Check the connection and try again.'
        : p.detail || p.title || 'That did not go through. Try again.');
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
