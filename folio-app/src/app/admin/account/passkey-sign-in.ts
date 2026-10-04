import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, CurrentUser } from '../admin-api';
import { AdminSession } from '../admin-session';
import { AccountApi } from './account-api';
import { assertionJson, ceremonyMessage, passkeysSupported, toRequestOptions } from './webauthn';

/**
 * "Sign in with a passkey" - one button, for the sign-in page to host.
 *
 * The begin call names no account (the authenticator says who it is, so nobody can probe which
 * addresses exist), the device signs the challenge, and complete sets the same cookie the
 * password path sets. The component then fills AdminSession the way a password sign-in does -
 * the user, and the portfolio being edited - and emits `signedIn` so the host page only has to
 * navigate. On a browser without WebAuthn it renders nothing: an option that cannot work is not
 * an option.
 */
@Component({
  selector: 'folio-passkey-sign-in',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @if (supported) {
      <div class="pk">
        <button class="button button--quiet pk__button" type="button" (click)="signIn()" [disabled]="busy()">
          {{ busy() ? 'Waiting for the device…' : 'Sign in with a passkey' }}
        </button>
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      </div>
    }
  `,
  styles: `
    .pk { display: grid; gap: var(--folio-space-2); }
    .pk__button { justify-content: center; inline-size: 100%; }
  `
})
export class PasskeySignIn {
  private readonly account = inject(AccountApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly signedIn = output<CurrentUser>();

  readonly supported = passkeysSupported();
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  async signIn(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      const start = await firstValueFrom(this.account.beginPasskeySignIn());
      let credential: PublicKeyCredential | null;
      try {
        credential = (await navigator.credentials.get({ publicKey: toRequestOptions(start.optionsJson) })) as PublicKeyCredential | null;
      } catch (ceremony) {
        this.problem.set(ceremonyMessage(ceremony));
        return;
      }
      if (!credential) { this.problem.set('No passkey was chosen.'); return; }

      const me = await firstValueFrom(this.account.completePasskeySignIn({
        handle: start.handle,
        responseJson: assertionJson(credential, start.optionsJson)
      }));
      this.session.user.set(me);
      const portfolios = await firstValueFrom(this.admin.portfolios());
      this.session.portfolio.set(portfolios[0] ?? null);
      this.signedIn.emit(me);
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.code === 'network.unavailable' ? 'The API could not be reached.' : p.detail || p.title || 'That passkey was not accepted.');
    } finally {
      this.busy.set(false);
    }
  }
}
