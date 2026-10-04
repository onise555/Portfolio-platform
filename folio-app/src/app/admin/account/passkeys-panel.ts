import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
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
 * The list shows what the API returns (name, added, last used) newest-use first; removing asks
 * for a second click, and the API rotates the security stamp so a lost device is signed out
 * while this session is not. On a browser without WebAuthn the list still shows and still
 * removes; only adding is unavailable.
 */
@Component({
  selector: 'folio-account-passkeys',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Passkeys</h2>
      <p class="field__help">Sign in with this device's fingerprint, face or PIN, or a security key, instead of a password. Removing one signs that device out.</p>

      @if (items(); as list) {
        @if (list.length) {
          <table class="table">
            <thead><tr><th>Name</th><th>Added</th><th>Last used</th><th></th></tr></thead>
            <tbody>
              @for (p of list; track p.credentialId) {
                <tr>
                  <td>{{ p.name }}</td>
                  <td>{{ p.createdAt | date: 'd MMM yyyy' }}</td>
                  <td>{{ p.lastUsedAt ? (p.lastUsedAt | date: 'd MMM yyyy, HH:mm') : 'Never' }}</td>
                  <td>
                    <div class="actions">
                      @if (confirming() === p.credentialId) {
                        <button class="button button--danger" type="button" (click)="remove(p)" [disabled]="busy()">Yes, remove</button>
                        <button class="button button--quiet" type="button" (click)="confirming.set(null)" [disabled]="busy()">Keep</button>
                      } @else {
                        <button class="button button--quiet" type="button" (click)="confirming.set(p.credentialId)" [disabled]="busy()">Remove</button>
                      }
                    </div>
                    @if (rowNotes()[p.credentialId]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <p class="empty">No passkeys yet.</p>
        }
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else {
        <p class="empty">Loading…</p>
      }

      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }

      @if (supported) {
        <div class="row row--2">
          <label class="field">
            <span class="field__label">Name <em>"work laptop", "yubikey"; up to {{ nameMax }} characters</em></span>
            <input class="input" type="text" [attr.maxlength]="nameMax" [value]="name()" (input)="name.set(asInput($event).value)" placeholder="Passkey" />
          </label>
        </div>
        <div class="actions">
          <button class="button" type="button" (click)="add()" [disabled]="busy()">{{ busy() ? 'Waiting for the device…' : 'Add a passkey on this device' }}</button>
        </div>
      } @else {
        <p class="note">This browser cannot create passkeys. Open the admin in a current browser on the device you want to add.</p>
      }
    </section>
  `
})
export class PasskeysPanel {
  private readonly api = inject(AccountApi);

  readonly supported = passkeysSupported();
  readonly nameMax = NAME_MAX;

  readonly items = signal<PasskeyItem[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly name = signal('');
  readonly busy = signal(false);
  readonly confirming = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  readonly done = signal<string | null>(null);
  readonly rowNotes = signal<Record<string, string>>({});

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loadError.set(null);
    try {
      this.items.set(await firstValueFrom(this.api.passkeys()));
    } catch (e) {
      const p = e as ApiProblem;
      this.items.set(null);
      this.loadError.set(p.detail || p.title || 'The passkeys could not be read.');
    }
  }

  async add(): Promise<void> {
    if (this.busy()) return;
    const name = this.name().trim();
    if (name.length > NAME_MAX) { this.problem.set(`A passkey name is at most ${NAME_MAX} characters.`); return; }
    this.busy.set(true);
    this.problem.set(null);
    this.done.set(null);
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
      this.name.set('');
      this.done.set('Passkey added. The sign-in page can use it now.');
      await this.load();
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The passkey was not added.');
    } finally {
      this.busy.set(false);
    }
  }

  async remove(p: PasskeyItem): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.rowNotes.update(n => ({ ...n, [p.credentialId]: '' }));
    try {
      await firstValueFrom(this.api.removePasskey(p.credentialId));
      this.confirming.set(null);
      this.done.set(`"${p.name}" removed. That device is signed out.`);
      await this.load();
    } catch (e) {
      const problem = e as ApiProblem;
      this.rowNotes.update(n => ({ ...n, [p.credentialId]: problem.detail || problem.title || 'Not removed.' }));
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
