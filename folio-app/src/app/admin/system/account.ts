import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { encodeQr, toSvg } from './qr';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { MediaAsset, Passkey, SystemApi } from './system-api';

/**
 * The signed-in user's own security and preferences. The password, with the current one as
 * proof; the second factor, whose secret is made here and shown once, as text and as a QR the
 * page draws itself; the passkeys, registered through the browser's own ceremony; and the time
 * zone and locale that decide when and in what language the owner is written to. Enrolling or
 * changing the password ends every other session and keeps this one, the API says.
 */
@Component({
  selector: 'folio-admin-account',
  imports: [DatePipe, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Account</h1>
          <p class="screen__lead">{{ session.user()?.email }}. Changing the password or enrolling a second factor signs every other session out and keeps this one.</p>
        </div>
      </header>

      <div class="row row--2">
        <section class="panel">
          <h2 class="panel__title">Password</h2>
          <form class="stack" (submit)="changePassword($event)">
            <label class="field"><span class="field__label">Current password</span><input class="input" type="password" autocomplete="current-password" [value]="current()" (input)="current.set(val($event))" required /></label>
            <label class="field"><span class="field__label">New password</span><input class="input" type="password" autocomplete="new-password" [value]="next()" (input)="next.set(val($event))" required /></label>
            <label class="field"><span class="field__label">New password, again</span><input class="input" type="password" autocomplete="new-password" [value]="again()" (input)="again.set(val($event))" required /></label>
            @if (next() && again() && next() !== again()) { <p class="note note--bad">The two new passwords differ; type the same one twice.</p> }
            <div class="actions">
              <button class="button" type="submit" [disabled]="busy() || !current() || !next() || next() !== again()">Change password</button>
              @if (notes()['password']; as n) { <span class="note" [class.note--bad]="n !== 'Changed.'" [class.note--ok]="n === 'Changed.'" role="status">{{ n }}</span> }
            </div>
          </form>
        </section>

        <section class="panel">
          <h2 class="panel__title">Two-factor authentication</h2>
          @if (secret(); as s) {
            <p class="note">Scan this with your authenticator, or type the secret. Then enter the code it shows to finish; nothing is enabled until then.</p>
            <div class="qr" [innerHTML]="qr()"></div>
            <p class="secret" aria-label="Secret">{{ grouped(s) }}</p>
            <details><summary>The otpauth address</summary><p class="mono">{{ uri() }}</p></details>
            <label class="field"><span class="field__label">Code from the app <em>checked by the API at sign-in; here it only confirms you scanned</em></span><input class="input" inputmode="numeric" autocomplete="one-time-code" [value]="code()" (input)="code.set(val($event))" /></label>
            <div class="actions">
              <button class="button" type="button" (click)="enableTwoFactor()" [disabled]="busy() || code().trim().length !== 6">Enable</button>
              <button class="button button--quiet" type="button" (click)="secret.set(null)" [disabled]="busy()">Cancel</button>
            </div>
          } @else {
            <p class="note">A six-digit code from an authenticator app, asked at every sign-in. The API does not say whether it is on; enabling when it is already on is refused, and that refusal is shown here.</p>
            <div class="actions">
              <button class="button" type="button" (click)="startTwoFactor()" [disabled]="busy()">Set up a second factor</button>
              <button class="button button--danger" type="button" (click)="disableTwoFactor()" [disabled]="busy()">Turn it off</button>
            </div>
          }
          @if (notes()['totp']; as n) { <p class="note" [class.note--bad]="!n.startsWith('Enabled') && !n.startsWith('Disabled')" [class.note--ok]="n.startsWith('Enabled') || n.startsWith('Disabled')" role="status">{{ n }}</p> }
        </section>
      </div>

      <section class="panel">
        <h2 class="panel__title">Passkeys</h2>
        <p class="note">A key on this device or a security key, in place of the password. Removing one signs that device out.</p>
        <folio-remote-note [remote]="passkeys()" what="the passkeys" (retry)="loadPasskeys()" />
        @if (ready(passkeys()); as list) {
          @if (list.length) {
            <table class="table">
              <thead><tr><th>Name</th><th>Added</th><th>Last used</th><th></th></tr></thead>
              <tbody>
                @for (p of list; track p.credentialId) {
                  <tr>
                    <td>{{ p.name }}</td>
                    <td>{{ p.createdAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ p.lastUsedAt ? (p.lastUsedAt | date: 'd MMM yyyy, HH:mm') : 'never' }}</td>
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="removePasskey(p)" [disabled]="busy()">Remove</button>
                      @if (notes()['passkey:' + p.credentialId]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">No passkey yet.</p>
          }
        }
        <form class="actions" (submit)="addPasskey($event)">
          <label class="field grow">
            <span class="field__label">Name for the new key <em>this laptop, the yellow key…</em></span>
            <input class="input" [value]="keyName()" (input)="keyName.set(val($event))" />
          </label>
          <button class="button" type="submit" [disabled]="busy() || !webAuthn">{{ webAuthn ? 'Register a passkey' : 'This browser has no WebAuthn' }}</button>
        </form>
        @if (notes()['passkey:new']; as n) { <p class="note" [class.note--bad]="n !== 'Registered.'" [class.note--ok]="n === 'Registered.'" role="status">{{ n }}</p> }
      </section>

      <section class="panel">
        <h2 class="panel__title">Preferences</h2>
        <p class="note">The time zone decides your quiet hours; the locale is what you are written to in. The API does not read these back, so what you save replaces what was there.</p>
        <div class="row row--3">
          <label class="field">
            <span class="field__label">Time zone</span>
            <input class="input" list="zones" [value]="timeZone()" (input)="timeZone.set(val($event))" placeholder="Asia/Tbilisi" />
            <datalist id="zones">@for (z of zones; track z) { <option [value]="z"></option> }</datalist>
          </label>
          <label class="field">
            <span class="field__label">Locale</span>
            <input class="input" [value]="locale()" (input)="locale.set(val($event))" placeholder="en-GB, ka-GE" />
          </label>
          <label class="field">
            <span class="field__label">Avatar</span>
            <select class="input" [value]="avatarId()" (change)="avatarId.set(val($event))">
              <option value="">None</option>
              @for (m of ready(images()) ?? []; track m.id) { <option [value]="m.id">{{ m.altText || m.storageKey }}</option> }
            </select>
          </label>
        </div>
        <div class="actions">
          <button class="button" type="button" (click)="savePreferences()" [disabled]="busy()">Save preferences</button>
          @if (notes()['prefs']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'" role="status">{{ n }}</span> }
        </div>
      </section>
    </div>
  `,
  styles: `
    .stack { display: grid; gap: var(--folio-space-3); }
    .qr { inline-size: min(100%, 14rem); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; }
    .qr ::ng-deep svg { display: block; inline-size: 100%; block-size: auto; }
    .secret { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step-0); letter-spacing: 0.04em; overflow-wrap: anywhere; user-select: all; }
    .mono { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); overflow-wrap: anywhere; user-select: all; }
    details summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    details summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .grow { flex: 1 1 16rem; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Account {
  private readonly api = inject(SystemApi);
  private readonly sanitizer = inject(DomSanitizer);
  readonly session = inject(AdminSession);

  readonly ready = ready;
  readonly busy = signal(false);
  readonly notes = signal<Record<string, string>>({});
  readonly webAuthn = typeof navigator !== 'undefined' && !!navigator.credentials && typeof PublicKeyCredential !== 'undefined';

  // --- password
  readonly current = signal('');
  readonly next = signal('');
  readonly again = signal('');

  // --- two-factor
  readonly secret = signal<string | null>(null);
  readonly code = signal('');
  readonly uri = computed(() => {
    const s = this.secret();
    if (!s) return '';
    const account = encodeURIComponent(this.session.user()?.email ?? 'owner');
    return `otpauth://totp/Folio:${account}?secret=${s}&issuer=Folio&algorithm=SHA1&digits=6&period=30`;
  });
  readonly qr = computed<SafeHtml>(() => {
    const u = this.uri();
    return this.sanitizer.bypassSecurityTrustHtml(u ? toSvg(encodeQr(u)) : '');
  });

  // --- passkeys
  readonly passkeys = signal<Remote<Passkey[]>>(loading);
  readonly keyName = signal('');

  // --- preferences
  readonly timeZone = signal(Intl.DateTimeFormat().resolvedOptions().timeZone ?? '');
  readonly locale = signal(browserLocale());
  readonly avatarId = signal('');
  readonly images = signal<Remote<MediaAsset[]>>(loading);
  readonly zones: string[] = supportedZones();

  constructor() {
    this.loadPasskeys();
    void load(this.images, this.api.media().pipe(map(page => page.items.filter(m => m.kind === 'Image'))));
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  grouped(s: string): string { return s.replace(/(.{4})/g, '$1 ').trim(); }

  // --- password -------------------------------------------------------------------------------

  async changePassword(e: Event): Promise<void> {
    e.preventDefault();
    if (await this.act('password', () => this.api.changePassword(this.current(), this.next()))) {
      this.current.set(''); this.next.set(''); this.again.set('');
      this.note('password', 'Changed.');
    }
  }

  // --- two-factor -----------------------------------------------------------------------------

  /** Twenty random bytes as base32: what every authenticator app reads. */
  startTwoFactor(): void {
    const bytes = crypto.getRandomValues(new Uint8Array(20));
    this.secret.set(base32(bytes));
    this.code.set('');
    this.note('totp', '');
  }
  async enableTwoFactor(): Promise<void> {
    const s = this.secret();
    if (!s) return;
    if (await this.act('totp', () => this.api.enableTwoFactor(s))) {
      this.secret.set(null);
      this.note('totp', 'Enabled. Every sign-in now asks for the code; other sessions have ended.');
    }
  }
  async disableTwoFactor(): Promise<void> {
    if (!confirm('Turn the second factor off? Sign-in goes back to the password alone.')) return;
    if (await this.act('totp', () => this.api.disableTwoFactor())) this.note('totp', 'Disabled.');
  }

  // --- passkeys -------------------------------------------------------------------------------

  loadPasskeys(): void { void load(this.passkeys, this.api.passkeys()); }

  async addPasskey(e: Event): Promise<void> {
    e.preventDefault();
    if (!this.webAuthn) return;
    this.busy.set(true);
    this.note('passkey:new', '');
    try {
      const start = await firstValueFrom(this.api.beginPasskey());
      const options = parseCreationOptions(start.optionsJson);
      const credential = await navigator.credentials.create({ publicKey: options }) as PublicKeyCredential | null;
      if (!credential) throw { title: 'The browser made no credential.' };
      const responseJson = JSON.stringify(credentialToJson(credential));
      await firstValueFrom(this.api.completePasskey(start.handle, responseJson, this.keyName().trim() || null));
      this.keyName.set('');
      this.note('passkey:new', 'Registered.');
      this.loadPasskeys();
    } catch (err) {
      const dom = err as { name?: string };
      this.note('passkey:new', dom.name === 'NotAllowedError' ? 'The browser cancelled the ceremony, or it timed out; try again and answer the prompt.' : say(err));
    } finally {
      this.busy.set(false);
    }
  }
  async removePasskey(p: Passkey): Promise<void> {
    if (!confirm(`Remove “${p.name}”? That device can no longer sign in with it.`)) return;
    if (await this.act('passkey:' + p.credentialId, () => this.api.removePasskey(p.credentialId))) this.loadPasskeys();
  }

  // --- preferences ----------------------------------------------------------------------------

  async savePreferences(): Promise<void> {
    if (await this.act('prefs', () => this.api.setPreferences({ timeZone: this.timeZone().trim() || null, locale: this.locale().trim() || null, avatarId: this.avatarId() || null }))) {
      this.note('prefs', 'Saved.');
    }
  }

  // --- plumbing -------------------------------------------------------------------------------

  private async act(key: string, call: () => ReturnType<SystemApi['disableTwoFactor']>): Promise<boolean> {
    this.busy.set(true);
    this.note(key, '');
    try { await firstValueFrom(call()); return true; }
    catch (e) { this.note(key, say(e)); return false; }
    finally { this.busy.set(false); }
  }
  private note(key: string, text: string): void {
    this.notes.update(n => ({ ...n, [key]: text }));
  }
}

// --- helpers --------------------------------------------------------------------------------------

function base32(bytes: Uint8Array): string {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  let bits = 0, value = 0, out = '';
  for (const b of bytes) {
    value = (value << 8) | b; bits += 8;
    while (bits >= 5) { out += alphabet[(value >>> (bits - 5)) & 31]; bits -= 5; }
  }
  if (bits > 0) out += alphabet[(value << (5 - bits)) & 31];
  return out;
}

/** The browser's language in the API's shape, "ka" or "en-GB": a POSIX suffix or a script tag is dropped. */
function browserLocale(): string {
  const raw = typeof navigator !== 'undefined' ? navigator.language : '';
  const m = /^([a-z]{2})(?:-([A-Za-z]{2,4}))?/.exec(raw.split('@')[0]);
  return m ? (m[2] ? `${m[1]}-${m[2]}` : m[1]) : 'en';
}

function supportedZones(): string[] {
  try {
    const intl = Intl as unknown as { supportedValuesOf?: (k: string) => string[] };
    return intl.supportedValuesOf ? intl.supportedValuesOf('timeZone') : [];
  } catch { return []; }
}

/** base64url, which is how the server's options and the browser's answer carry bytes. */
function fromBase64Url(s: string): ArrayBuffer {
  const b64 = s.replace(/-/g, '+').replace(/_/g, '/') + '='.repeat((4 - (s.length % 4)) % 4);
  const bin = atob(b64);
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  return bytes.buffer;
}
function toBase64Url(buffer: ArrayBuffer): string {
  let bin = '';
  for (const b of new Uint8Array(buffer)) bin += String.fromCharCode(b);
  return btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

/** The server's options are WebAuthn JSON; the browser's native parser when it has one, ours otherwise. */
function parseCreationOptions(json: string): PublicKeyCredentialCreationOptions {
  const raw = JSON.parse(json) as Record<string, unknown>;
  const native = (PublicKeyCredential as unknown as { parseCreationOptionsFromJSON?: (o: unknown) => PublicKeyCredentialCreationOptions }).parseCreationOptionsFromJSON;
  if (native) return native.call(PublicKeyCredential, raw);
  const user = raw['user'] as { id: string; name: string; displayName: string };
  const exclude = (raw['excludeCredentials'] as { id: string; type: string; transports?: string[] }[] | undefined) ?? [];
  return {
    ...(raw as object),
    challenge: fromBase64Url(raw['challenge'] as string),
    user: { ...user, id: fromBase64Url(user.id) },
    excludeCredentials: exclude.map(c => ({ ...c, type: 'public-key' as const, id: fromBase64Url(c.id), transports: c.transports as AuthenticatorTransport[] | undefined }))
  } as PublicKeyCredentialCreationOptions;
}

/** The credential as the JSON the server deserialises: base64url for every byte field. */
function credentialToJson(c: PublicKeyCredential): unknown {
  const own = (c as unknown as { toJSON?: () => unknown }).toJSON;
  if (own) return own.call(c);
  const r = c.response as AuthenticatorAttestationResponse;
  return {
    id: c.id,
    rawId: toBase64Url(c.rawId),
    type: c.type,
    response: { attestationObject: toBase64Url(r.attestationObject), clientDataJSON: toBase64Url(r.clientDataJSON) },
    clientExtensionResults: c.getClientExtensionResults()
  };
}
