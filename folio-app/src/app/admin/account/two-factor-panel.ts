import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { Icon } from 'design';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { SiteApi } from '../site/site-api';
import { AccountAccess } from './account-access';
import { PasswordField } from '../auth/password-field';
import { AccountApi, Confirmation } from './account-api';
import { RecoveryCodesSheet } from './recovery-codes';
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
 * Turning it on answers ten recovery codes, each good once in place of the app's code; they are
 * shown that once, and the panel says how many are left afterwards and makes a new set on
 * request. Making a new set and turning the app off are both confirmed with the password or a
 * code (from the app, or a recovery code), as the API requires; a wrong one counts as a failed
 * sign-in on the server. With no codes left and no passkey, the panel says plainly what a lost
 * phone would mean.
 */
@Component({
  selector: 'folio-account-two-factor',
  imports: [DatePipe, Icon, PasswordField, RecoveryCodesSheet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <section class="panel" aria-labelledby="tf-title">
      <div class="fset__h">
        <h2 class="fset__t" id="tf-title">Two-factor</h2>
        @if (known() !== null) { <span class="state" [class.state--published]="known()">{{ known() ? 'On' : 'Off' }}</span> }
      </div>
      <p class="tf__lead">A code from your authenticator app at every sign-in, after the password - 1Password, Google Authenticator, Aegis. Recovery codes get you in if the phone is gone.</p>

      @if (codes(); as list) {
        <folio-recovery-codes [codes]="list" [lead]="codesLead()" [issuer]="issuer()" (kept)="codes.set(null)" />
      } @else if (secret(); as s) {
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
        @if (known()) {
          <ol class="steps2" aria-label="Where two-factor stands">
            <li class="step2"><i class="ok" aria-hidden="true"><folio-icon name="check" /></i>
              <span>Authenticator app paired@if (pairedAt(); as at) { · {{ at | date: 'd MMM' }} }</span></li>
            <li class="step2"><i [class.ok]="left() > 2" [class.warn]="left() <= 2" aria-hidden="true">@if (left() > 2) { <folio-icon name="check" /> } @else { ! }</i>
              <span>@if (left() > 0) { Recovery codes saved · {{ left() }} of 10 unused@if (left() <= 2) { - make a new set before the last one goes } } @else { No recovery code is left - make a new set }</span></li>
            <li class="step2"><i aria-hidden="true">3</i><span>Keep them somewhere that is not this device</span></li>
          </ol>
          @if (left() === 0 && access.passkeyCount() === 0) {
            <p class="note note--bad">No recovery code is left and there is no passkey: if this phone is lost, only another administrator can let you back in. Make a new set now.</p>
          }
        }
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
        @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }
        @if (confirming(); as mode) {
          <div class="tf__confirm">
            <p class="note">{{ mode === 'off' ? 'Confirm it is you to turn the app off. Sign-in will then need only the password, or a passkey.' : 'Confirm it is you to make ten new codes. The ones you have stop working.' }}</p>
            <div class="row row--2">
              @if (hasPassword()) {
                <label class="field"><span class="field__label">Your password</span>
                  <folio-password-field><input class="input" type="password" autocomplete="current-password" [value]="pw()" (input)="pw.set(asInput($event).value)" (keydown.enter)="confirmNow()" /></folio-password-field></label>
              }
              <label class="field"><span class="field__label">{{ hasPassword() ? 'Or a code' : 'A code' }} <em>from the app, or a recovery code</em></span>
                <input class="input input--mono tf__code" type="text" autocomplete="one-time-code" maxlength="13" [value]="otp()" (input)="otp.set(asInput($event).value)" (keydown.enter)="confirmNow()" /></label>
            </div>
            <div class="actions">
              <button class="button" [class.button--danger]="mode === 'off'" type="button" (click)="confirmNow()" [disabled]="busy() || !confirmReady()">{{ busy() ? 'Checking…' : mode === 'off' ? 'Yes, turn it off' : 'Make new codes' }}</button>
              <button class="button button--quiet" type="button" (click)="closeConfirm()" [disabled]="busy()">Cancel</button>
            </div>
          </div>
        } @else {
          <div class="actions">
            @if (!known()) {
              <button class="button button--small" type="button" (click)="start()" [disabled]="busy()">Set up an authenticator app</button>
            } @else {
              <button class="button button--quiet button--small" type="button" (click)="openConfirm('codes')" [disabled]="busy()">Download new recovery codes</button>
              <button class="button button--quiet button--small" type="button" (click)="openConfirm('off')" [disabled]="busy()">Turn off…</button>
            }
          </div>
          <p class="field__help">{{ known() ? 'Turning off asks for a code or your password, and signs out every other session.' : 'Turning it on signs out every other session; this one stays.' }}</p>
        }
      }
    </section>
  `,
  styles: `
    .tf__lead { margin: 0; font-size: 14px; line-height: 1.5; color: var(--folio-text-muted); }
    .tf__steps { margin: 0; padding-inline-start: 1.2em; display: grid; gap: var(--folio-space-4); }
    .tf__enrol { display: grid; gap: var(--folio-space-4); margin-block-start: var(--folio-space-2); }
    @media (min-width: 720px) { .tf__enrol { grid-template-columns: 12rem 1fr; align-items: start; } }
    .tf__qr { inline-size: 12rem; block-size: 12rem; border-radius: var(--folio-radius-2); border: 1px solid var(--folio-border); }
    .tf__codes { display: grid; gap: var(--folio-space-2); min-inline-size: 0; }
    .tf__value { display: block; overflow-wrap: anywhere; user-select: all; min-block-size: 0; }
    .tf__code { max-inline-size: 12rem; letter-spacing: 0.12em; }
    .tf__confirm { display: grid; gap: var(--folio-space-3); padding: 16px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-raised); }
  `
})
export class TwoFactorPanel {
  private readonly api = inject(AccountApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);
  readonly access = inject(AccountAccess);

  /** Whether the app is on; null until the account has been read. */
  readonly known = computed<boolean | null>(() => this.access.account()?.twoFactorEnabled ?? null);
  readonly left = computed(() => this.access.account()?.recoveryCodesLeft ?? 0);
  /** When the app was paired, for "Authenticator app paired · 12 Aug"; null when it was paired before this was recorded. */
  readonly pairedAt = computed(() => this.access.account()?.twoFactorEnabledAt ?? null);
  readonly hasPassword = computed(() => this.access.account()?.hasPassword ?? true);
  /** What the entry in the authenticator app is called. */
  readonly issuer = signal(typeof location !== 'undefined' ? location.hostname : 'Folio');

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
  /** The confirmation step open for: turning the app off, or a new set of codes. */
  readonly confirming = signal<'off' | 'codes' | null>(null);
  readonly pw = signal('');
  readonly otp = signal('');
  readonly confirmReady = computed(() => !!this.pw() || this.otp().replace(/[\s-]/g, '').length >= 6);
  /** Codes just handed over by the server, shown until the owner says they are kept. */
  readonly codes = signal<string[] | null>(null);
  readonly codesLead = signal('');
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
    this.closeConfirm();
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
      const r = await firstValueFrom(this.api.enableTwoFactor(secret, this.code().replace(/\s/g, '')));
      this.secret.set(null);
      this.access.patch({ twoFactorEnabled: true, twoFactorEnabledAt: new Date().toISOString(), recoveryCodesLeft: r.codes.length });
      this.codesLead.set('The authenticator app is on. Sign-in will ask for its code. Here are ten recovery codes, shown this once.');
      this.codes.set(r.codes);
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

  openConfirm(mode: 'off' | 'codes'): void {
    this.pw.set('');
    this.otp.set('');
    this.problem.set(null);
    this.done.set(null);
    this.confirming.set(mode);
  }

  closeConfirm(): void {
    this.pw.set('');
    this.otp.set('');
    this.confirming.set(null);
  }

  confirmNow(): void {
    if (!this.confirmReady() || this.busy()) return;
    void (this.confirming() === 'off' ? this.disable() : this.regenerate());
  }

  /** What confirms it: the password when one was typed, else the code. */
  private confirmation(): Confirmation {
    return this.pw() ? { password: this.pw(), code: null } : { password: null, code: this.otp().trim() };
  }

  async disable(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    this.done.set(null);
    try {
      await firstValueFrom(this.api.disableTwoFactor(this.confirmation()));
      this.access.patch({ twoFactorEnabled: false, twoFactorEnabledAt: null, recoveryCodesLeft: 0 });
      this.closeConfirm();
      this.done.set('The authenticator app is off, and its recovery codes with it. Remove the entry from the app too.');
    } catch (e) {
      const p = e as ApiProblem;
      if (p.code === 'user.totp_absent') {
        this.access.patch({ twoFactorEnabled: false });
        this.closeConfirm();
        this.done.set('No authenticator app was set up, so there was nothing to turn off.');
      } else {
        this.problem.set(this.refusal(p, 'The authenticator app was not turned off.'));
      }
    } finally {
      this.busy.set(false);
    }
  }

  async regenerate(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    this.done.set(null);
    try {
      const r = await firstValueFrom(this.api.regenerateRecoveryCodes(this.confirmation()));
      this.access.patch({ recoveryCodesLeft: r.codes.length });
      this.closeConfirm();
      this.codesLead.set('Ten new recovery codes, shown this once. The old ones no longer work.');
      this.codes.set(r.codes);
    } catch (e) {
      this.problem.set(this.refusal(e as ApiProblem, 'No new codes were made.'));
    } finally {
      this.busy.set(false);
    }
  }

  private refusal(p: ApiProblem, fallback: string): string {
    if (p.code === 'auth.confirmation_required') return 'That password or code is not right. A wrong one counts as a failed sign-in, so check it before trying again.';
    return p.detail || p.title || fallback;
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
