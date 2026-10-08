import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AuthApi, TOO_MANY } from './auth-api';
import { AuthFrame, GATE_STYLES } from './auth-frame';

/**
 * Locked out: the address in, a link out by email. The answer is the same whether or not the
 * address has an account - the API answers 204 either way so nobody can use this form to find
 * out who is registered - and the screen does not pretend to know more than the API told it.
 * The link works once and expires; it opens the reset screen at `/reset-password`.
 *
 * The API cannot tell a signed-out visitor whether this server can send email at all, so the
 * sent message says what to do when nothing arrives: a passkey still works, and an administrator
 * can set a password. The address typed on the sign-in page comes along in `?email=`.
 *
 * Two homes: its own route, in the frame; and `embedded` on the back of the sign-in card, where
 * "Back to sign in" turns the card back round (`backToSignIn`) and `prefill` brings the address
 * the owner had typed on the front.
 */
@Component({
  selector: 'folio-admin-forgot',
  imports: [RouterLink, AuthFrame, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <ng-template #gate>
      <form class="gate__form panel" (submit)="$event.preventDefault(); send()" novalidate>
        <header class="gate__head">
          <h1 class="gate__title">Forgot your password?</h1>
          @if (!sent()) { <p class="screen__lead">The address you sign in with. A link to set a new password goes there.</p> }
        </header>
        @if (sent()) {
          <p class="note note--ok gate__done" role="status">If {{ email() }} has an account, a link to set a new password is on its way. It works once and expires within the hour.</p>
          <p class="field__help">Nothing after a few minutes? Look in the spam folder. If this site has no email set up, no message will come: sign in with a passkey instead, or ask an administrator to set a new password for you.</p>
          @if (embedded()) {
            <button class="button gate__submit" type="button" (click)="backToSignIn.emit()">Back to sign in</button>
          } @else {
            <a class="button gate__submit" routerLink="/admin/login">Back to sign in</a>
          }
          <div class="gate__ways">
            <button class="gate__link gate__link--button" type="button" (click)="sent.set(false)">Use another address</button>
          </div>
        } @else {
          <label class="field"><span class="field__label">Email</span>
            <input class="input" type="email" required autocomplete="username" [attr.autofocus]="embedded() ? null : ''" [value]="email()" (input)="email.set(asInput($event).value)" /></label>
          @if (problem(); as p) { <p class="note note--bad gate__problem" role="alert">{{ p }}</p> }
          <button class="button gate__submit" type="submit" [disabled]="busy() || !email().includes('@')" [attr.aria-busy]="busy() || null">{{ busy() ? 'Sending…' : 'Send the link' }}</button>
          <div class="gate__ways">
            @if (embedded()) {
              <button class="gate__link gate__link--button" type="button" (click)="backToSignIn.emit()">Back to sign in</button>
            } @else {
              <a class="gate__link" routerLink="/admin/login">Back to sign in</a>
            }
          </div>
        }
      </form>
    </ng-template>

    @if (embedded()) {
      <ng-container *ngTemplateOutlet="gate" />
    } @else {
      <folio-auth-frame><ng-container *ngTemplateOutlet="gate" /></folio-auth-frame>
    }
  `,
  styles: [GATE_STYLES]
})
export class ForgotPassword {
  private readonly api = inject(AuthApi);

  /** On the back of the sign-in card rather than in its own frame. */
  readonly embedded = input(false);
  /** The address typed on the sign-in form, when the card is turned over. */
  readonly prefill = input<string | null>(null);
  readonly backToSignIn = output<void>();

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
