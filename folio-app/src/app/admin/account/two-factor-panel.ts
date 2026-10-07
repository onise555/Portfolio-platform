import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { SiteApi } from '../site/site-api';
import { AccountAccess } from './account-access';
import { AccountApi } from './account-api';
import { encodeQr, qrPath } from './qr';
import { groupSecret, newSecret, otpauthUri, verifyCode } from './totp';


/**
 * The authenticator app: a six-digit code asked for at sign-in, after the password.
 *
 * Setting up follows the API's contract - the browser makes the secret, shows it once as a QR
 * code, as text and as the otpauth:// address, and sends it once with a code the app shows for
 * it. The server checks the code before it stores anything (`user.totp_code`), so a secret that
 * never reached the phone cannot lock the owner out at the next sign-in; the screen checks it
 * first too, to say so without a round trip.
 *
 * Whether the app is set up is read from the account (AccountAccess, read once); until that has
 * answered the panel says it is checking rather than offering both directions. The entry in the
 * app is named after the site (its site name, else the portfolio's name), not the server's host
 * name, so it is recognisable in a list of thirty.
 *
 * There are no recovery codes yet, so a lost phone with no passkey and no other administrator is
 * a locked account; while the app is on and no passkey is registered the panel says so. Turning
 * it off asks for nothing on the API's side, so the confirmation step here is the only thing
 * between a click and a weaker account.
 */
@Component({
  selector: 'folio-account-two-factor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <div class="screen__head">
        <h2 class="panel__title">Authenticator app</h2>
        @if (known() !== null) { <span class="state" [class.state--published]="known()">{{ known() ? 'On' : 'Off' }}</span> }
      </div>
      <p class="field__help">A six-digit code from an app such as 1Password, Google Authenticator or Aegis, asked for after the password. Turning it on or off signs out every other session.</p>

      @if (secret(); as s) {
        <ol class="tf__steps">
          <li>
            <p class="field__label">Scan this with the app, or type the key in.</p>
            <div class="tf__enrol">
              @if (qr(); as q) {
                <svg class="tf__qr" [attr.viewBox]="'0 0 ' + q.size + ' ' + q.size" role="img" aria-label="QR code for the authenticator app" shape-rendering="crispEdges">
                  <rect [attr.width]="q.size" [attr.height]="q.size" fill="#fff" />
                  <path [attr.d]="q.path" fill="#000" />
                </svg>
              }
              <div class="tf__codes">
                <span class="field__label">Key</span>
                <code class="input input--mono tf__value">{{ grouped() }}</code>
                <div class="actions"><button class="button button--quiet" type="button" (click)="copy(s, 'key')">{{ copied() === 'key' ? 'Copied' : 'Copy the key' }}</button></div>
                <span class="field__label">Address</span>
                <code class="input input--mono tf__value">{{ uri() }}</code>
                <div class="actions"><button class="button button--quiet" type="button" (click)="copy(uri(), 'uri')">{{ copied() === 'uri' ? 'Copied' : 'Copy the address' }}</button></div>
                <p class="field__help">Time-based, SHA-1, 6 digits, 30 seconds - the defaults every app uses.</p>
              </div>
            </div>
          </li>
          <li>
            <label class="field">
              <span class="field__label">The code the app shows now</span>
              <input class="input input--mono tf__code" type="text" inputmode="numeric" autocomplete="one-time-code" maxlength="7"
                     [value]="code()" (input)="code.set(asInput($event).value)" (keydown.enter)="enable()" />
            </label>
          </li>
        </ol>
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
        <div class="actions">
          <button class="button" type="button" (click)="enable()" [disabled]="busy() || !codeReady()">{{ busy() ? 'Checking…' : 'Check the code and turn on' }}</button>
          <button class="button button--quiet" type="button" (click)="cancel()" [disabled]="busy()">Cancel</button>
        </div>
      } @else if (known() === null) {
        <p class="empty">Checking…</p>
      } @else {
        @if (known() && access.passkeyCount() === 0) {
          <p class="note note--bad">There are no recovery codes: if this phone is lost, the way back in is a passkey or another administrator. Add a passkey too.</p>
        }
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
        @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }
        <div class="actions">
          @if (!known()) {
            <button class="button" type="button" (click)="start()" [disabled]="busy()">Set up an authenticator app</button>
          } @else {
            @if (confirming()) {
              <span class="note">Sign-in will need only the password (or a passkey).</span>
              <button class="button button--danger" type="button" (click)="disable()" [disabled]="busy()">Yes, turn it off</button>
              <button class="button button--quiet" type="button" (click)="confirming.set(false)" [disabled]="busy()">Keep it</button>
            } @else {
              <button class="button button--quiet" type="button" (click)="confirming.set(true)" [disabled]="busy()">Turn off</button>
            }
          }
        </div>
      }
    </section>
  `,
  styles: `
    .tf__steps { margin: 0; padding-inline-start: 1.2em; display: grid; gap: var(--folio-space-4); }
    .tf__enrol { display: grid; gap: var(--folio-space-4); margin-block-start: var(--folio-space-2); }
    @media (min-width: 720px) { .tf__enrol { grid-template-columns: 12rem 1fr; align-items: start; } }
    .tf__qr { inline-size: 12rem; block-size: 12rem; border-radius: var(--folio-radius-2); border: 1px solid var(--folio-border); }
    .tf__codes { display: grid; gap: var(--folio-space-2); min-inline-size: 0; }
    .tf__value { display: block; overflow-wrap: anywhere; user-select: all; min-block-size: 0; }
    .tf__code { max-inline-size: 10rem; letter-spacing: 0.2em; }
  `
})
export class TwoFactorPanel {
  private readonly api = inject(AccountApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);
  readonly access = inject(AccountAccess);

  /** Whether the app is on; null until the account has been read. */
  readonly known = computed<boolean | null>(() => this.access.account()?.twoFactorEnabled ?? null);
  /** What the entry in the authenticator app is called. */
  private readonly issuer = signal(typeof location !== 'undefined' ? location.hostname : 'Folio');

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (!p) return;
      if (p.fullName) this.issuer.set(p.fullName);
      firstValueFrom(this.site.settings(p.id)).then(s => { if (s.siteName?.trim()) this.issuer.set(s.siteName.trim()); }, () => { /* the portfolio's name stands */ });
    });
  }
  readonly secret = signal<string | null>(null);
  readonly code = signal('');
  readonly busy = signal(false);
  readonly confirming = signal(false);
  readonly problem = signal<string | null>(null);
  readonly done = signal<string | null>(null);
  readonly copied = signal<'key' | 'uri' | null>(null);

  readonly codeReady = computed(() => /^\d{6}$/.test(this.code().replace(/\s/g, '')));
  readonly grouped = computed(() => groupSecret(this.secret() ?? ''));
  readonly uri = computed(() => {
    const s = this.secret();
    if (!s) return '';
    const user = this.session.user();
    return otpauthUri(s, user?.email || user?.displayName || 'owner', this.issuer().replace(/:/g, ' '));
  });
  readonly qr = computed(() => {
    const matrix = this.uri() ? encodeQr(this.uri()) : null;
    return matrix ? { size: matrix.length + 8, path: qrPath(matrix) } : null;
  });

  start(): void {
    this.secret.set(newSecret());
    this.code.set('');
    this.problem.set(null);
    this.done.set(null);
    this.confirming.set(false);
  }

  cancel(): void {
    this.secret.set(null);
    this.code.set('');
    this.problem.set(null);
  }

  async enable(): Promise<void> {
    const secret = this.secret();
    if (!secret || this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      if (!(await verifyCode(secret, this.code()))) {
        this.problem.set('That code does not match this key. Check the app added the key above and that the phone\'s clock is right, then try the newest code.');
        return;
      }
      await firstValueFrom(this.api.enableTwoFactor(secret, this.code().replace(/\s/g, '')));
      this.secret.set(null);
      this.access.patch({ twoFactorEnabled: true });
      this.done.set('The authenticator app is on. Sign-in will ask for its code.');
    } catch (e) {
      const p = e as ApiProblem;
      if (p.code === 'user.totp_enrolled') {
        this.secret.set(null);
        this.access.patch({ twoFactorEnabled: true });
        this.problem.set('An authenticator app is already set up. Turn it off first to move to a new one; the key above was not saved.');
      } else if (p.code === 'user.totp_code') {
        this.problem.set(p.detail || 'The server did not accept that code. Check the phone\'s clock and try the newest code.');
      } else {
        this.problem.set(p.detail || p.title || 'The authenticator app was not turned on.');
      }
    } finally {
      this.busy.set(false);
    }
  }

  async disable(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    this.done.set(null);
    try {
      await firstValueFrom(this.api.disableTwoFactor());
      this.access.patch({ twoFactorEnabled: false });
      this.done.set('The authenticator app is off. Remove the entry from the app too.');
    } catch (e) {
      const p = e as ApiProblem;
      if (p.code === 'user.totp_absent') {
        this.access.patch({ twoFactorEnabled: false });
        this.done.set('No authenticator app was set up, so there was nothing to turn off.');
      } else {
        this.problem.set(p.detail || p.title || 'The authenticator app was not turned off.');
      }
    } finally {
      this.busy.set(false);
      this.confirming.set(false);
    }
  }

  async copy(text: string, which: 'key' | 'uri'): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.copied.set(which);
      setTimeout(() => this.copied.set(null), 2000);
    } catch {
      this.problem.set('The clipboard is not available here; select the text and copy it instead.');
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
