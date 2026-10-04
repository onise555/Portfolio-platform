import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { CHANNELS, NOTIFICATION_KINDS, NotificationSettings, SUPPRESSION_REASONS, Suppression, SystemApi, URGENCIES } from './system-api';

/** One kind's rule as the owner edits it: every kind has a row, set or not. */
interface Rule { kind: string; set: boolean; channels: string[]; quietFrom: string; quietTo: string; minimumUrgency: string }

const KIND_WORDS: Record<string, string> = {
  NewFeedback: 'A reference or a comment arrives',
  HighIntentVisitor: 'A visitor reads like a lead',
  ShareLinkOpened: 'A share link is opened',
  CvRequested: 'The CV is downloaded',
  ChatHandoff: 'The assistant hands a visitor over',
  BuildFailed: 'The build fails',
  LinkRotted: 'A link on the site has died',
  WeeklyDigest: 'The week, every Monday'
};

/**
 * Where the owner is told things, and about what. The channels first: a Telegram chat, a phone
 * for SMS, the browsers that asked for push. Then one rule per kind of event - which channels,
 * the hours it should wait, the urgency below which it stays quiet; high urgency ignores quiet
 * hours by design, the API says. Last, the addresses this system has stopped writing to.
 */
@Component({
  selector: 'folio-admin-notifications',
  imports: [DatePipe, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Notifications</h1>
          <p class="screen__lead">Where you are told, and about what. A channel that is not connected is left out of routing rather than attempted.</p>
        </div>
      </header>

      <folio-remote-note [remote]="settings()" what="your settings" (retry)="reload()" />
      @if (ready(settings()); as s) {
        <div class="row row--2">
          <section class="panel">
            <h2 class="panel__title">Telegram</h2>
            @if (s.telegramChatId) {
              <p class="note note--ok">Connected to chat <code>{{ s.telegramChatId }}</code>. Approve, reject and reply to feedback from there.</p>
              <div class="actions">
                <button class="button button--danger" type="button" (click)="clearTelegram()" [disabled]="busy()">Disconnect</button>
              </div>
            } @else {
              <p class="note">Message the bot once, then put the chat id it reports here.</p>
              <label class="field">
                <span class="field__label">Chat id</span>
                <input class="input" [value]="telegram()" (input)="telegram.set(val($event))" inputmode="numeric" autocomplete="off" />
              </label>
              <div class="actions">
                <button class="button" type="button" (click)="setTelegram()" [disabled]="busy() || !telegram().trim()">Connect</button>
              </div>
            }
            @if (notes()['telegram']; as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
          </section>

          <section class="panel">
            <h2 class="panel__title">SMS</h2>
            @if (s.phoneNumber) {
              <p class="note note--ok">Texts go to <code>{{ s.phoneNumber }}</code>.</p>
              <div class="actions">
                <button class="button button--danger" type="button" (click)="clearPhone()" [disabled]="busy()">Remove number</button>
              </div>
            } @else {
              <p class="note">International form, with the country code: +995 5XX XXX XXX.</p>
              <label class="field">
                <span class="field__label">Phone number</span>
                <input class="input" [value]="phone()" (input)="phone.set(val($event))" type="tel" autocomplete="tel" />
              </label>
              <div class="actions">
                <button class="button" type="button" (click)="setPhone()" [disabled]="busy() || !phone().trim()">Save number</button>
              </div>
            }
            @if (notes()['phone']; as n) { <p class="note note--bad" role="alert">{{ n }}</p> }
          </section>
        </div>

        <section class="panel">
          <h2 class="panel__title">Browser push</h2>
          @if (s.pushSubscriptions.length) {
            <table class="table">
              <thead><tr><th>Endpoint</th><th>Added</th><th></th></tr></thead>
              <tbody>
                @for (p of s.pushSubscriptions; track p.id) {
                  <tr>
                    <td class="mono">{{ host(p.endpoint) }}</td>
                    <td>{{ p.addedAt | date: 'd MMM yyyy, HH:mm' }}</td>
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="removePush(p.id)" [disabled]="busy()">Remove</button>
                      @if (notes()['push:' + p.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">No browser has subscribed. A subscription needs the server's VAPID public key, which this API does not publish; subscriptions arrive from the site when it is configured, and are listed and removed here.</p>
          }
        </section>

        <section class="panel">
          <h2 class="panel__title">What to tell you, and where</h2>
          <p class="note">One rule per kind. Quiet hours are in the site's time zone; a high-urgency notice ignores them. Nothing is routed for a kind without a rule.</p>
          <div class="rules">
            @for (r of rules(); track r.kind) {
              <div class="rule" [class.rule--off]="!r.set">
                <div class="rule__head">
                  <strong>{{ words(r.kind) }}</strong>
                  <span class="note">{{ r.kind }}@if (!r.set) { · not set }</span>
                </div>
                <div class="rule__channels" role="group" [attr.aria-label]="'Channels for ' + r.kind">
                  @for (c of channels; track c) {
                    <label class="check">
                      <input type="checkbox" [checked]="r.channels.includes(c)" (change)="toggleChannel(r.kind, c)" />
                      {{ c === 'Sms' ? 'SMS' : c === 'WebPush' ? 'Push' : c }}
                    </label>
                  }
                </div>
                <div class="rule__when">
                  <label class="field">
                    <span class="field__label">Quiet from</span>
                    <input class="input" type="time" [value]="r.quietFrom" (input)="patch(r.kind, { quietFrom: val($event) })" />
                  </label>
                  <label class="field">
                    <span class="field__label">to</span>
                    <input class="input" type="time" [value]="r.quietTo" (input)="patch(r.kind, { quietTo: val($event) })" />
                  </label>
                  <label class="field">
                    <span class="field__label">At least</span>
                    <select class="input" [value]="r.minimumUrgency" (change)="patch(r.kind, { minimumUrgency: val($event) })">
                      @for (u of urgencies; track u) { <option [value]="u" [selected]="u === r.minimumUrgency">{{ u }}</option> }
                    </select>
                  </label>
                </div>
                <div class="actions">
                  <button class="button" type="button" (click)="saveRule(r)" [disabled]="busy()">Save</button>
                  <button class="button button--quiet" type="button" (click)="clearRule(r)" [disabled]="busy() || !r.set">Clear</button>
                  @if (notes()['rule:' + r.kind]; as n) { <span class="note" [class.note--bad]="n !== 'Saved.' && n !== 'Cleared.'" [class.note--ok]="n === 'Saved.' || n === 'Cleared.'" role="status">{{ n }}</span> }
                </div>
              </div>
            }
          </div>
        </section>
      }

      <section class="panel">
        <h2 class="panel__title">Email suppressions</h2>
        <p class="note">Addresses this system has stopped writing to, and why. A complaint cannot be lifted; that signal is the one that must stick.</p>
        <folio-remote-note [remote]="suppressions()" what="the list" (retry)="reloadSuppressions()" />
        @if (ready(suppressions()); as list) {
          @if (list.length) {
            <table class="table">
              <thead><tr><th>Address</th><th>Reason</th><th>Since</th><th>Until</th><th></th></tr></thead>
              <tbody>
                @for (x of list; track x.address) {
                  <tr>
                    <td>{{ x.address }}@if (x.detail) {<br /><small class="note">{{ x.detail }}</small>}</td>
                    <td><span class="state" [class.state--published]="x.isActive">{{ x.reason }}</span></td>
                    <td>{{ x.suppressedAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ !x.isActive ? 'lifted' : x.expiresAt ? (x.expiresAt | date: 'd MMM yyyy') : 'for good' }}</td>
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="lift(x)" [disabled]="busy() || !x.isActive || x.reason === 'Complaint'">Lift</button>
                      @if (notes()['sup:' + x.address]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">Nobody is suppressed.</p>
          }
        }
        <form class="row row--3" (submit)="addSuppression($event)">
          <label class="field">
            <span class="field__label">Address</span>
            <input class="input" type="email" [value]="newAddress()" (input)="newAddress.set(val($event))" required />
          </label>
          <label class="field">
            <span class="field__label">Reason</span>
            <select class="input" [value]="newReason()" (change)="newReason.set(val($event))">
              @for (r of reasons; track r) { <option [value]="r">{{ r }}</option> }
            </select>
          </label>
          <label class="field">
            <span class="field__label">Detail <em>optional</em></span>
            <input class="input" [value]="newDetail()" (input)="newDetail.set(val($event))" />
          </label>
        </form>
        <div class="actions">
          <button class="button" type="button" (click)="addSuppression()" [disabled]="busy() || !newAddress().trim()">Suppress</button>
          @if (notes()['sup:new']; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
        </div>
      </section>
    </div>
  `,
  styles: `
    .mono { font-family: var(--folio-font-mono); font-size: var(--folio-step--1); overflow-wrap: anywhere; }
    code { font-family: var(--folio-font-mono); font-size: 0.95em; }
    .rules { display: grid; gap: var(--folio-space-3); }
    .rule { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .rule--off { background: color-mix(in oklab, var(--folio-text) 3%, transparent); }
    .rule__head { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: baseline; justify-content: space-between; }
    .rule__channels { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); }
    .rule__when { display: grid; gap: var(--folio-space-2); grid-template-columns: repeat(auto-fit, minmax(8rem, 1fr)); max-inline-size: 32rem; }
    .check { min-block-size: 44px; }
    .check input { inline-size: 18px; block-size: 18px; }
    .check:has(input:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Notifications {
  private readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);
  private readonly portfolioId = this.session.portfolio()?.id ?? '';

  readonly channels = CHANNELS;
  readonly urgencies = URGENCIES;
  readonly reasons = SUPPRESSION_REASONS;
  readonly ready = ready;

  readonly settings = signal<Remote<NotificationSettings>>(loading);
  readonly suppressions = signal<Remote<Suppression[]>>(loading);
  readonly busy = signal(false);
  readonly notes = signal<Record<string, string>>({});

  readonly telegram = signal('');
  readonly phone = signal('');
  /** The rows under edit: seeded from the server, then the owner's. */
  private readonly edits = signal<Record<string, Rule>>({});
  readonly rules = computed<Rule[]>(() => {
    const s = ready(this.settings());
    const edits = this.edits();
    return NOTIFICATION_KINDS.map(kind => edits[kind] ?? fromServer(kind, s?.preferences.find(p => p.kind === kind)));
  });

  readonly newAddress = signal('');
  readonly newReason = signal<string>('HardBounce');
  readonly newDetail = signal('');

  constructor() {
    this.reload();
    this.reloadSuppressions();
  }

  reload(): void {
    this.edits.set({});
    void load(this.settings, this.api.notifications(this.portfolioId));
  }
  reloadSuppressions(): void {
    void load(this.suppressions, this.api.suppressions());
  }

  words(kind: string): string { return KIND_WORDS[kind] ?? kind; }
  host(endpoint: string): string {
    try { return new URL(endpoint).host + '…'; } catch { return endpoint; }
  }
  val(e: Event): string { return (e.target as HTMLInputElement).value; }

  // --- channels -------------------------------------------------------------------------------

  setTelegram(): Promise<boolean> { return this.act('telegram', () => this.api.setTelegram(this.portfolioId, this.telegram().trim()), true); }
  clearTelegram(): Promise<boolean> { return this.act('telegram', () => this.api.clearTelegram(this.portfolioId), true); }
  setPhone(): Promise<boolean> { return this.act('phone', () => this.api.setPhone(this.portfolioId, this.phone().trim()), true); }
  clearPhone(): Promise<boolean> { return this.act('phone', () => this.api.clearPhone(this.portfolioId), true); }
  removePush(id: string): Promise<boolean> { return this.act('push:' + id, () => this.api.removePushSubscription(this.portfolioId, id), true); }

  // --- rules ----------------------------------------------------------------------------------

  patch(kind: string, change: Partial<Rule>): void {
    const current = this.rules().find(r => r.kind === kind)!;
    this.edits.update(e => ({ ...e, [kind]: { ...current, ...change } }));
  }
  toggleChannel(kind: string, channel: string): void {
    const current = this.rules().find(r => r.kind === kind)!;
    const channels = current.channels.includes(channel) ? current.channels.filter(c => c !== channel) : [...current.channels, channel];
    this.patch(kind, { channels });
  }
  async saveRule(r: Rule): Promise<void> {
    const body = {
      channels: r.channels,
      quietFrom: r.quietFrom || null,
      quietTo: r.quietTo || null,
      minimumUrgency: r.minimumUrgency
    };
    const done = await this.act('rule:' + r.kind, () => this.api.setPreference(this.portfolioId, r.kind, body), false);
    if (done) {
      this.edits.update(e => { const { [r.kind]: _, ...rest } = e; return rest; });
      await load(this.settings, this.api.notifications(this.portfolioId));
      this.note('rule:' + r.kind, 'Saved.');
    }
  }
  async clearRule(r: Rule): Promise<void> {
    const done = await this.act('rule:' + r.kind, () => this.api.clearPreference(this.portfolioId, r.kind), false);
    if (done) {
      this.edits.update(e => { const { [r.kind]: _, ...rest } = e; return rest; });
      await load(this.settings, this.api.notifications(this.portfolioId));
      this.note('rule:' + r.kind, 'Cleared.');
    }
  }

  // --- suppressions ---------------------------------------------------------------------------

  async addSuppression(e?: Event): Promise<void> {
    e?.preventDefault();
    const done = await this.act('sup:new', () => this.api.addSuppression({ address: this.newAddress().trim(), reason: this.newReason(), detail: this.newDetail().trim() || null }), false);
    if (done) { this.newAddress.set(''); this.newDetail.set(''); this.reloadSuppressions(); }
  }
  async lift(x: Suppression): Promise<void> {
    const done = await this.act('sup:' + x.address, () => this.api.liftSuppression(x.address), false);
    if (done) this.reloadSuppressions();
  }

  // --- plumbing -------------------------------------------------------------------------------

  /** Runs one write; the refusal lands beside the thing refused, under `key`. */
  private async act(key: string, call: () => ReturnType<SystemApi['clearTelegram']>, reloadAfter: boolean): Promise<boolean> {
    this.busy.set(true);
    this.note(key, '');
    try {
      await firstValueFrom(call());
      if (reloadAfter) await load(this.settings, this.api.notifications(this.portfolioId));
      return true;
    } catch (err) {
      this.note(key, say(err));
      return false;
    } finally {
      this.busy.set(false);
    }
  }
  private note(key: string, text: string): void {
    this.notes.update(n => ({ ...n, [key]: text }));
  }
}

function fromServer(kind: string, p: NotificationSettings['preferences'][number] | undefined): Rule {
  return {
    kind,
    set: p !== undefined,
    channels: p?.channels ?? [],
    quietFrom: (p?.quietFrom ?? '').slice(0, 5),
    quietTo: (p?.quietTo ?? '').slice(0, 5),
    minimumUrgency: p?.minimumUrgency ?? 'Low'
  };
}
