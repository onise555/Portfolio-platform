import { ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { CurrentUser } from '../admin-api';
import { AdminSession } from '../admin-session';
import { TOO_MANY } from '../auth/auth-api';
import { AccountApi, CeremonyStart } from './account-api';
import { assertionJson, ceremonyMessage, passkeysSupported, toRequestOptions } from './webauthn';

/**
 * "Sign in with a passkey" - one button, for the sign-in page to host.
 *
 * The begin call names no account (the authenticator says who it is, so nobody can probe which
 * addresses exist), the device signs the challenge, and complete sets the same cookie the
 * password path sets. The component then fills AdminSession the way a password sign-in does and
 * emits `signedIn` so the host page only has to navigate. On a browser without WebAuthn it
 * renders nothing: an option that cannot work is not an option.
 *
 * With `conditional` on, and where the browser supports it, a quiet ceremony starts as soon as
 * the page is drawn: the browser offers this site's passkeys in the email field's autofill list
 * (the field says `autocomplete="username webauthn"`), and choosing one signs in without the
 * button. Only one ceremony can be open at a time, so pressing the button cancels the quiet one
 * first. The quiet one fails silently - it was never asked for.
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
  private readonly session = inject(AdminSession);

  /** Offer passkeys in the email field's autofill as well as on the button. */
  readonly conditional = input(false);
  readonly signedIn = output<CurrentUser>();

  readonly supported = passkeysSupported();
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  private quiet: AbortController | null = null;

  constructor() {
    afterNextRender(() => { if (this.conditional()) void this.offerInAutofill(); });
    inject(DestroyRef).onDestroy(() => this.quiet?.abort());
  }

  async signIn(): Promise<void> {
    if (this.busy()) return;
    this.quiet?.abort();
    this.quiet = null;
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
      await this.complete(start, credential);
    } catch (e) {
      this.problem.set(this.say(e as ApiProblem));
    } finally {
      this.busy.set(false);
    }
  }

  private async offerInAutofill(): Promise<void> {
    const pkc = window.PublicKeyCredential as unknown as { isConditionalMediationAvailable?: () => Promise<boolean> } | undefined;
    if (!this.supported || typeof pkc?.isConditionalMediationAvailable !== 'function') return;
    try { if (!(await pkc.isConditionalMediationAvailable())) return; } catch { return; }

    let start: CeremonyStart;
    try { start = await firstValueFrom(this.account.beginPasskeySignIn()); } catch { return; }

    const quiet = new AbortController();
    this.quiet = quiet;
    let credential: PublicKeyCredential | null;
    try {
      credential = (await navigator.credentials.get({
        mediation: 'conditional',
        publicKey: toRequestOptions(start.optionsJson),
        signal: quiet.signal
      })) as PublicKeyCredential | null;
    } catch {
      return; // cancelled for the button, or the page was left
    }
    if (!credential || quiet.signal.aborted) return;

    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.complete(start, credential);
    } catch (e) {
      this.problem.set(this.say(e as ApiProblem));
    } finally {
      this.busy.set(false);
    }
  }

  private async complete(start: CeremonyStart, credential: PublicKeyCredential): Promise<void> {
    const me = await firstValueFrom(this.account.completePasskeySignIn({
      handle: start.handle,
      responseJson: assertionJson(credential, start.optionsJson)
    }));
    await this.session.begin(me);
    this.signedIn.emit(me);
  }

  private say(p: ApiProblem): string {
    if (p.status === 429) return p.detail ?? TOO_MANY;
    if (p.code === 'network.unavailable') return 'The server could not be reached. Check the connection and try again.';
    return p.detail || p.title || 'That passkey was not accepted.';
  }
}
