import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AccountAccess } from './account-access';
import { AccountApi, PasskeyItem } from './account-api';
import { attestationJson, ceremonyMessage, passkeysSupported, toCreationOptions } from './webauthn';

/** Passkey.MaxNameLength on the server. */
const NAME_MAX = 60;

/**
 * Passkeys: the credential the API puts first, because a signature bound to this site's origin
 * cannot be typed into a copy of it.
 *
 * Adding one is the two-call ceremony - begin hands back options and an opaque handle, the
 * browser asks the device, complete hands the device's answer back with the handle and a name.
 * The name starts as this browser and system ("Chrome on Windows"), because "Passkey" three
 * times is a list nobody can prune; a passkey can be renamed in place afterwards, which ends no
 * session. Removing one asks for a second click, and the API rotates the security stamp: every
 * other session ends, so a lost device is signed out while this one is not.
 *
 * Every message belongs to the last action: starting another clears it. On a browser without
 * WebAuthn the list still shows, renames and removes; only adding is unavailable.
 */
@Component({
  selector: 'folio-account-passkeys',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Passkeys</h2>
      <p class="field__help">Sign in with this device's fingerprint, face or PIN, or with a security key, instead of a password. Removing a passkey signs out every other session; this one stays signed in.</p>

      @if (items(); as list) {
        @if (list.length) {
          <table class="table">
            <thead><tr><th>Name</th><th>Added</th><th>Last used</th><th></th></tr></thead>
            <tbody>
              @for (p of list; track p.credentialId) {
                <tr>
                  <td>
                    @if (renaming() === p.credentialId) {
                      <input class="input" type="text" [attr.maxlength]="nameMax" aria-label="New name for this passkey" autofocus
                             [value]="newName()" (input)="newName.set(asInput($event).value)" (keydown.enter)="rename(p)" (keydown.escape)="renaming.set(null)" />
                    } @else {
                      {{ p.name }}
                    }
                  </td>
                  <td>{{ p.createdAt | date: 'd MMM yyyy' }}</td>
                  <td>{{ p.lastUsedAt ? (p.lastUsedAt | date: 'd MMM yyyy, HH:mm') : 'Never' }}</td>
                  <td>
                    <div class="actions">
                      @if (renaming() === p.credentialId) {
                        <button class="button" type="button" (click)="rename(p)" [disabled]="busy()">{{ busy() ? 'Saving…' : 'Save' }}</button>
                        <button class="button button--quiet" type="button" (click)="renaming.set(null)" [disabled]="busy()">Cancel</button>
                      } @else if (confirming() === p.credentialId) {
                        <span class="note">Every other session will be signed out.</span>
                        <button class="button button--danger" type="button" (click)="remove(p)" [disabled]="busy()">Yes, remove</button>
                        <button class="button button--quiet" type="button" (click)="confirming.set(null)" [disabled]="busy()">Keep</button>
                      } @else {
                        <button class="button button--quiet" type="button" (click)="startRename(p)" [disabled]="busy()">Rename</button>
                        <button class="button button--quiet" type="button" (click)="askRemove(p)" [disabled]="busy()">Remove</button>
                      }
                    </div>
                    @if (rowNotes()[p.credentialId]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No passkeys yet. Add one on this device below - it is the safest way in, and it still works if the password is forgotten.</p>
        }
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else {
        <p class="empty">Loading…</p>
      }

      @if (supported) {
        <div class="row row--2">
          <label class="field">
            <span class="field__label">Name for the new one <em>up to {{ nameMax }} characters</em></span>
            <input class="input" type="text" [attr.maxlength]="nameMax" [value]="name()" (input)="name.set(asInput($event).value)" />
          </label>
        </div>
        <div class="actions">
          <button class="button" type="button" (click)="add()" [disabled]="busy()">{{ adding() ? 'Waiting for the device…' : 'Add a passkey on this device' }}</button>
          @if (problem(); as p) { <span class="note note--bad" role="alert">{{ p }}</span> }
          @if (done(); as d) { <span class="note note--ok" role="status">{{ d }}</span> }
        </div>
      } @else {
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
        @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }
        <p class="note">This browser cannot create passkeys. Open the admin in a current browser on the device you want to add.</p>
      }
    </section>
  `
})
export class PasskeysPanel {
  private readonly api = inject(AccountApi);
  private readonly access = inject(AccountAccess);

  readonly supported = passkeysSupported();
  readonly nameMax = NAME_MAX;

  readonly items = signal<PasskeyItem[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly name = signal(deviceName());
  readonly busy = signal(false);
  readonly adding = signal(false);
  readonly confirming = signal<string | null>(null);
  readonly renaming = signal<string | null>(null);
  readonly newName = signal('');
  readonly problem = signal<string | null>(null);
  readonly done = signal<string | null>(null);
  readonly rowNotes = signal<Record<string, string>>({});

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loadError.set(null);
    this.items.set(null);
    try {
      const list = await firstValueFrom(this.api.passkeys());
      this.items.set(list);
      this.access.passkeyCount.set(list.length);
    } catch (e) {
      const p = e as ApiProblem;
      this.loadError.set(p.detail || p.title || 'The passkeys could not be read.');
    }
  }

  startRename(p: PasskeyItem): void {
    this.clearMessages();
    this.confirming.set(null);
    this.newName.set(p.name);
    this.renaming.set(p.credentialId);
  }

  askRemove(p: PasskeyItem): void {
    this.clearMessages();
    this.renaming.set(null);
    this.confirming.set(p.credentialId);
  }

  async rename(p: PasskeyItem): Promise<void> {
    if (this.busy()) return;
    const name = this.newName().trim();
    if (name.length > NAME_MAX) { this.rowNotes.update(n => ({ ...n, [p.credentialId]: `At most ${NAME_MAX} characters.` })); return; }
    if (name === p.name) { this.renaming.set(null); return; }
    this.busy.set(true);
    this.clearMessages();
    try {
      await firstValueFrom(this.api.renamePasskey(p.credentialId, name || null));
      this.renaming.set(null);
      this.items.update(list => list?.map(x => (x.credentialId === p.credentialId ? { ...x, name: name || 'Passkey' } : x)) ?? null);
      this.done.set(`Renamed to "${name || 'Passkey'}".`);
    } catch (e) {
      const problem = e as ApiProblem;
      this.rowNotes.update(n => ({ ...n, [p.credentialId]: problem.code === 'passkey.not_found'
        ? 'This passkey is no longer on the account. The list has been read again.'
        : problem.status === 405 ? 'This server cannot rename passkeys yet; it needs updating first.'
        : problem.detail || problem.title || 'Not renamed.' }));
      if (problem.code === 'passkey.not_found') await this.load();
    } finally {
      this.busy.set(false);
    }
  }

  async add(): Promise<void> {
    if (this.busy()) return;
    const name = this.name().trim();
    if (name.length > NAME_MAX) { this.problem.set(`A passkey name is at most ${NAME_MAX} characters.`); return; }
    this.busy.set(true);
    this.adding.set(true);
    this.clearMessages();
    try {
      const start = await firstValueFrom(this.api.beginPasskeyRegistration());
      let credential: PublicKeyCredential | null;
      try {
        credential = (await navigator.credentials.create({ publicKey: toCreationOptions(start.optionsJson) })) as PublicKeyCredential | null;
      } catch (ceremony) {
        this.problem.set(ceremonyMessage(ceremony));
        return;
      }
      if (!credential) { this.problem.set('The device did not make a passkey.'); return; }
      await firstValueFrom(this.api.completePasskeyRegistration({
        handle: start.handle,
        responseJson: attestationJson(credential, start.optionsJson),
        name: name || null
      }));
      this.name.set(deviceName());
      this.done.set('Passkey added. The sign-in page can use it now.');
      await this.load();
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The passkey was not added.');
    } finally {
      this.busy.set(false);
      this.adding.set(false);
    }
  }

  async remove(p: PasskeyItem): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.clearMessages();
    try {
      await firstValueFrom(this.api.removePasskey(p.credentialId));
      this.confirming.set(null);
      this.done.set(`"${p.name}" removed. Every other session is signed out.`);
      await this.load();
    } catch (e) {
      const problem = e as ApiProblem;
      this.rowNotes.update(n => ({ ...n, [p.credentialId]: problem.detail || problem.title || 'Not removed.' }));
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private clearMessages(): void {
    this.problem.set(null);
    this.done.set(null);
    this.rowNotes.set({});
  }
}

/** "Chrome on Windows", "Safari on iPhone" - what a person would call this device in a list. */
function deviceName(): string {
  if (typeof navigator === 'undefined') return '';
  const ua = navigator.userAgent;
  const browser = /Edg\//.test(ua) ? 'Edge' : /OPR\//.test(ua) ? 'Opera' : /Firefox\//.test(ua) ? 'Firefox'
    : /Chrome\//.test(ua) ? 'Chrome' : /Safari\//.test(ua) ? 'Safari' : 'Browser';
  const system = /iPhone/.test(ua) ? 'iPhone' : /iPad/.test(ua) ? 'iPad' : /Android/.test(ua) ? 'Android'
    : /Windows/.test(ua) ? 'Windows' : /Mac OS X/.test(ua) ? 'Mac' : /CrOS/.test(ua) ? 'ChromeOS' : /Linux/.test(ua) ? 'Linux' : '';
  return system ? `${browser} on ${system}` : browser;
}
