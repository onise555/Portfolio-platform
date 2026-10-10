import { AdminConfirm } from '../shared/confirm';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Icon } from 'design';
import { dayWords } from '../shared/ago';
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
 * As the sheet draws them: a row per passkey - its name, when it was added and last used ("Added
 * 2 Sep · last used today") - with rename and remove as icon buttons, and "Add a passkey" under the
 * list. Adding is the two-call ceremony - begin hands back options and an opaque handle, the
 * browser asks the device, complete hands the device's answer back with the handle and a name.
 * The name is this browser and system ("Chrome on Windows"), because "Passkey" three times is a
 * list nobody can prune; renaming happens in the row and ends no session. Removing asks first, and
 * the API rotates the security stamp: every other session ends, so a lost device is signed out
 * while this one is not.
 *
 * Every message belongs to the last action: starting another clears it. On a browser without
 * WebAuthn the list still shows, renames and removes; only adding is unavailable, and it says so.
 */
@Component({
  selector: 'folio-account-passkeys',
  imports: [DatePipe, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <section class="panel" aria-labelledby="passkeys-title">
      <div class="fset__h"><h2 class="fset__t" id="passkeys-title">Passkeys</h2><span class="fset__a">Sign in without a password</span></div>

      @if (items(); as list) {
        @if (list.length) {
          <div class="act">
            @for (p of list; track p.credentialId) {
              <div class="act__r">
                <span class="act__t" aria-hidden="true"><folio-icon name="key" /></span>
                @if (renaming() === p.credentialId) {
                  <div class="act__w pk__rename">
                    <input class="input" type="text" [attr.maxlength]="nameMax" aria-label="New name for this passkey" autofocus
                           [value]="newName()" (input)="newName.set(asInput($event).value)" (keydown.enter)="rename(p)" (keydown.escape)="renaming.set(null)" />
                  </div>
                  <span class="act__e">
                    <button class="button button--small" type="button" (click)="rename(p)" [disabled]="busy()">{{ busy() ? 'Saving…' : 'Save' }}</button>
                    <button class="button button--quiet button--small" type="button" (click)="renaming.set(null)" [disabled]="busy()">Cancel</button>
                  </span>
                } @else {
                  <div class="act__w"><b>{{ p.name }}</b>
                    <span [attr.title]="'Added ' + (p.createdAt | date: 'd MMM yyyy, HH:mm') + (p.lastUsedAt ? ', last used ' + (p.lastUsedAt | date: 'd MMM yyyy, HH:mm') : '')">Added {{ p.createdAt | date: 'd MMM' }} · {{ p.lastUsedAt ? 'last used ' + used(p.lastUsedAt) : 'not used yet' }}</span>
                    @if (rowNotes()[p.credentialId]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                  </div>
                  <span class="act__e">
                    <button class="ibtn" type="button" (click)="startRename(p)" [disabled]="busy()" [attr.aria-label]="'Rename ' + p.name"><folio-icon name="settings" /></button>
                    <button class="ibtn ibtn--danger" type="button" (click)="askRemove(p)" [disabled]="busy()" [attr.aria-label]="'Remove ' + p.name"><folio-icon name="trash" /></button>
                  </span>
                }
              </div>
            }
          </div>
        } @else {
          <p class="act__none">No passkeys yet. Add one on this device: it is the safest way in, and it still works if the password is forgotten.</p>
        }
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet button--small" type="button" (click)="load()">Try again</button></div>
      } @else {
        <div class="act__skel" role="status" aria-label="Reading your passkeys"><span class="skeleton"></span></div>
      }

      @if (supported) {
        <div class="actions">
          <button class="button button--quiet button--small" type="button" (click)="add()" [disabled]="busy()" [attr.aria-busy]="adding() || null">
            @if (!adding()) { <folio-icon name="plus" /> }{{ adding() ? 'Waiting for the device…' : 'Add a passkey' }}</button>
        </div>
      } @else {
        <p class="field__help">This browser cannot make passkeys. Open the admin in a current browser on the device you want to add.</p>
      }
      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      @if (done(); as d) { <p class="note note--ok" role="status">{{ d }}</p> }
      <p class="field__help">Removing one signs out every other session; this one stays.</p>
    </section>
  `,
  styles: `
    .pk__rename .input { min-block-size: var(--admin-control-small); block-size: var(--admin-control-small); }
  `
})
export class PasskeysPanel {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(AccountApi);
  private readonly access = inject(AccountAccess);

  readonly supported = passkeysSupported();
  readonly nameMax = NAME_MAX;

  readonly items = signal<PasskeyItem[] | null>(null);
  readonly used = dayWords;
  readonly loadError = signal<string | null>(null);
  readonly name = signal(deviceName());
  readonly busy = signal(false);
  readonly adding = signal(false);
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
    this.newName.set(p.name);
    this.renaming.set(p.credentialId);
  }

    async askRemove(p: PasskeyItem): Promise<void> {
    this.clearMessages();
    this.renaming.set(null);
    const yes = await this.dialog.ask({
      title: `Remove “${p.name}”?`,
      text: 'It no longer signs you in, and every other session of this account is signed out.',
      yes: 'Remove', danger: true
    });
    if (yes) await this.remove(p);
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
