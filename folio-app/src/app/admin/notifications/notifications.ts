import { AdminConfirm } from '../shared/confirm';
import { Icon, IconName } from 'design';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { encodeQr, qrPath } from '../account/qr';
import { AdminSession } from '../admin-session';
import { SiteApi } from '../site/site-api';
import { unsavedGuard } from '../shared/unsaved';
import {
  Integrations, NotificationPreference, NotificationSettings, NotificationsApi, PushSubscriptionRow, Suppression, TelegramLink, TelegramWebhook
} from './notifications-api';
import { AdminEnums } from '../shared/enums';
import { AccountAccess } from '../account/account-access';
import { OutboxMessage, SystemApi, eventName } from '../system/system-api';

type Note = { text: string; bad: boolean };
type Urgency = 'Low' | 'Normal' | 'High';
type StepState = 'done' | 'todo' | 'blocked';

/** The four channels, in the order the domain declares them. The names are the API's. */
const CHANNELS = [
  { key: 'Telegram', label: 'Telegram' },
  { key: 'Email', label: 'Email' },
  { key: 'Sms', label: 'SMS' },
  { key: 'WebPush', label: 'Web push' }
] as const;

const URGENCIES: readonly Urgency[] = ['Low', 'Normal', 'High'];

/**
 * Every kind the domain can raise, what raises it, and the one urgency its handler raises it at.
 * The kinds themselves are the domain's (`/public/enums`); this catalogue says what each means. A
 * kind the domain has and this does not describe is still shown, under its own name.
 */
const KINDS: readonly { kind: string; label: string; when: string; urgency: Urgency }[] = [
  { kind: 'NewFeedback', label: 'New feedback', urgency: 'Normal',
    when: 'A visitor leaves feedback. On Telegram it carries Approve, Reject and Reply buttons.' },
  { kind: 'HighIntentVisitor', label: 'Visitor reading closely', urgency: 'Normal',
    when: 'A visit crosses the high-interest mark - time, case studies, a CV download - once per visit, while they are still there.' },
  { kind: 'ShareLinkOpened', label: 'Share link opened', urgency: 'Low',
    when: 'Someone opens a share link you sent them.' },
  { kind: 'CvRequested', label: 'CV requested', urgency: 'Normal',
    when: 'Someone asks for the CV and is sent the signed link; the message says who.' },
  { kind: 'ChatHandoff', label: 'Assistant handoff', urgency: 'Normal',
    when: 'A visitor asks the assistant for a person; the message says who and what.' },
  { kind: 'BuildFailed', label: 'Build failed', urgency: 'High',
    when: 'A build of the site fails; the message links the run. Sent even during quiet hours.' },
  { kind: 'LinkRotted', label: 'Link stopped answering', urgency: 'Normal',
    when: 'A link the portfolio points at stops answering; the message says where it is.' },
  { kind: 'WeeklyDigest', label: 'Weekly digest', urgency: 'Low',
    when: 'Every Monday: the week\'s visits, the top source and the top page.' },
  { kind: 'NewDeviceSignIn', label: 'Sign-ins from a new device', urgency: 'High',
    when: 'Your account signs in from a browser it has not used before, or not for three months; the message says where. On Telegram it carries "Not me - sign it out". Sent even during quiet hours.' }
];

/** Why an address stops being written to - the domain's five reasons, with what each means. */
const REASONS = [
  { key: 'Manual', label: 'Blocked by hand', help: 'You chose not to write to this address. Can be lifted.' },
  { key: 'Unsubscribed', label: 'Unsubscribed', help: 'They asked not to be written to. Can be lifted.' },
  { key: 'HardBounce', label: 'Hard bounce', help: 'The address does not exist. Permanent until lifted.' },
  { key: 'SoftBounce', label: 'Soft bounce', help: 'A full mailbox or a server briefly down. Clears itself after 7 days; a second one makes it hard.' },
  { key: 'Complaint', label: 'Spam complaint', help: 'They reported the mail as spam. Permanent: it can never be lifted.' }
] as const;

const E164 = /^\+[1-9][0-9]{1,14}$/;
const MAX_PHONE = 16;
const MAX_PUSH = 10;
const MAX_DETAIL = 500;

interface RowDraft { channels: string[]; floor: string; quietFrom: string; quietTo: string }

/** The service worker that shows a push and opens the admin on a click; it serves nothing else. */
const WORKER = { url: '/sw.js', scope: '/admin/' } as const;

/** How often the screen asks whether the chat has arrived, while a link is open. */
const POLL_MS = 3000;

/**
 * Where the site reaches the owner, and what it tells them about.
 *
 * Telegram is one guided path with each step's state read live: the bot and its webhook secret
 * on the server (set by whoever runs it - System › Integrations says how), the site's public
 * address (Site settings), Telegram told where to deliver (one button), then the owner's chat
 * connected by a one-time link shown as a QR code. Connecting is offered only once the webhook
 * is registered, because before that the Start press never reaches the site. Nobody copies a
 * chat id.
 *
 * Email and SMS say plainly when the server cannot send on them; web push subscribes a browser
 * with the server's own key through the admin's service worker, registered when it is missing.
 * A channel without its address is dropped from routing rather than attempted, so each column of
 * "What to tell me about" says when its channel cannot carry anything yet. A tick saves at once;
 * unticking the last channel turns the kind off, so that one asks first. Quiet hours are judged
 * in the site's time zone, which is shown, and only save once both ends are given.
 *
 * Above that table, beside the channels, the sheet's simple form of it (section 18, "What you get
 * told about"): one switch per notice. On sends it by the connected Telegram and email - or the
 * one channel that is connected - and off turns it off; the table, folded under them, is where a
 * notice is sent by a particular channel or held back for quiet hours.
 *
 * The list of addresses the site no longer emails belongs to the whole installation, not to
 * this portfolio; it is kept at the foot of the page, folded, until it moves to System › Delivery.
 */
@Component({
  selector: 'folio-admin-notifications',
  imports: [DatePipe, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Notifications</h1>
          <p class="screen__lead">Where the site reaches you when something happens, and what it tells you about.</p>
        </div>
      </header>

      @if (note('load'); as n) {
        <p class="note note--bad" role="alert">{{ n.text }} <button class="button button--quiet" type="button" (click)="reload()">Try again</button></p>
      }

      <div class="n-top">
      <!-- The channels at a glance: where it reaches you, and a test on each --------------- -->
      <section class="panel" aria-labelledby="n-test">
        <div class="ch__h"><h2 class="panel__title" id="n-test">Channels</h2><span class="ch__aside">A test is a short notice, sent now</span></div>
        <div class="ch">
          @for (c of channels; track c.key) {
            <div class="ch__row">
              <span class="ch__t" aria-hidden="true"><folio-icon [name]="channelIcon(c.key)" /></span>
              <div class="ch__w"><b>{{ c.label }}</b><span>{{ channelLine(c.key) }}</span>
                @if (note('test:' + c.key); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }</div>
              <div class="ch__a">
                @if (carries(c.key)) {
                  <button class="button button--quiet button--small" type="button" (click)="sendTest(c.key)" [disabled]="busy() === 'test:' + c.key">{{ busy() === 'test:' + c.key ? 'Sending…' : 'Send a test' }}</button>
                } @else {
                  <button class="button button--quiet button--small" type="button" (click)="setUp(c.key)">Set it up</button>
                }
              </div>
            </div>
          }
        </div>
      </section>

      <!-- What you get told about: a switch a notice ---------------------------------------- -->
      <section class="panel" aria-labelledby="n-told">
        <h2 class="panel__title" id="n-told">What you get told about</h2>
        @if (settings()) {
          <div class="sws">
            @for (r of rows(); track r.kind) {
              <div class="sws__row">
                <label class="sw">
                  <input type="checkbox" role="switch" [checked]="r.draft.channels.length > 0" (change)="flip(r.kind, $event)"
                         [disabled]="busy() === 'kind:' + r.kind" />
                  <i aria-hidden="true"></i><span>{{ r.label }}</span>
                </label>
                @if (r.silenced) {
                  <button class="lnk lnk--bad" type="button" (click)="unmute(r.kind)" [disabled]="busy() === 'kind:' + r.kind">An older setting mutes it - turn it back on</button>
                }
                @if (note('kind:' + r.kind); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
              </div>
            }
          </div>
        } @else if (!note('load')) {
          <span class="skeleton ch__skel"></span>
        }
      </section>
      </div>

      <!-- Each notice by channel, and quiet hours ------------------------------------------ -->
      <details class="panel n-more" aria-labelledby="n-kinds">
        <summary class="panel__title" id="n-kinds">Each notice, channel by channel, and quiet hours</summary>
        <p class="field__help">
          Tick where each kind of notice should reach you; a kind with nothing ticked is not sent. During <strong>quiet hours</strong> a kind is held back,
          except a failed build. Quiet hours are in the site’s time zone,
          @if (timeZone(); as tz) { <strong>{{ tz }}</strong> } @else { as set in Site settings }
          (<a routerLink="/admin/site">change it</a>).
        </p>

        @if (settings(); as s) {
          <div class="grid-wrap">
            <table class="table grid">
              <thead>
                <tr>
                  <th scope="col">Notice</th>
                  @for (c of channels; track c.key) {
                    <th scope="col" class="grid__ch">{{ c.label }}
                      @if (!carries(c.key)) { <br /><small class="note note--bad">{{ serverReady(c.key) === false ? 'not on the server' : 'not connected' }}</small> }
                    </th>
                  }
                  <th scope="col">Quiet hours</th>
                </tr>
              </thead>
              <tbody>
                @for (r of rows(); track r.kind) {
                  <tr>
                    <th scope="row" class="grid__kind">
                      <span class="grid__label">{{ r.label }}</span>
                      @if (r.when) { <span class="field__help">{{ r.when }}</span> }
                      @if (r.kind === 'WeeklyDigest') { <a class="field__help" routerLink="/admin/studio/copilot">See this week’s digest</a> }
                    </th>
                    @for (c of channels; track c.key) {
                      <td class="grid__ch">
                        <input type="checkbox" class="grid__tick" [checked]="r.draft.channels.includes(c.key)" (change)="toggle(r.kind, c.key, $event)"
                          [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' by ' + c.label" />
                      </td>
                    }
                    <td>
                      <div class="quiet">
                        <input class="input" type="time" [value]="r.draft.quietFrom" (change)="setQuiet(r.kind, 'quietFrom', asInput($event).value)"
                          [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' quiet from'" />
                        <span aria-hidden="true">–</span>
                        <input class="input" type="time" [value]="r.draft.quietTo" (change)="setQuiet(r.kind, 'quietTo', asInput($event).value)"
                          [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' quiet to'" />
                      </div>
                    </td>
                  </tr>
                  @if (note('kind:' + r.kind) || r.silenced) {
                    <tr class="grid__more">
                      <td [attr.colspan]="channels.length + 2">
                        <div class="actions">
                          
                          @if (r.silenced) {
                            <span class="note note--bad">An older setting mutes this notice even though channels are ticked.</span>
                            <button class="button button--quiet" type="button" (click)="unmute(r.kind)" [disabled]="busy() === 'kind:' + r.kind">Turn it back on</button>
                          }
                          @if (note('kind:' + r.kind); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
                        </div>
                      </td>
                    </tr>
                  }
                }
              </tbody>
            </table>
          </div>
        } @else if (!note('load')) {
          <p class="empty">Loading…</p>
        }
      </details>

      <!-- Suppressions --------------------------------------------------------------------- -->
      @if (admin()) {
        <!-- What was sent lately: the outbox's newest, a stopped one with its retry -------------- -->
        <section class="panel" aria-labelledby="n-delivery">
          <div class="ch__h"><h2 class="panel__title" id="n-delivery">Delivery</h2><a class="lnk" routerLink="/admin/system/outbox">All of it <folio-icon name="arrow" /></a></div>
          @if (sent(); as list) {
            @if (list.length) {
              <table class="table table--bare">
                <thead><tr><th class="num">When</th><th>What</th><th>Status</th><th><span class="visually-hidden">Retry</span></th></tr></thead>
                <tbody>
                  @for (m of list; track m.messageId) {
                    <tr>
                      <td class="num">{{ m.occurredAt | date: 'd MMM, HH:mm' }}</td>
                      <td>{{ eventName(m.type) }}@if (m.lastError) { <br /><small class="note">{{ errorWords(m.lastError) }}</small> }</td>
                      <td><span [class]="'state ' + deliveryClass(m)">{{ deliveryLabel(m) }}</span></td>
                      <td>@if (m.parkedAt) { <button class="button button--quiet button--small" type="button" (click)="retryDelivery(m.messageId)" [disabled]="busy() === 'retry:' + m.messageId"><folio-icon name="refresh" />Retry</button> }</td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="note">Nothing has been sent yet.</p>
            }
            <p class="field__help">A stopped notice waits for its Retry.@if (suppressions(); as x) { Addresses the site no longer emails: {{ x.length }} · <a class="lnk" href="#n-supp" (click)="openSupp($event)">manage</a> }</p>
          } @else {
            <span class="skeleton ch__skel"></span>
          }
        </section>
      }

      <h2 class="setup__h">Setting up the channels</h2>
      <!-- Telegram ------------------------------------------------------------------------- -->
      <section class="panel" id="setup-telegram" aria-labelledby="n-telegram">
        <div class="screen__head">
          <h2 class="panel__title" id="n-telegram">Telegram</h2>
          @if (settings(); as s) { <span class="state" [class.state--published]="!!s.telegramChatId">{{ s.telegramChatId ? 'Connected' : 'Not connected' }}</span> }
        </div>
        <p class="field__help">Notices arrive in your Telegram chat, with Approve, Reject and Reply under each piece of feedback. Until a chat is connected, Telegram is left out of every notice rather than attempted.</p>

        @if (!settings() && !note('load')) {
          <p class="empty">Loading…</p>
        } @else if (settings(); as s) {
          <ol class="steps">
            <li class="step" [attr.data-state]="steps().bot">
              <span class="step__mark" aria-hidden="true">{{ mark(steps().bot) }}</span>
              <div class="step__body">
                <p class="step__title">A bot on the server <span class="state" [class.state--published]="steps().bot === 'done'">{{ stateWord(steps().bot) }}</span></p>
                @if (steps().bot !== 'done') {
                  <p class="field__help">The server has no Telegram bot yet. Whoever runs the server creates one with &#64;BotFather and gives the server its token. <a routerLink="/admin/system/integrations">See System › Integrations</a></p>
                }
              </div>
            </li>
            <li class="step" [attr.data-state]="steps().secret">
              <span class="step__mark" aria-hidden="true">{{ mark(steps().secret) }}</span>
              <div class="step__body">
                <p class="step__title">A webhook secret on the server <span class="state" [class.state--published]="steps().secret === 'done'">{{ stateWord(steps().secret) }}</span></p>
                @if (steps().secret !== 'done') {
                  <p class="field__help">A long random value the server shares with Telegram, so only Telegram’s deliveries are trusted. Also set by whoever runs the server. <a routerLink="/admin/system/integrations">See System › Integrations</a></p>
                }
              </div>
            </li>
            <li class="step" [attr.data-state]="steps().host">
              <span class="step__mark" aria-hidden="true">{{ mark(steps().host) }}</span>
              <div class="step__body">
                <p class="step__title">The site’s public address <span class="state" [class.state--published]="steps().host === 'done'">{{ stateWord(steps().host) }}</span></p>
                @if (steps().host === 'done') {
                  <p class="field__help">{{ canonicalHost() || webhook()?.expectedUrl }}</p>
                } @else {
                  <p class="field__help">Telegram needs an address on the internet to deliver to. <a routerLink="/admin/site">Set the canonical host in Site settings</a></p>
                }
              </div>
            </li>
            <li class="step" [attr.data-state]="steps().webhook">
              <span class="step__mark" aria-hidden="true">{{ mark(steps().webhook) }}</span>
              <div class="step__body">
                <p class="step__title">Telegram knows where to deliver <span class="state" [class.state--published]="steps().webhook === 'done'">{{ stateWord(steps().webhook) }}</span></p>
                @if (webhookNote(); as w) {
                  <p class="field__help">{{ w }}</p>
                } @else if (webhook(); as w) {
                  @if (steps().webhook === 'done') {
                    <p class="field__help">Telegram delivers to {{ w.registeredUrl }}.@if (w.pendingUpdates) { {{ w.pendingUpdates }} waiting at Telegram. }</p>
                  } @else if (w.registeredUrl) {
                    <p class="field__help">Telegram delivers to {{ w.registeredUrl }}, not to this site ({{ w.expectedUrl || 'no public address yet' }}). Register it again.</p>
                  } @else {
                    <p class="field__help">Telegram has not been told this site’s address yet.</p>
                  }
                  @if (w.lastError) { <p class="note note--bad">Telegram’s last error: {{ w.lastError }}@if (w.lastErrorAt) { , {{ w.lastErrorAt | date: 'd MMM, HH:mm' }} }</p> }
                  @if (steps().bot === 'done' && steps().secret === 'done' && steps().host === 'done') {
                    <div class="actions">
                      <button class="button" [class.button--quiet]="steps().webhook === 'done'" type="button" (click)="registerWebhook()" [disabled]="busy() === 'webhook'">{{ steps().webhook === 'done' ? 'Register it again' : 'Register the webhook' }}</button>
                      @if (note('webhook'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
                    </div>
                  }
                } @else if (steps().bot === 'done') {
                  <p class="field__help">Reading Telegram’s account of it…</p>
                }
              </div>
            </li>
            <li class="step" [attr.data-state]="steps().chat">
              <span class="step__mark" aria-hidden="true">{{ mark(steps().chat) }}</span>
              <div class="step__body">
                <p class="step__title">Your chat <span class="state" [class.state--published]="steps().chat === 'done'">{{ steps().chat === 'done' ? 'Connected' : stateWord(steps().chat) }}</span></p>
                @if (s.telegramChatId) {
                  <p class="field__help">Notices go to the chat that pressed Start. To move them to another chat, connect again from there.</p>
                } @else if (steps().chat === 'blocked') {
                  <p class="field__help">Connecting opens once Telegram knows where to deliver; before that, pressing Start would never reach the site.</p>
                } @else {
                  <p class="field__help">One tap on the phone: scan the code, press <strong>Start</strong>.</p>
                }

                @if (link(); as l) {
                  <div class="link">
                    @if (linkQr(); as q) {
                      <svg class="link__qr" [attr.viewBox]="'0 0 ' + q.size + ' ' + q.size" role="img" aria-label="QR code that opens the bot in Telegram" shape-rendering="crispEdges">
                        <rect [attr.width]="q.size" [attr.height]="q.size" fill="#fff" />
                        <path [attr.d]="q.path" fill="#000" />
                      </svg>
                    }
                    <div class="link__text">
                      <p class="field__help">Scan it with the phone, or open it here, and press <strong>Start</strong> in &#64;{{ l.bot }}. This page notices when a new chat is connected.</p>
                      <div class="actions">
                        <a class="button" [href]="l.url" target="_blank" rel="noopener">Open &#64;{{ l.bot }} in Telegram</a>
                        <button class="button button--quiet" type="button" (click)="checkNow()" [disabled]="busy() === 'telegram'">I pressed Start</button>
                        <button class="button button--quiet" type="button" (click)="stopLinking()">Cancel</button>
                      </div>
                      <p class="note">Waiting for Start… the link works once and runs out at {{ l.expiresAt | date: 'HH:mm' }}.</p>
                    </div>
                  </div>
                }

                <div class="actions">
                  @if (!link() && steps().chat !== 'blocked') {
                    <button class="button" [class.button--quiet]="!!s.telegramChatId" type="button" (click)="startLink()" [disabled]="busy() === 'telegram'">{{ s.telegramChatId ? 'Connect another chat' : 'Connect Telegram' }}</button>
                  }
                  @if (s.telegramChatId) {
                    <button class="button button--danger" type="button" (click)="askDisconnect()" [disabled]="busy() === 'telegram'">Disconnect</button>
                  }
                  @if (note('telegram'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
                </div>

                <details class="byhand">
                  <summary>Connect by chat id instead</summary>
                  <p class="field__help">For when Telegram cannot reach this site yet, so pressing Start never arrives. Send the bot any message, then ask &#64;userinfobot for your chat id, or read it from the bot's getUpdates.</p>
                  <div class="byhand__row">
                    <label class="field"><span class="field__label">Chat id <em>a number, such as 123456789; a group's starts with -100</em></span>
                      <input class="input input--mono" inputmode="numeric" autocomplete="off" spellcheck="false" maxlength="20" [value]="chatId()" (input)="chatId.set(asInput($event).value)" /></label>
                    <button class="button button--quiet" type="button" (click)="connectById()" [disabled]="busy() === 'chatid' || !chatIdValid()">Connect this chat</button>
                  </div>
                  @if (note('chatid'); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                </details>
              </div>
            </li>
          </ol>
        }
      </section>

      <!-- The other channels ---------------------------------------------------------------- -->
      <section class="panel" id="setup-channels" aria-labelledby="n-channels">
        <h2 class="panel__title" id="n-channels">Email, SMS and web push</h2>

        @if (!settings() && !note('load')) {
          <p class="empty">Loading…</p>
        } @else if (settings(); as s) {
          <div class="channel">
            <h3 class="channel__name">Email
              <span class="state" [class.state--published]="serverReady('Email') === true">{{ serverWord('Email', 'Ready') }}</span>
            </h3>
            <p class="field__help">
              @if (email(); as e) { Goes to <strong>{{ e }}</strong>, the address you sign in with. } @else { Goes to the address you sign in with. }
              When Telegram fails, the same notice goes by email in the same pass.
            </p>
            @if (serverReady('Email') === false) {
              <p class="field__help">The server cannot send mail yet, so email is left out. <a routerLink="/admin/system/integrations">See System › Integrations</a></p>
            }
          </div>

          <div class="channel">
            <h3 class="channel__name">SMS
              <span class="state" [class.state--published]="serverReady('Sms') !== false && !!s.phoneNumber">{{ serverReady('Sms') === false ? 'Not configured on the server' : s.phoneNumber ? 'Number set' : 'No number' }}</span>
            </h3>
            @if (serverReady('Sms') === false) {
              <p class="field__help">The server has no SMS gateway, so SMS is left out of every notice. A number saved now is used once it has one. <a routerLink="/admin/system/integrations">See System › Integrations</a></p>
            } @else {
              <p class="field__help">Until a number is set, SMS is left out of every notice rather than attempted.</p>
            }
            <div class="row row--2">
              <label class="field"><span class="field__label">Phone <em>with the country code: +995 555 12 34 56</em></span>
                <input class="input input--mono" type="tel" [value]="phone()" (input)="phone.set(asInput($event).value)" autocomplete="tel" /></label>
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="savePhone()" [disabled]="busy() === 'phone' || !phone().trim() || compactPhone() === (s.phoneNumber ?? '')">Save the number</button>
              @if (s.phoneNumber) {
                <button class="button button--danger" type="button" (click)="askClearPhone()" [disabled]="busy() === 'phone'">Remove the number</button>
              }
              @if (note('phone'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </div>

          <div class="channel">
            <h3 class="channel__name">Web push
              <span class="state" [class.state--published]="s.pushSubscriptions.length > 0">{{ pushSupport() === 'no-key' ? 'Not configured on the server' : s.pushSubscriptions.length + ' of ' + maxPush + ' browsers' }}</span>
            </h3>
            <p class="field__help">Every subscribed browser shows each notice and opens the admin when it is clicked. The notice is encrypted to the browser, so the push service carries it without reading it.</p>
            @if (s.pushSubscriptions.length) {
              <table class="table">
                <thead><tr><th>Browser</th><th>Added</th><th><span class="visually-hidden">Remove</span></th></tr></thead>
                <tbody>
                  @for (p of s.pushSubscriptions; track p.id) {
                    <tr>
                      <td>{{ browserOf(p) }} @if (p.endpoint === currentEndpoint()) { <span class="state state--published">This browser</span> }</td>
                      <td>{{ p.addedAt | date: 'd MMM yyyy, HH:mm' }}</td>
                      <td class="actions">
                        <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="askRemovePush(p)" [disabled]="busy() === 'push:' + p.id" [attr.aria-label]="'Stop notices in ' + browserOf(p)"><folio-icon name="trash" /></button>
                        @if (note('push:' + p.id); as n) { <span class="note note--bad">{{ n.text }}</span> }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="empty">No browser is subscribed, so web push is left out of every notice.</p>
            }

            @switch (pushSupport()) {
              @case ('checking') { <p class="note">Checking this browser…</p> }
              @case ('unsupported') { <p class="note">This browser cannot receive push notifications, so it cannot be subscribed from here.</p> }
              @case ('no-key') { <p class="note">The server has no push keys yet, so no browser can subscribe. <a routerLink="/admin/system/integrations">See System › Integrations</a></p> }
              @default {
                <div class="actions">
                  @if (currentEndpoint() && subscribedHere()) {
                    <span class="note note--ok">This browser is subscribed.</span>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="enablePush()" [disabled]="busy() === 'push' || s.pushSubscriptions.length >= maxPush">Turn on for this browser</button>
                  }
                </div>
              }
            }
            @if (note('push'); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          </div>
        }
      </section>

      <!-- The installation's list, every tenant's visitors in it: the administrator's alone (the API refuses anyone else). -->
      @if (admin()) {
      <details class="panel supp" aria-labelledby="n-supp">
        <summary class="panel__title" id="n-supp">Addresses the site no longer emails <em class="note">for every portfolio on this installation</em></summary>
        <p class="field__help">Addresses nothing here writes to - the CV link included - because they bounced, complained or asked. Writing again to a dead address makes every later mail likelier to land in spam. This list is the installation’s, not this portfolio’s; it belongs with System › Delivery.</p>

        <form class="supp-form" (submit)="suppress($event)" novalidate>
          <div class="row row--3">
            <label class="field"><span class="field__label">Address</span>
              <input class="input" type="email" [value]="suppAddress()" (input)="suppAddress.set(asInput($event).value)" autocomplete="off" required /></label>
            <label class="field"><span class="field__label">Reason</span>
              <select class="input" (change)="suppReason.set(asSelect($event).value)">
                @for (r of reasons; track r.key) { <option [value]="r.key" [selected]="r.key === suppReason()">{{ r.label }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Detail <em>optional</em></span>
              <input class="input" [value]="suppDetail()" (input)="suppDetail.set(asInput($event).value)" [attr.maxlength]="maxDetail" /></label>
          </div>
          <p class="field__help">{{ reasonHelp(suppReason()) }}</p>
          <div class="actions">
            <button class="button" type="submit" [disabled]="busy() === 'suppress' || !suppAddress().trim()">Stop emailing this address</button>
            @if (note('suppress'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </form>

        @if (note('suppressions'); as n) {
          <p class="note note--bad" role="alert">{{ n.text }} <button class="button button--quiet" type="button" (click)="loadSuppressions()">Try again</button></p>
        } @else if (suppressions() === null) {
          <p class="empty">Loading…</p>
        } @else if (suppressions()!.length === 0) {
          <p class="empty">No address is on the list. Every mail the site sends is attempted.</p>
        } @else {
          <div class="grid-wrap">
            <table class="table">
              <thead><tr><th>Address</th><th>Reason</th><th>Since</th><th>Until</th><th>State</th><th><span class="visually-hidden">Lift</span></th></tr></thead>
              <tbody>
                @for (x of suppressions(); track x.address) {
                  <tr>
                    <td>{{ x.address }} @if (x.detail) { <br /><small class="note">{{ x.detail }}</small> }</td>
                    <td>{{ reasonLabel(x.reason) }}</td>
                    <td>{{ x.suppressedAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ x.expiresAt ? (x.expiresAt | date: 'd MMM yyyy') : 'For good' }}</td>
                    <td><span class="state" [class.state--published]="x.isActive">{{ x.isActive ? 'In force' : 'Expired' }}</span></td>
                    <td class="actions">
                      @if (x.isActive && x.reason !== 'Complaint') {
                        <button class="button button--quiet button--small" type="button" (click)="askLift(x)" [disabled]="busy() === 'lift:' + x.address">Lift</button>
                      } @else if (x.reason === 'Complaint') {
                        <small class="note">Cannot be lifted</small>
                      }
                      @if (note('lift:' + x.address); as n) { <span class="note note--bad">{{ n.text }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </details>
      }
    </div>
  `,
  styles: `
    /* The channels and the switches side by side (the sheet, section 18), stacked when narrow. */
    .n-top { display: grid; gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .n-top { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } }
    .sws { display: grid; gap: 14px; }
    .sws__row { display: grid; gap: 2px; justify-items: start; }
    .sw { position: relative; display: inline-flex; align-items: center; gap: 10px; min-block-size: 22px; font-size: 14.5px; color: var(--folio-text-title); cursor: pointer; }
    .sw input { position: absolute; inset: 0; inline-size: 36px; block-size: 22px; margin: 0; opacity: 0; cursor: pointer; }
    .sw i { position: relative; flex: none; inline-size: 36px; block-size: 22px; border-radius: 999px; background: var(--folio-control); transition: background var(--folio-duration-small) var(--folio-ease); }
    .sw i::after { content: ""; position: absolute; inset-block-start: 3px; inset-inline-start: 3px; inline-size: 16px; block-size: 16px; border-radius: 50%; background: #FFFFFF; box-shadow: 0 1px 2px rgb(0 0 0 / 0.2); transition: inset-inline-start var(--folio-duration-small) var(--folio-ease); }
    .sw input:checked + i { background: var(--folio-signal); }
    .sw input:checked + i::after { inset-inline-start: 17px; }
    .sw input:focus-visible + i { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .sw input:disabled + i { opacity: 0.5; }
    .sw input:disabled { cursor: progress; }
    .lnk--bad { padding: 0; border: 0; background: none; font: inherit; font-size: 13px; color: var(--admin-danger); cursor: pointer; }
    .n-more > summary { position: relative; cursor: pointer; }
    .n-more > summary::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }

    /* The channels at a glance (the sheet, section 18). */
    .ch__h { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 4px 12px; }
    .ch__aside { font-size: 13px; color: var(--folio-text-muted); }
    .ch { display: grid; }
    .ch__row { display: grid; grid-template-columns: 32px minmax(0, 1fr) auto; gap: 12px; align-items: center; padding-block: 10px; border-block-start: 1px solid var(--folio-border); }
    .ch__row:first-child { border-block-start: 0; padding-block-start: 0; }
    .ch__row:last-child { padding-block-end: 0; }
    .ch__t { display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px; border: 1px solid var(--folio-edge); border-radius: 8px; font-size: 16px; color: var(--folio-text-title); }
    .ch__w { display: grid; min-inline-size: 0; }
    .ch__w b { font-size: 14px; font-weight: 600; color: var(--folio-text-title); }
    .ch__w span { font-size: 13px; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .ch__a { display: flex; gap: 6px; }
    .ch__skel { block-size: 96px; }
    @container admin-screen (max-width: 600px) { .ch__row { grid-template-columns: 32px minmax(0, 1fr); } .ch__a { grid-column: 2; } }
    .setup__h { margin: 12px 0 0; font-size: 16px; font-weight: 600; color: var(--folio-text-title); }
    .table--bare { padding: 0; border: 0; border-radius: 0; }
    .lnk { display: inline-flex; align-items: center; gap: 4px; min-block-size: 24px; font-size: 13.5px; font-weight: 600; color: var(--folio-accent); text-decoration: none; }
    .lnk folio-icon { font-size: 14px; }
    .lnk:hover { color: var(--folio-text-title); }
    .steps { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); }
    .step { display: grid; grid-template-columns: 1.75rem minmax(0, 1fr); gap: var(--folio-space-2); align-items: start; }
    .step__mark { inline-size: 1.75rem; block-size: 1.75rem; display: grid; place-items: center; border-radius: 999px; border: 1px solid var(--folio-border); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .step[data-state='done'] .step__mark { background: var(--folio-text); color: var(--folio-bg); border-color: var(--folio-text); }
    .step[data-state='blocked'] .step__body { opacity: 0.6; }
    .step__body { display: grid; gap: var(--folio-space-2); }
    .step__title { margin: 0; font-weight: 500; display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; }
    .channel { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .channel:first-of-type { border-block-start: 0; padding-block-start: 0; }
    .channel__name { font-size: var(--folio-step-0); font-weight: 500; display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; margin: 0; }
    .grid-wrap { overflow-x: auto; }
    .grid { min-inline-size: 46rem; }
    .grid__kind { text-align: start; font-weight: 400; display: grid; gap: 2px; min-inline-size: 16rem; }
    .grid__label { font-weight: 500; }
    .grid__ch { text-align: center; }
    .grid__tick { inline-size: 24px; block-size: 24px; margin: 0; accent-color: var(--folio-text); cursor: pointer; }
    .grid__more td { border-block-start: 0; padding-block-start: 0; }
    .quiet { display: flex; align-items: center; gap: var(--folio-space-1); }
    .quiet .input { inline-size: 7.5rem; }
    .supp > summary { cursor: pointer; }
    .supp > summary em { font-style: normal; font-weight: 400; font-size: var(--folio-step--1); margin-inline-start: var(--folio-space-2); }
    .supp-form { display: grid; gap: var(--folio-space-2); }
    .link { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); align-items: center; padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .link__qr { inline-size: 10rem; block-size: 10rem; border-radius: var(--folio-radius-2); border: 1px solid var(--folio-border); }
    .link__text { display: grid; gap: var(--folio-space-2); flex: 1 1 18rem; }
    .visually-hidden { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
      .byhand { display: grid; gap: var(--folio-space-2); margin-block-start: var(--folio-space-2); }
    .byhand > summary { display: inline-flex; align-items: center; min-block-size: 24px; cursor: pointer; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .byhand[open] > summary { color: var(--folio-text-title); }
    .byhand__row { display: flex; flex-wrap: wrap; align-items: end; gap: var(--folio-space-2) var(--folio-space-3); }
    .byhand__row .field { flex: 1 1 14rem; min-inline-size: 0; }
    .tests { list-style: none; margin: 0; padding: 0; display: grid; }
    .tests__row { display: grid; grid-template-columns: minmax(0, 8rem) auto minmax(0, 1fr); gap: var(--folio-space-2) var(--folio-space-3); align-items: center; padding-block: 10px; border-block-end: 1px solid var(--folio-border); }
    .tests__row:last-child { border-block-end: 0; }
    .tests__name { font-weight: 550; color: var(--folio-text-title); }
    .tests__note { min-inline-size: 0; overflow-wrap: anywhere; }
    @container admin-screen (max-width: 560px) { .tests__row { grid-template-columns: minmax(0, 1fr) auto; } .tests__note { grid-column: 1 / -1; } }
`
})
export class NotificationsScreen {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly enums = inject(AdminEnums);
  private readonly api = inject(NotificationsApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly channels = CHANNELS;
  private readonly system = inject(SystemApi);
  private readonly access = inject(AccountAccess);
  readonly admin = signal(false);
  /** The outbox's newest messages, for an administrator: what went out and what stopped. */
  readonly sent = signal<OutboxMessage[] | null>(null);
  readonly eventName = eventName;

  channelIcon(channel: string): IconName {
    return channel === 'Telegram' ? 'telegram' : channel === 'Email' ? 'mail' : channel === 'Sms' ? 'phone' : 'bell';
  }

  /** One line per channel: whether it reaches you, and where, or what it still needs. */
  channelLine(channel: string): string {
    const s = this.settings();
    if (this.serverReady(channel) === false) return 'Not set up on the server';
    switch (channel) {
      case 'Telegram': return s?.telegramChatId ? 'Connected to your chat' : 'Not connected yet';
      case 'Email': return this.email() ? `Goes to ${this.email()}` : 'Goes to the address you sign in with';
      case 'Sms': return s?.phoneNumber ? `Sends to ${s.phoneNumber}` : 'No number yet';
      default: {
        const n = s?.pushSubscriptions.length ?? 0;
        return n ? `${n} ${n === 1 ? 'browser' : 'browsers'}` : 'No browser subscribed';
      }
    }
  }

  setUp(channel: string): void {
    document.getElementById(channel === 'Telegram' ? 'setup-telegram' : 'setup-channels')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  /** What went wrong, in the owner's words where the server's are a library's. */
  errorWords(e: string): string {
    if (/circuit is now open/i.test(e)) return 'Sending paused for a while: the channel had failed several times in a row.';
    return e;
  }

  /** The folded list of addresses at the foot of the page, opened and brought into view. */
  openSupp(e: Event): void {
    e.preventDefault();
    const d = document.getElementById('n-supp')?.closest('details');
    if (d) { d.open = true; d.scrollIntoView({ behavior: 'smooth', block: 'start' }); }
  }

  deliveryLabel(m: OutboxMessage): string {
    if (m.parkedAt) return 'Stopped';
    if (m.processedAt) return 'Sent';
    return m.attempts ? `Retrying · ${m.attempts}` : 'Waiting';
  }

  deliveryClass(m: OutboxMessage): string {
    return m.parkedAt ? 'state--bad' : m.processedAt ? 'state--published' : 'state--scheduled';
  }

  async retryDelivery(id: string): Promise<void> {
    this.busy.set('retry:' + id);
    try { await firstValueFrom(this.system.retryOutbox(id)); } catch { /* the row stays stopped; the delivery screen says why */ }
    finally { this.busy.set(null); }
    await this.loadSent();
  }

  private async loadSent(): Promise<void> {
    try { this.sent.set((await firstValueFrom(this.system.outbox('all', 1, 6))).items as OutboxMessage[]); } catch { this.sent.set([]); }
  }
  readonly reasons = REASONS;
  readonly maxPush = MAX_PUSH;
  readonly maxDetail = MAX_DETAIL;

  readonly settings = signal<NotificationSettings | null>(null);
  readonly suppressions = signal<Suppression[] | null>(null);
  private readonly drafts = signal<Record<string, RowDraft>>({});

  readonly notes = signal<Record<string, Note | null>>({});
  readonly busy = signal<string | null>(null);

  readonly phone = signal('');
  readonly pushSupport = signal<'checking' | 'unsupported' | 'no-key' | 'ready'>('checking');
  readonly currentEndpoint = signal<string | null>(null);
  /** The server's VAPID public key (`PushKeyDto.publicKey`), which the browser subscribes with. */
  private readonly publicKey = signal<string | null>(null);

  readonly integrations = signal<Integrations | null>(null);
  readonly webhook = signal<TelegramWebhook | null>(null);
  readonly webhookNote = signal<string | null>(null);
  /** The webhook is an administrator's to read; for anyone else its step cannot be checked. */
  readonly webhookHidden = signal(false);
  readonly canonicalHost = signal<string | null>(null);
  readonly timeZone = signal<string | null>(null);
  readonly link = signal<TelegramLink | null>(null);
  /** The chat connected when the current link was made; a different one arriving is the success. */
  private linkBefore: string | null = null;
  readonly linkQr = computed(() => {
    const l = this.link();
    const matrix = l ? encodeQr(l.url) : null;
    return matrix ? { size: matrix.length + 8, path: qrPath(matrix) } : null;
  });
  private poll: ReturnType<typeof setInterval> | null = null;

  readonly suppAddress = signal('');
  readonly suppReason = signal<string>('Manual');
  readonly suppDetail = signal('');

  readonly email = computed(() => this.session.user()?.email ?? null);
  readonly subscribedHere = computed(() => (this.settings()?.pushSubscriptions ?? []).some(p => p.endpoint === this.currentEndpoint()));
  readonly compactPhone = computed(() => this.phone().replace(/[\s\-.()]/g, ''));

  /** Each Telegram step's state, from what the server, the site and Telegram itself say. */
  readonly steps = computed(() => {
    const i = this.integrations();
    const w = this.webhook();
    const s = this.settings();
    const bot: StepState = this.serverReady('Telegram') ? 'done' : 'todo';
    const secret: StepState = i?.telegramWebhookSecretSet ? 'done' : 'todo';
    const host: StepState = this.canonicalHost() || w?.expectedUrl ? 'done' : 'todo';
    const ready = bot === 'done' && secret === 'done' && host === 'done';
    const registered = !!w?.registeredUrl && w.registeredUrl === w.expectedUrl;
    const webhook: StepState = registered ? 'done' : ready ? 'todo' : 'blocked';
    // Someone who may not read the webhook (it is the installation's) is not held back by it:
    // the link refuses itself on the server if the webhook cannot hear it.
    const chat: StepState = s?.telegramChatId ? 'done' : webhook === 'done' || this.webhookHidden() ? 'todo' : 'blocked';
    return { bot, secret, host, webhook, chat };
  });

  /** The catalogue, then any kind the API knows that the catalogue does not, each with its draft. */
  readonly rows = computed(() => {
    const prefs = this.settings()?.preferences ?? [];
    const drafts = this.drafts();
    const known = KINDS.map(k => ({ kind: k.kind, label: k.label, when: k.when, urgency: k.urgency as Urgency | null }));
    // The domain's own list of kinds, from /public/enums, so a kind added there is offered here
    // before this catalogue learns to describe it; and any the API holds a rule for, likewise.
    const domain = this.enums.values('NotificationKind', KINDS.map(k => k.kind));
    const extra = [...new Set([...domain, ...prefs.map(p => p.kind)])]
      .filter(kind => !KINDS.some(k => k.kind === kind))
      .map(kind => ({ kind, label: words(kind), when: '', urgency: null as Urgency | null }));
    return [...known, ...extra].map(k => {
      const draft = drafts[k.kind] ?? draftOf(prefs.find(p => p.kind === k.kind));
      // A rule saved before the floor was dropped from this screen can still mute its kind.
      const silenced = k.urgency !== null && draft.channels.length > 0
        && URGENCIES.indexOf(draft.floor as Urgency) > URGENCIES.indexOf(k.urgency);
      return { ...k, draft, silenced };
    });
  });

  private readonly guard = unsavedGuard(
    () => this.compactPhone() !== (this.settings()?.phoneNumber ?? '') && !!this.phone().trim() || !!this.suppAddress().trim(),
    'the number or address you typed');
  askLeave() { return this.guard.ask(); }

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) {
        void this.load(p.id);
        firstValueFrom(this.site.settings(p.id)).then(
          s => { this.canonicalHost.set(s.canonicalHost ?? null); this.timeZone.set(s.timeZone); },
          () => { /* the steps fall back to Telegram's own expected address */ });
      }
    });
    void this.loadServer();
    void this.access.check().then(a => { this.admin.set(a); if (a) { void this.loadSent(); void this.loadSuppressions(); } }, () => { /* no delivery card */ });
    inject(DestroyRef).onDestroy(() => this.stopLinking());
  }

  /** What the server can send on, Telegram's webhook, and the push key - then whether this browser can subscribe. */
  private async loadServer(): Promise<void> {
    void this.readWebhook();
    // The integrations read already says the push key - null when the server has none - so the
    // public key route is asked only when that read is not open to this account. Asked first, it
    // answered 404 on every visit to a server with push not set up.
    const integrations = await firstValueFrom(this.api.integrations()).catch(() => null);
    if (integrations) {
      this.integrations.set(integrations);
      this.publicKey.set(integrations.webPushPublicKey ?? null);
    } else {
      try { this.publicKey.set((await firstValueFrom(this.api.pushKey())).publicKey); } catch { this.publicKey.set(null); }
    }
    await this.checkPush();
  }

  private async readWebhook(): Promise<void> {
    this.webhookNote.set(null);
    try {
      this.webhook.set(await firstValueFrom(this.api.telegramWebhook()));
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.webhook.set(null);
      this.webhookHidden.set(p.code === 'user.forbidden' || p.status === 403);
      this.webhookNote.set(p.code === 'telegram.not_configured' ? 'Waiting for the bot on the server.'
        : p.code === 'user.forbidden' || p.status === 403 ? 'The webhook belongs to the whole installation; an administrator registers it.'
        : `Telegram’s account of it could not be read: ${p.detail || p.title}`);
    }
  }

  /** Whether the server can send on a channel: true, false, or null while unknown. */
  serverReady(channel: string): boolean | null {
    const i = this.integrations();
    if (!i) return null;
    return i.channels.find(c => c.channel === channel)?.configured ?? false;
  }

  serverWord(channel: string, ready: string): string {
    const r = this.serverReady(channel);
    return r === null ? 'Checking…' : r ? ready : 'Not configured on the server';
  }

  mark(s: StepState): string { return s === 'done' ? '✓' : s === 'todo' ? '•' : '–'; }
  stateWord(s: StepState): string { return s === 'done' ? 'Done' : s === 'todo' ? 'To do' : 'After the step above'; }

  note(key: string): Note | null { return this.notes()[key] ?? null; }

  async sendTest(channel: string): Promise<void> {
    const label = CHANNELS.find(c => c.key === channel)?.label ?? channel;
    await this.act('test:' + channel, async id => {
      const r = await firstValueFrom(this.api.sendTest(id, channel));
      const where = channel === 'WebPush' ? 'browser' : channel === 'Telegram' ? 'chat' : channel === 'Sms' ? 'number' : 'address';
      return r.delivered > 0
        ? `Sent to ${r.delivered} ${where}${r.delivered === 1 ? '' : 's'}. Check it arrived.`
        : `${label} took the test but reached nowhere. Check the address above.`;
    });
  }

  reload(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
    void this.loadServer();
  }

  private async load(id: string): Promise<void> {
    this.setNote('load', null);
    try {
      const s = await firstValueFrom(this.api.settings(id));
      this.adopt(s);
    } catch (e) {
      this.setNote('load', bad(e));
    }
  }

  /** Takes the server's settings as the truth and rebuilds every draft from it. */
  private adopt(s: NotificationSettings): void {
    this.settings.set(s);
    this.drafts.set(Object.fromEntries(s.preferences.map(p => [p.kind, draftOf(p)])));
    this.phone.set(s.phoneNumber ?? '');
  }

  /** Whether a channel can carry a notice now: the server can send on it, and it has its address. */
  carries(channel: string): boolean {
    const s = this.settings();
    if (!s || this.serverReady(channel) === false) return false;
    switch (channel) {
      case 'Telegram': return !!s.telegramChatId;
      case 'Sms': return !!s.phoneNumber;
      case 'WebPush': return s.pushSubscriptions.length > 0;
      default: return true;
    }
  }

  // --- Telegram -------------------------------------------------------------------------------

  /**
   * A one-time link, then a poll of the settings until a chat other than the one connected
   * before arrives. The poll stops when it does, when the link runs out, or when the owner
   * leaves the screen.
   */
  async startLink(): Promise<void> {
    this.linkBefore = this.settings()?.telegramChatId ?? null;
    await this.act('telegram', async id => {
      const link = await firstValueFrom(this.api.telegramLink(id));
      this.link.set(link);
      this.stopPolling();
      this.poll = setInterval(() => void this.checkLinked(id), POLL_MS);
      return null;
    });
  }

  stopLinking(): void {
    this.stopPolling();
    this.link.set(null);
  }

  private stopPolling(): void {
    if (this.poll !== null) clearInterval(this.poll);
    this.poll = null;
  }

  private async checkLinked(portfolioId: string): Promise<void> {
    const link = this.link();
    if (!link) { this.stopPolling(); return; }
    if (new Date(link.expiresAt).getTime() <= Date.now()) {
      this.stopLinking();
      // Start pressed again in the chat already connected changes nothing the settings show, so
      // running out is not a failure when a chat is still connected.
      this.setNote('telegram', this.linkBefore
        ? { text: 'The link ran out without a new chat. Notices still go to the chat that was connected.', bad: false }
        : { text: 'The link ran out before Start was pressed. Make a new one.', bad: true });
      return;
    }
    try {
      const s = await firstValueFrom(this.api.settings(portfolioId));
      if (s.telegramChatId && s.telegramChatId !== this.linkBefore) {
        this.stopLinking();
        this.adopt(s);
        this.setNote('telegram', { text: 'Connected. The bot has said so in the chat too.', bad: false });
      }
    } catch { /* the next tick asks again */ }
  }

  /** The owner says Start was pressed: look now, and settle the case the poll cannot see. */
  async checkNow(): Promise<void> {
    await this.act('telegram', async id => {
      const s = await firstValueFrom(this.api.settings(id));
      if (s.telegramChatId && s.telegramChatId !== this.linkBefore) {
        this.stopLinking();
        this.adopt(s);
        return 'Connected. The bot has said so in the chat too.';
      }
      if (s.telegramChatId) {
        this.stopLinking();
        return 'That chat was already the connected one; notices keep going there.';
      }
      throw problem('Nothing has arrived yet. Telegram can take a few seconds; if it stays like this, register the webhook again.');
    });
  }

  async registerWebhook(): Promise<void> {
    await this.act('webhook', async () => {
      const w = await firstValueFrom(this.api.registerTelegramWebhook());
      this.webhook.set(w);
      this.webhookNote.set(null);
      return w.registeredUrl === w.expectedUrl ? 'Registered. Telegram delivers here now.' : 'Telegram answered, but reports another address; see above.';
    }, undefined, false);
  }

  readonly chatId = signal('');
  readonly chatIdValid = computed(() => /^-?\d{3,20}$/.test(this.chatId().trim()));

  async connectById(): Promise<void> {
    const chatId = this.chatId().trim();
    if (!this.chatIdValid()) return;
    await this.act('chatid', async id => {
      await firstValueFrom(this.api.connectTelegram(id, chatId));
      this.patch({ telegramChatId: chatId });
      this.chatId.set('');
      return 'Connected. Send a test below to check it reaches the chat.';
    });
  }

  private async askOff(kind: string): Promise<void> {
    const yes = await this.dialog.ask({
      title: 'Turn this notice off?',
      text: 'Unticking its last channel turns it off, with its quiet hours. Tick a channel again to turn it back on.',
      yes: 'Turn it off', danger: true
    });
    if (yes) await this.turnOff(kind);
  }

  async askDisconnect(): Promise<void> {
    const yes = await this.dialog.ask({
      title: 'Disconnect Telegram?',
      text: 'Notices stop going to this chat. Connecting again takes a new link from this screen.',
      yes: 'Disconnect', danger: true
    });
    if (yes) await this.disconnectTelegram();
  }

  async askClearPhone(): Promise<void> {
    const yes = await this.dialog.ask({
      title: 'Remove the number?',
      text: 'Text messages stop until a number is saved again.',
      yes: 'Remove', danger: true
    });
    if (yes) await this.clearPhone();
  }

  async askRemovePush(p: PushSubscriptionRow): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Stop notices in ${this.browserOf(p)}?`,
      text: 'That browser stops receiving them; allowing notices there again adds it back.',
      yes: 'Stop them', danger: true
    });
    if (yes) await this.removePush(p);
  }

  async askLift(x: Suppression): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Email ${x.address} again?`,
      text: 'The block is lifted: answers and notices can go to this address again.',
      yes: 'Email it again'
    });
    if (yes) await this.lift(x);
  }

  async disconnectTelegram(): Promise<void> {
    await this.act('telegram', async id => {
      await firstValueFrom(this.api.disconnectTelegram(id));
      this.patch({ telegramChatId: null });
      return 'Disconnected. Telegram is left out until a chat is connected again.';
    });
  }

  // --- SMS ------------------------------------------------------------------------------------

  async savePhone(): Promise<void> {
    const number = this.compactPhone();
    if (number.length > MAX_PHONE || !E164.test(number)) {
      this.setNote('phone', { text: 'Write the number with a plus sign and the country code, such as +995 555 12 34 56.', bad: true });
      return;
    }
    await this.act('phone', async id => {
      await firstValueFrom(this.api.setPhone(id, number));
      this.patch({ phoneNumber: number });
      this.phone.set(number);
      return 'The number is saved.';
    });
  }

  async clearPhone(): Promise<void> {
    await this.act('phone', async id => {
      await firstValueFrom(this.api.clearPhone(id));
      this.patch({ phoneNumber: null });
      this.phone.set('');
      return 'The number is removed. SMS is left out until one is set.';
    });
  }

  // --- Web push -------------------------------------------------------------------------------

  /** Whether this browser can subscribe at all, and whether it already has. */
  private async checkPush(): Promise<void> {
    if (typeof navigator === 'undefined' || !('serviceWorker' in navigator) || typeof window === 'undefined' || !('PushManager' in window)) {
      this.pushSupport.set('unsupported');
      return;
    }
    if (!this.publicKey()) { this.pushSupport.set('no-key'); return; }
    try {
      const reg = await navigator.serviceWorker.getRegistration(WORKER.scope);
      const sub = await reg?.pushManager.getSubscription();
      this.currentEndpoint.set(sub?.endpoint ?? null);
    } catch { this.currentEndpoint.set(null); }
    this.pushSupport.set('ready');
  }

  async enablePush(): Promise<void> {
    const key = this.publicKey();
    if (!key) return;
    await this.act('push', async id => {
      const permission = await Notification.requestPermission();
      if (permission !== 'granted') throw problem('The browser was not allowed to show notifications. Allow them in the site settings and try again.');

      // The admin's own worker: registered here the first time, found again afterwards.
      const reg = await navigator.serviceWorker.register(WORKER.url, { scope: WORKER.scope });
      await navigator.serviceWorker.ready;

      let sub: PushSubscription;
      try {
        const existing = await reg.pushManager.getSubscription();
        // A subscription made with another key cannot be signed for; it is replaced.
        if (existing && !sameKey(existing.options.applicationServerKey, key)) await existing.unsubscribe();
        sub = (existing && sameKey(existing.options.applicationServerKey, key) ? existing : null)
          ?? await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: base64UrlToBytes(key) });
      } catch (e) {
        throw problem(`The browser refused to subscribe${e instanceof Error && e.message ? `: ${e.message}` : ''}.`);
      }
      const json = sub.toJSON();
      const p256dh = json.keys?.['p256dh'];
      const auth = json.keys?.['auth'];
      if (!json.endpoint || !p256dh || !auth) throw problem('The browser did not finish subscribing. Try again.');

      await firstValueFrom(this.api.addPushSubscription(id, { endpoint: json.endpoint, p256dh, auth }));
      this.currentEndpoint.set(json.endpoint);
      this.adopt(await firstValueFrom(this.api.settings(id)));
      return 'This browser is subscribed. The next notice sent by web push appears here.';
    });
  }

  async removePush(p: PushSubscriptionRow): Promise<void> {
    await this.act(`push:${p.id}`, async id => {
      await firstValueFrom(this.api.removePushSubscription(id, p.id));
      const s = this.settings();
      if (s) this.settings.set({ ...s, pushSubscriptions: s.pushSubscriptions.filter(x => x.id !== p.id) });
      // The server no longer posts to it; this browser should stop holding it too.
      if (p.endpoint === this.currentEndpoint()) {
        try {
          const reg = await navigator.serviceWorker.getRegistration(WORKER.scope);
          await (await reg?.pushManager.getSubscription())?.unsubscribe();
        } catch { /* the server side is what matters, and it is done */ }
        this.currentEndpoint.set(null);
      }
      return null;
    });
  }

  /** The browser a subscription belongs to, known by its push service. */
  browserOf(p: PushSubscriptionRow): string {
    let host = '';
    try { host = new URL(p.endpoint).host; } catch { return 'A browser'; }
    if (host.endsWith('fcm.googleapis.com') || host.endsWith('android.googleapis.com')) return 'Chrome';
    if (host.endsWith('mozilla.com')) return 'Firefox';
    if (host.endsWith('push.apple.com')) return 'Safari';
    if (host.endsWith('notify.windows.com')) return 'Edge';
    return 'A browser';
  }

  // --- Kinds ----------------------------------------------------------------------------------

  toggle(kind: string, channel: string, event: Event): void {
    const d = this.draft(kind);
    const channels = d.channels.includes(channel) ? d.channels.filter(c => c !== channel) : [...d.channels, channel];
    if (channels.length === 0) {
      if (this.hasRule(kind)) {
        // The box stays ticked until the owner says yes; the draft is not changed, so the
        // binding would not put the tick back on its own.
        (event.target as HTMLInputElement).checked = true;
        void this.askOff(kind);
      } else {
        this.setDraft(kind, { ...d, channels });
      }
      return;
    }
    this.setDraft(kind, { ...d, channels: order(channels) });
    void this.saveKind(kind);
  }

  /**
   * A switch: on sends the notice by the connected Telegram and email (or the one channel that is
   * connected); off turns it off. Nothing connected yet says so and leaves it off.
   */
  flip(kind: string, event: Event): void {
    const box = event.target as HTMLInputElement;
    if (!box.checked) {
      if (this.hasRule(kind)) void this.turnOff(kind);
      else this.setDraft(kind, { ...this.draft(kind), channels: [] });
      return;
    }
    const carrying = this.channels.map(c => c.key as string).filter(c => this.carries(c));
    const usual = carrying.filter(c => c === 'Telegram' || c === 'Email');
    const use = usual.length ? usual : carrying.slice(0, 1);
    if (!use.length) {
      box.checked = false;
      this.setNote(`kind:${kind}`, { text: 'No channel can carry it yet - set one up under Channels.', bad: true });
      return;
    }
    this.setDraft(kind, { ...this.draft(kind), channels: order(use) });
    void this.saveKind(kind);
  }

  setQuiet(kind: string, end: 'quietFrom' | 'quietTo', value: string): void {
    this.setDraft(kind, { ...this.draft(kind), [end]: value });
    void this.saveKind(kind);
  }

  unmute(kind: string): void { void this.saveKind(kind); }

  /**
   * Sends the row as one rule, once it is a rule the API accepts: a channel, and both ends or
   * neither. Every notice of a ticked kind is sent - the least urgency is always the lowest -
   * because each kind is raised at one urgency and a higher floor could only silence it.
   */
  private async saveKind(kind: string): Promise<void> {
    const d = this.draft(kind);
    if (d.channels.length === 0) {
      this.setNote(`kind:${kind}`, { text: 'Tick a channel to turn this notice on.', bad: false });
      return;
    }
    if (!!d.quietFrom !== !!d.quietTo) {
      this.setNote(`kind:${kind}`, { text: 'Quiet hours need both a start and an end; nothing is saved until both are given.', bad: false });
      return;
    }
    if (d.quietFrom && d.quietFrom === d.quietTo) {
      this.setNote(`kind:${kind}`, { text: 'Quiet hours that start and end at the same moment cover either nothing or everything.', bad: true });
      return;
    }
    await this.act(`kind:${kind}`, async id => {
      const body = { channels: d.channels, quietFrom: d.quietFrom || null, quietTo: d.quietTo || null, minimumUrgency: 'Low' };
      await firstValueFrom(this.api.setPreference(id, kind, body));
      const s = this.settings();
      if (s) {
        const saved: NotificationPreference = { kind, ...body };
        this.settings.set({ ...s, preferences: [...s.preferences.filter(p => p.kind !== kind), saved] });
      }
      this.setDraft(kind, { ...d, floor: 'Low' });
      return 'Saved.';
    }, () => this.revert(kind));
  }

  async turnOff(kind: string): Promise<void> {
    await this.act(`kind:${kind}`, async id => {
      await firstValueFrom(this.api.removePreference(id, kind));
      const s = this.settings();
      if (s) this.settings.set({ ...s, preferences: s.preferences.filter(p => p.kind !== kind) });
      this.setDraft(kind, draftOf(undefined));
      return 'Turned off.';
    });
  }

  private hasRule(kind: string): boolean {
    return (this.settings()?.preferences ?? []).some(p => p.kind === kind);
  }

  private draft(kind: string): RowDraft {
    return this.drafts()[kind] ?? draftOf(this.settings()?.preferences.find(p => p.kind === kind));
  }

  private setDraft(kind: string, d: RowDraft): void {
    this.drafts.update(all => ({ ...all, [kind]: d }));
  }

  /** A refused save puts the row back to what the server holds, so the grid never shows a rule that is not there. */
  private revert(kind: string): void {
    this.setDraft(kind, draftOf(this.settings()?.preferences.find(p => p.kind === kind)));
  }

  // --- Suppressions ---------------------------------------------------------------------------

  async loadSuppressions(): Promise<void> {
    this.setNote('suppressions', null);
    try {
      this.suppressions.set(await firstValueFrom(this.api.suppressions()));
    } catch (e) {
      this.setNote('suppressions', bad(e));
    }
  }

  async suppress(event: Event): Promise<void> {
    event.preventDefault();
    const address = this.suppAddress().trim();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(address)) {
      this.setNote('suppress', { text: 'That is not an email address.', bad: true });
      return;
    }
    const detail = this.suppDetail().trim();
    await this.act('suppress', async () => {
      await firstValueFrom(this.api.suppress({ address, reason: this.suppReason(), detail: detail ? detail.slice(0, MAX_DETAIL) : null }));
      this.suppAddress.set('');
      this.suppDetail.set('');
      await this.loadSuppressions();
      return `${address.toLowerCase()} is no longer emailed.`;
    }, undefined, false);
  }

  async lift(x: Suppression): Promise<void> {
    await this.act(`lift:${x.address}`, async () => {
      await firstValueFrom(this.api.lift(x.address));
      await this.loadSuppressions();
      return null;
    }, undefined, false);
  }

  reasonLabel(key: string): string { return REASONS.find(r => r.key === key)?.label ?? key; }
  reasonHelp(key: string): string { return REASONS.find(r => r.key === key)?.help ?? ''; }

  // --- plumbing -------------------------------------------------------------------------------

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private patch(change: Partial<NotificationSettings>): void {
    const s = this.settings();
    if (s) this.settings.set({ ...s, ...change });
  }

  private setNote(key: string, note: Note | null): void {
    this.notes.update(n => ({ ...n, [key]: note }));
  }

  /**
   * One action under one key: the key is busy while it runs, its note says how it went, and a
   * confirm step that led here is closed. `needsPortfolio` is false for what belongs to the
   * installation rather than to a portfolio (the webhook, the suppression list).
   */
  private async act(
    key: string, work: (portfolioId: string) => Promise<string | null>,
    onFail?: () => void, needsPortfolio = true
  ): Promise<void> {
    const id = this.session.portfolio()?.id ?? '';
    if (needsPortfolio && !id) return;
    this.busy.set(key);
    this.setNote(key, null);
    try {
      const done = await work(id);
      this.setNote(key, done ? { text: done, bad: false } : null);
    } catch (e) {
      onFail?.();
      this.setNote(key, bad(e));
    } finally {
      this.busy.set(null);
    }
  }
}

function draftOf(p: NotificationPreference | undefined): RowDraft {
  return p
    ? { channels: order([...p.channels]), floor: p.minimumUrgency, quietFrom: p.quietFrom ?? '', quietTo: p.quietTo ?? '' }
    : { channels: [], floor: 'Low', quietFrom: '', quietTo: '' };
}

function order(channels: string[]): string[] {
  const rank = (c: string) => { const i = CHANNELS.findIndex(x => x.key === c); return i < 0 ? CHANNELS.length : i; };
  return [...channels].sort((a, b) => rank(a) - rank(b));
}

/** "SomeNewKind" as "Some new kind", for a kind the catalogue does not describe yet. */
function words(kind: string): string {
  const spaced = kind.replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}

function bad(e: unknown): Note {
  const p = e as Partial<ApiProblem>;
  return { text: p.detail || p.title || 'That did not go through.', bad: true };
}

function problem(text: string): Partial<ApiProblem> {
  return { title: text, detail: text };
}

/** Whether a subscription was made with this key - the bytes the browser kept, against the base64url the server gives. */
function sameKey(held: ArrayBuffer | null, key: string): boolean {
  if (!held) return false;
  const a = new Uint8Array(held);
  const b = base64UrlToBytes(key);
  return a.length === b.length && a.every((x, i) => x === b[i]);
}

/** A VAPID public key arrives base64url-encoded; the Push API wants its bytes. */
function base64UrlToBytes(value: string): Uint8Array<ArrayBuffer> {
  const padded = (value + '='.repeat((4 - (value.length % 4)) % 4)).replace(/-/g, '+').replace(/_/g, '/');
  const raw = atob(padded);
  const bytes = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return bytes;
}
