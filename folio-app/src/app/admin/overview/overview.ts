import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Icon, IconName } from 'design';
import { Observable, firstValueFrom } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { AccountAccess } from '../account/account-access';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { whileWatched } from '../audience/live';
import { kindLabel } from '../feedback/feedback-api';
import { count } from '../shared/plural';
import { ConversationSummary, StudioApi } from '../studio/studio-api';
import { SystemApi, eventName } from '../system/system-api';
import { RowMenu, RowMenuItem } from '../shared/ui/row-menu';

type Schemas = components['schemas'];
type VisitSummary = Schemas['VisitSummaryDto'];
type ShareLink = Schemas['ShareLinkDto'];
type Feedback = Schemas['FeedbackAdminDto'];
type Piece = Schemas['OwnerWorkItemSummaryDto'];
type Pieces = Schemas['OwnerWorkItemSummaryDtoPage'];
type Parked = Schemas['OutboxMessageDto'];
type AuditEntry = Schemas['AuditEntryDto'];
type Profession = Schemas['ProfessionDto'];
type Part = 'visits' | 'feedback' | 'links' | 'work' | 'chats' | 'delivery' | 'activity';

/** One row of "Needs you": what waits, the mark for its kind, and the one thing to do about it. */
interface Need { key: string; icon: IconName; title: string; sub: string; action?: { label: string; link?: unknown[]; query?: Record<string, string>; run?: () => void }; meta?: string; }
/** One row of "Recent activity": what changed, how, and how long ago. */
interface Done { key: string; icon: IconName; title: string; sub: string; at: string; link?: unknown[]; }

const ACTIVITY_ICON: Record<string, IconName> = {
  WorkItem: 'folder', MediaAsset: 'image', MediaCollection: 'image', ShareLink: 'share', Page: 'page', Thread: 'route',
  PresentationProfile: 'palette', Portfolio: 'user', SiteSettings: 'sliders', Feedback: 'inbox', Redirect: 'redirect',
  Tag: 'tag', Discipline: 'tag', Technology: 'tag', Tool: 'tag', NotificationSettings: 'bell', SpecPreset: 'layout'
};
const ACTIVITY_NAME: Record<string, string> = {
  WorkItem: 'A piece', MediaAsset: 'A file', MediaCollection: 'A collection', ShareLink: 'A share link', Page: 'A page',
  Thread: 'A throughline', PresentationProfile: 'A theme', Portfolio: 'Your profile', SiteSettings: 'Site settings',
  Feedback: 'Feedback', Redirect: 'A redirect', Tag: 'A tag', Discipline: 'A discipline', Technology: 'A technology',
  Tool: 'A tool', NotificationSettings: 'Notifications', SpecPreset: 'A saved style'
};
/** Rows the audit trail keeps that are not the owner's work: sign-ins, visits, uploads in flight. */
const NOT_ACTIVITY = new Set(['User', 'VisitSession', 'VisitDailyRollup', 'MediaUpload', 'Conversation', 'PasskeyCredential']);
/**
 * Columns that move without the owner meaning anything by it: every write's stamps, a link's
 * view counter (a visitor opened it), a settings row's stored blob (named nowhere a person reads).
 */
const QUIET_COLUMNS = new Set(['UpdatedAtUtc', 'CreatedAtUtc', 'ConcurrencyStamp', 'Version', 'LastViewedAt', 'ViewCount', 'Stored', 'LastSignInAt']);
/** An id as the audit trail writes it (32 hex digits) and as the API sends it (with hyphens), made one. */
const sameId = (id: string) => id.replace(/-/g, '').toLowerCase();

/**
 * Where the owner lands, as the sheet draws it (v13, section 15): a greeting that says where the
 * site stands in one sentence, four numbers, what needs the owner beside what they did lately,
 * and every piece's publish state.
 *
 * The numbers are doors: the views of the last thirty days against the thirty before, with
 * their shape; the feedback that waits for a decision; the share links that are live and how
 * often they were opened; and the deliveries that stopped (an administrator's - anybody else
 * sees the conversations waiting for their yes or no). "Needs you" is each of those with its one
 * action - decide, answer, try again - and the pieces scheduled to publish; "Recent activity" is
 * the owner's own trail from the audit log, named from what this page already read. A part
 * whose call fails says so and the rest still stand; the page reads itself again every minute
 * while it is in view and when the owner comes back to the tab.
 */
@Component({
  selector: 'folio-admin-overview',
  imports: [RouterLink, DatePipe, DecimalPipe, Icon, RowMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ greeting() }}</h1>
          @if (!session.portfolioMissing()) { <p class="screen__lead">{{ standing() }}</p> }
        </div>
        @if (session.portfolio()) {
          <div class="actions">
            <a class="button" routerLink="/admin/work/new"><folio-icon name="plus" />New piece</a>
            <a class="button button--quiet" href="/" target="_blank" rel="noopener">View the site <folio-icon name="external" /></a>
          </div>
        }
      </header>

      @if (anyFailed()) {
        <p class="note note--bad" role="alert">Part of this page could not be read. <button class="button button--quiet button--small" type="button" (click)="refresh()">Try again</button></p>
      }

      @if (session.portfolioMissing()) {
        <!-- Nothing to count before there is a portfolio: the first steps, in order. -->
        <section class="panel first" aria-labelledby="first-title">
          <h2 class="panel__title" id="first-title">Your first steps</h2>
          <ol class="first__steps">
            <li><b>Create your portfolio</b><span>Its address and your name. Everything else hangs on it.</span>
              <a class="button button--small" routerLink="/admin/portfolio/new">Create it</a></li>
            <li><b>Say who you are</b><span>A headline, your About, a portrait, and the faces you show: "Backend engineer", "Filmmaker".</span></li>
            <li><b>Add your first piece of work</b><span>A title, a cover and its story; publish it when it reads well.</span></li>
            <li><b>Choose who hears about visits</b><span>Email, Telegram, SMS or this browser, for feedback, CV requests and the rest.</span></li>
          </ol>
        </section>
      } @else if (session.helping()) {
        <!-- docs/ROLES.md: someone who helps works on drafts and hands them over; the visits,
             the Inbox and the deliveries are the owner's and are not shown here. -->
        <section class="panel" aria-labelledby="drafts-title">
          <div class="box__h"><h2 class="panel__title" id="drafts-title">Drafts</h2><a class="lnk" routerLink="/admin/work" [queryParams]="{ state: 'Draft' }">All <folio-icon name="arrow" /></a></div>
          <p class="note">You work on drafts. When one is done, mark it ready and the owner publishes it.</p>
          <div class="act">
            @for (p of draftList(); track p.id) {
              <div class="act__r">
                <span class="act__t" aria-hidden="true"><folio-icon [name]="p.readyAt ? 'check' : 'folder'" /></span>
                <div class="act__w"><a class="act__a" [routerLink]="['/admin/work', p.id]"><b>{{ p.title }}</b></a>
                  <span>{{ p.readyAt ? 'Handed over ' + agoWords(p.readyAt) + ' - waiting for the owner' : 'In progress' }}</span></div>
                <a class="button button--quiet button--small" [routerLink]="['/admin/work', p.id]">Open</a>
              </div>
            } @empty {
              @if (!work() && !failed().work) { <div class="act__skel" role="status" aria-label="Reading"><span class="skeleton"></span><span class="skeleton"></span></div> }
              @else { <p class="act__none">No drafts yet. Start one with New piece.</p> }
            }
          </div>
        </section>
      } @else {
        <div class="kpis">
          <a class="kpi" routerLink="/admin/visits">
            <span class="kpi__l">Views · 30 days</span>
            @if (visits(); as v) {
              <b class="kpi__n">{{ v.visits | number }}</b>
              <span class="kpi__d">@if (trend(); as t) { <i [class.bad]="t.down">{{ t.down ? '▼' : '▲' }} {{ t.pct }}%</i> vs the month before } @else { {{ sessions(v.uniqueSessions) }} }</span>
              @if (spark(); as sp) {
                <svg class="kpi__sp" viewBox="0 0 200 28" preserveAspectRatio="none" aria-hidden="true"><path class="kpi__area" [attr.d]="sp.area" /><path class="kpi__line" [attr.d]="sp.line" /></svg>
              }
            } @else if (failed().visits) { <b class="kpi__n">–</b><span class="kpi__d">could not be read</span> }
            @else { <span class="skeleton kpi__skel"></span><span class="skeleton kpi__skel kpi__skel--d"></span> }
          </a>
          <a class="kpi" routerLink="/admin/feedback" [queryParams]="{ status: 'Pending' }">
            <span class="kpi__l">Feedback</span>
            @if (pending(); as p) {
              <b class="kpi__n">{{ p.totalCount ? (p.totalCount | number) + ' waiting' : 'All decided' }}</b>
              <span class="kpi__d">{{ p.totalCount ? waitingKinds() : 'nothing waits for a decision' }}</span>
            } @else if (failed().feedback) { <b class="kpi__n">–</b><span class="kpi__d">could not be read</span> }
            @else { <span class="skeleton kpi__skel"></span><span class="skeleton kpi__skel kpi__skel--d"></span> }
          </a>
          <a class="kpi" routerLink="/admin/share-links">
            <span class="kpi__l">Share links</span>
            @if (links()) {
              <b class="kpi__n">{{ activeLinks() | number }} active</b>
              <span class="kpi__d">{{ opens(opened()) }}@if (expiring()) { · {{ expiring() }} {{ expiring() === 1 ? 'expires' : 'expire' }} this week }</span>
            } @else if (failed().links) { <b class="kpi__n">–</b><span class="kpi__d">could not be read</span> }
            @else { <span class="skeleton kpi__skel"></span><span class="skeleton kpi__skel kpi__skel--d"></span> }
          </a>
          @if (admin()) {
            <a class="kpi" routerLink="/admin/system/outbox" [queryParams]="{ view: 'parked' }">
              <span class="kpi__l">Delivery</span>
              @if (parked(); as pk) {
                <b class="kpi__n">{{ pk.totalCount ? (pk.totalCount | number) + ' parked' : 'All sent' }}</b>
                <span class="kpi__d">@if (pk.items[0]; as m) { <i class="bad">{{ event(m.type) }}</i> · stopped after {{ tries(m.attempts) }} } @else { every message went out }</span>
              } @else if (failed().delivery) { <b class="kpi__n">–</b><span class="kpi__d">could not be read</span> }
              @else { <span class="skeleton kpi__skel"></span><span class="skeleton kpi__skel kpi__skel--d"></span> }
            </a>
          } @else {
            <a class="kpi" routerLink="/admin/studio/assistant" [queryParams]="{ show: 'waiting' }">
              <span class="kpi__l">Conversations</span>
              @if (chats()) {
                <b class="kpi__n">{{ waitingChats() ? waitingChats() + ' waiting' : 'None waiting' }}</b>
                <span class="kpi__d">your copilot asks for a yes or no</span>
              } @else if (failed().chats) { <b class="kpi__n">–</b><span class="kpi__d">could not be read</span> }
              @else { <span class="skeleton kpi__skel"></span><span class="skeleton kpi__skel kpi__skel--d"></span> }
            </a>
          }
        </div>

        <div class="two">
          <section class="panel" aria-labelledby="needs-title">
            <div class="box__h"><h2 class="panel__title" id="needs-title">Needs you</h2><a class="lnk" routerLink="/admin/feedback">Inbox <folio-icon name="arrow" /></a></div>
            <div class="act">
              @for (n of needs(); track n.key) {
                <div class="act__r">
                  <span class="act__t" aria-hidden="true"><folio-icon [name]="n.icon" /></span>
                  <div class="act__w"><b>{{ n.title }}</b><span>{{ n.sub }}</span></div>
                  @if (n.action; as a) {
                    @if (a.run) {
                      <button type="button" class="button button--quiet button--small" (click)="a.run()" [disabled]="retrying()">{{ a.label }}</button>
                    } @else {
                      <a class="button button--quiet button--small" [routerLink]="a.link" [queryParams]="a.query">{{ a.label }}</a>
                    }
                  } @else if (n.meta) { <span class="act__m">{{ n.meta }}</span> }
                </div>
              } @empty {
                @if (loadingNeeds()) { <div class="act__skel" role="status" aria-label="Reading"><span class="skeleton"></span><span class="skeleton"></span><span class="skeleton"></span></div> }
                @else { <p class="act__none">Nothing waits for you. New feedback, a question from your copilot or a delivery that stops will be here.</p> }
              }
            </div>
          </section>

          <section class="panel" aria-labelledby="done-title">
            @if (admin()) {
              <div class="box__h"><h2 class="panel__title" id="done-title">Recent activity</h2><a class="lnk" routerLink="/admin/system/audit">All <folio-icon name="arrow" /></a></div>
            } @else {
              <div class="box__h"><h2 class="panel__title" id="done-title">Links lately opened</h2><a class="lnk" routerLink="/admin/share-links">All <folio-icon name="arrow" /></a></div>
            }
            <div class="act">
              @for (d of done(); track d.key) {
                <div class="act__r">
                  <span class="act__t" aria-hidden="true"><folio-icon [name]="d.icon" /></span>
                  <div class="act__w">
                    @if (d.link) { <a class="act__a" [routerLink]="d.link"><b>{{ d.title }}</b></a> } @else { <b>{{ d.title }}</b> }
                    <span>{{ d.sub }}</span>
                  </div>
                  <time class="act__m" [attr.datetime]="d.at" [attr.title]="d.at | date: 'd MMM y, HH:mm'">{{ ago(d.at) }}</time>
                </div>
              } @empty {
                @if (loadingDone()) { <div class="act__skel" role="status" aria-label="Reading"><span class="skeleton"></span><span class="skeleton"></span><span class="skeleton"></span></div> }
                @else if (failed().activity || (!admin() && failed().links)) { <p class="act__none">This could not be read just now.</p> }
                @else { <p class="act__none">{{ admin() ? 'Nothing changed yet. Your edits, publishes and settings will be listed here.' : 'No link has been opened yet.' }}</p> }
              }
            </div>
          </section>
        </div>

        <section class="panel" aria-labelledby="state-title">
          <div class="box__h"><h2 class="panel__title" id="state-title">Publish state</h2><span class="meta">By piece</span></div>
          @if (work(); as w) {
            @if (recent().length) {
              <table class="table table--bare">
                <thead><tr><th>Piece</th><th>Face</th><th>State</th><th class="num">Updated</th><th class="num">Views · 30 d</th><th><span class="sr">Open</span></th></tr></thead>
                <tbody>
                  @for (p of recent(); track p.id) {
                    <tr>
                      <td>
                        <div class="piece">
                          @if (p.coverImage; as c) { <img [src]="thumb(c.storageKey)" [alt]="''" width="56" height="37" loading="lazy" /> } @else { <span class="piece__none" aria-hidden="true"><folio-icon name="image" /></span> }
                          <div><a [routerLink]="['/admin/work', p.id]"><b>{{ p.title }}</b></a><span>/work/{{ p.slug }}</span></div>
                        </div>
                      </td>
                      <td>{{ face(p) }}</td>
                      <td><span class="state" [class]="'state ' + stateClass(p)">{{ stateLabel(p) }}</span></td>
                      <td class="num">{{ updated(p) }}</td>
                      <td class="num">{{ views(p) }}</td>
                      <td class="num"><folio-row-menu [label]="'Actions for ' + p.title" [items]="rowMenu(p)" /></td>
                    </tr>
                  }
                </tbody>
              </table>
              @if (w.totalCount > recent().length) { <a class="lnk" routerLink="/admin/work">All {{ w.totalCount }} pieces <folio-icon name="arrow" /></a> }
            } @else {
              <p class="act__none">No piece yet. <a routerLink="/admin/work/new">Add the first one</a> - a title, a cover and its story.</p>
            }
          } @else if (failed().work) {
            <p class="act__none">The pieces could not be read.</p>
          } @else {
            <div class="act__skel" role="status" aria-label="Reading"><span class="skeleton"></span><span class="skeleton"></span><span class="skeleton"></span></div>
          }
        </section>
      }
    </div>
  `,
  styles: `
    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }

    /* The first steps: numbered rows, a rule between them, the button beside the first. */
    .first__steps { list-style: none; margin: 0; padding: 0; display: grid; counter-reset: step; }
    .first__steps li { counter-increment: step; display: grid; grid-template-columns: 28px minmax(0, 1fr) auto; gap: 2px 12px; align-items: center; padding-block: 14px; border-block-end: 1px solid var(--folio-border); }
    .first__steps li:last-child { border-block-end: 0; padding-block-end: 0; }
    .first__steps li::before { content: counter(step); grid-row: span 2; display: grid; place-items: center; inline-size: 28px; block-size: 28px; border-radius: 999px; border: 1px solid var(--folio-edge); font-family: var(--folio-font-mono); font-size: 12.5px; color: var(--folio-text-muted); font-variant-numeric: tabular-nums; }
    .first__steps b { color: var(--folio-text-title); font-size: 15px; font-weight: 600; }
    .first__steps span { grid-column: 2; color: var(--folio-text-muted); font-size: 13.5px; }
    .first__steps .button { grid-column: 3; grid-row: 1 / span 2; }
    @container admin-screen (max-width: 560px) { .first__steps li { grid-template-columns: 28px minmax(0, 1fr); } .first__steps .button { grid-column: 2; grid-row: auto; justify-self: start; margin-block-start: 8px; } }

    /* Four numbers, each a door to the screen that acts on it. */
    .kpis { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
    @container admin-screen (max-width: 900px) { .kpis { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    .kpi {
      display: grid; gap: 6px; align-content: start; min-inline-size: 0; padding: 18px 20px;
      border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface);
      color: var(--folio-text); text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .kpi:hover { border-color: var(--folio-control); }
    .kpi:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .kpi__l { font-family: var(--folio-font-mono); font-size: 11.5px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .kpi__n { font-size: 30px; font-weight: 500; line-height: 1; letter-spacing: -0.03em; color: var(--folio-text-title); font-variant-numeric: tabular-nums; overflow-wrap: anywhere; }
    .kpi__d { font-size: 13px; line-height: 1.45; color: var(--folio-text-muted); }
    .kpi__d i { font-style: normal; font-weight: 500; color: var(--folio-signal); }
    .kpi__d i.bad { color: var(--folio-error); }
    .kpi__sp { inline-size: 100%; block-size: 28px; margin-block-start: 2px; overflow: visible; }
    .kpi__line { fill: none; stroke: var(--folio-accent); stroke-width: 1.5; stroke-linejoin: round; vector-effect: non-scaling-stroke; }
    .kpi__area { fill: var(--folio-accent-soft); stroke: none; }
    .kpi__skel { inline-size: 6rem; block-size: 30px; }
    .kpi__skel--d { inline-size: 9rem; block-size: 14px; }
    @container admin-screen (max-width: 600px) {
      .kpis { gap: 10px; }
      .kpi { padding: 14px; }
      .kpi__n { font-size: 24px; }
    }

    /* What needs you beside what you did: 7/5, one column below 900. */
    .two { display: grid; grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); gap: 16px; align-items: start; }
    @container admin-screen (max-width: 900px) { .two { grid-template-columns: minmax(0, 1fr); } }
    .box__h { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; }
    .lnk { display: inline-flex; align-items: center; gap: 6px; min-block-size: 24px; font-size: 14px; font-weight: 600; color: var(--folio-accent); text-decoration: none; }
    .lnk folio-icon { font-size: 16px; transition: translate var(--folio-duration-medium) var(--folio-ease); }
    .lnk:hover { color: var(--folio-text-title); }
    .lnk:hover folio-icon { translate: var(--folio-hover-shift) 0; }
    .lnk:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: 4px; }
    .meta { font-family: var(--folio-font-mono); font-size: 11.5px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }

    .act { display: grid; }
    .act__r { display: grid; grid-template-columns: 32px minmax(0, 1fr) auto; gap: 12px; align-items: center; padding-block: 10px; border-block-start: 1px solid var(--folio-border); font-size: 14px; }
    .act__r:first-child { border-block-start: 0; padding-block-start: 0; }
    .act__r:last-child { padding-block-end: 0; }
    .act__t { display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px; border: 1px solid var(--folio-edge); border-radius: 8px; background: var(--folio-surface); color: var(--folio-text-title); font-size: 16px; }
    .act__w { display: grid; min-inline-size: 0; }
    .act__w b { color: var(--folio-text-title); font-weight: 600; font-size: 14px; overflow-wrap: anywhere; }
    .act__w span { color: var(--folio-text-muted); font-size: 13px; line-height: 1.45; overflow-wrap: anywhere; }
    .act__a { color: inherit; text-decoration: none; border-radius: 4px; }
    .act__a:hover b { color: var(--folio-accent); }
    .act__a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .act__m { font-family: var(--folio-font-mono); font-size: 11.5px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); white-space: nowrap; }
    .act__none { margin: 0; font-size: 14px; line-height: 1.5; color: var(--folio-text-muted); }
    .act__skel { display: grid; gap: 10px; }
    .act__skel .skeleton { block-size: 44px; }
    .act__skel .skeleton:nth-child(2) { inline-size: 86%; }
    .act__skel .skeleton:nth-child(3) { inline-size: 70%; }
    @container admin-screen (max-width: 600px) {
      .act__r { grid-template-columns: 32px minmax(0, 1fr); align-items: start; }
      .act__r > .button, .act__r > .act__m { grid-column: 2; justify-self: start; }
    }

    /* Publish state: the table without its own frame - the panel is the frame. */
    .table--bare { padding: 0; border: 0; border-radius: 0; }
    .piece { display: flex; align-items: center; gap: 12px; min-inline-size: 0; }
    .piece img, .piece__none { flex: none; inline-size: 56px; aspect-ratio: 3 / 2; block-size: auto; object-fit: cover; border-radius: 6px; background: var(--folio-raised); }
    .piece__none { display: inline-grid; place-items: center; color: var(--folio-text-faint); font-size: 16px; }
    .piece > div { display: grid; min-inline-size: 0; }
    .piece a { color: var(--folio-text-title); text-decoration: none; }
    .piece a:hover { color: var(--folio-accent); }
    .piece b { font-weight: 600; overflow-wrap: anywhere; }
    .piece span { font-size: 12.5px; color: var(--folio-text-faint); overflow-wrap: anywhere; }
    .ibtn { position: relative; display: inline-grid; place-items: center; inline-size: 32px; block-size: 32px; border-radius: 9px; color: var(--folio-text-muted); font-size: 18px; text-decoration: none; transition: background var(--folio-duration-small) var(--folio-ease); }
    .ibtn::after { content: ""; position: absolute; inset: -6px; }
    .ibtn:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .ibtn:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    @container admin-screen (max-width: 600px) { .table--bare { padding: 0; } }
  `
})
export class AdminOverview {
  readonly session = inject(AdminSession);
  private readonly access = inject(AccountAccess);
  private readonly api = inject(AdminApi);
  private readonly studio = inject(StudioApi);
  private readonly system = inject(SystemApi);
  private readonly http = inject(HttpClient);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1`;

  readonly event = eventName;

  readonly visits = signal<VisitSummary | null>(null);
  /** Sixty days, for the trend against the thirty before and the sparkline's shape. */
  readonly window = signal<VisitSummary | null>(null);
  readonly pending = signal<{ items: Feedback[]; totalCount: number } | null>(null);
  readonly links = signal<ShareLink[] | null>(null);
  readonly work = signal<Pieces | null>(null);
  readonly drafts = signal<number | null>(null);
  readonly published = signal<number | null>(null);
  readonly chats = signal<ConversationSummary[] | null>(null);
  readonly parked = signal<{ items: Parked[]; totalCount: number } | null>(null);
  readonly audit = signal<AuditEntry[] | null>(null);
  readonly professions = signal<Profession[]>([]);
  readonly admin = signal(false);
  readonly retrying = signal(false);
  readonly failed = signal<Record<Part, boolean>>({ visits: false, feedback: false, links: false, work: false, chats: false, delivery: false, activity: false });

  readonly anyFailed = computed(() => Object.values(this.failed()).some(Boolean));

  /** "Good afternoon, Onise" - the hour where the owner is, the first name they gave. */
  readonly greeting = computed(() => {
    const h = new Date().getHours();
    const part = h < 5 ? 'Good evening' : h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening';
    const u = this.session.user();
    const first = (u?.displayName || '').trim().split(/\s+/)[0];
    return first ? `${part}, ${first}` : part;
  });

  /** Where the site stands, in one sentence: what is live, in draft, scheduled, and when it last changed. */
  readonly standing = computed(() => {
    const w = this.work();
    if (!w) return 'Reading where the site stands…';
    const bits: string[] = [];
    bits.push(`${count(this.published() ?? 0, 'piece')} published`);
    const d = this.drafts() ?? 0;
    if (d) bits.push(count(d, 'draft'));
    const next = this.scheduled()[0];
    if (next?.scheduledPublishAt) {
      const more = this.scheduled().length - 1;
      bits.push(`${more ? this.scheduled().length + ' scheduled, the first' : '1 scheduled'} for ${this.when(next.scheduledPublishAt)}`);
    }
    const last = this.lastChange();
    if (last) bits.push(`the site was last changed ${this.agoWords(last)}`);
    return bits.join(' · ') + '.';
  });

  readonly scheduled = computed(() => (this.work()?.items ?? [])
    .filter(p => p.scheduledPublishAt && p.state !== 'Published')
    .sort((a, b) => (a.scheduledPublishAt ?? '').localeCompare(b.scheduledPublishAt ?? '')));

  /** The newest change the page knows of: an edit to a piece, or the owner's last audited write. */
  private readonly lastChange = computed(() => {
    const times = (this.work()?.items ?? []).map(p => p.updatedAt ?? '').filter(Boolean);
    const a = this.mine()[0]?.at;
    if (a) times.push(a);
    return times.sort().pop() ?? null;
  });

  /** The last thirty days against the thirty before; nothing when there is no month before to compare. */
  readonly trend = computed(() => {
    const series = this.days(this.window());
    if (series.length < 60) return null;
    const before = series.slice(0, 30).reduce((n, d) => n + d.visits, 0);
    const now = series.slice(30).reduce((n, d) => n + d.visits, 0);
    if (!before) return null;
    const change = Math.round(((now - before) / before) * 100);
    return { pct: Math.abs(change), down: change < 0 };
  });

  /** The thirty days as a line and the ground under it, in a 200 x 28 box. */
  readonly spark = computed(() => {
    const series = this.days(this.window()).slice(-30);
    if (series.length < 2) return null;
    const peak = Math.max(1, ...series.map(d => d.visits));
    const step = 200 / (series.length - 1);
    const pts = series.map((d, i) => `${(i * step).toFixed(1)} ${(26 - (d.visits / peak) * 24).toFixed(1)}`);
    const line = 'M' + pts.join(' L');
    return { line, area: `${line} L200 28 L0 28 Z` };
  });

  readonly waitingChats = computed(() => (this.chats() ?? []).filter(c => c.hasPending && c.face === 'Owner').length);
  readonly opened = computed(() => (this.links() ?? []).reduce((n, l) => n + l.viewCount, 0));
  readonly activeLinks = computed(() => (this.links() ?? []).filter(l => l.isActive).length);
  readonly expiring = computed(() => {
    const week = Date.now() + 7 * 864e5;
    return (this.links() ?? []).filter(l => l.isActive && l.expiresAt && Date.parse(l.expiresAt) <= week).length;
  });
  readonly waitingKinds = computed(() => {
    const items = this.pending()?.items ?? [];
    const by = new Map<string, number>();
    for (const f of items) by.set(f.content.kind, (by.get(f.content.kind) ?? 0) + 1);
    const words: Record<string, [string, string]> = { Testimonial: ['testimonial', 'testimonials'], PrivateNote: ['note', 'notes'], Question: ['question', 'questions'] };
    return [...by.entries()].map(([k, n]) => `${n} ${(words[k] ?? [k.toLowerCase(), k.toLowerCase() + 's'])[n === 1 ? 0 : 1]}`).join(' · ') || 'awaiting a decision';
  });

  readonly loadingNeeds = computed(() => !this.pending() && !this.failed().feedback);
  readonly loadingDone = computed(() => this.admin() ? !this.audit() && !this.failed().activity : !this.links() && !this.failed().links);

  /** Each thing waiting on the owner, with its one action; the scheduled pieces last, with their date. */
  readonly needs = computed<Need[]>(() => {
    const out: Need[] = [];
    for (const f of (this.pending()?.items ?? []).slice(0, 3)) {
      const kind = kindLabel(f.content.kind).toLowerCase();
      out.push({
        key: 'f' + f.content.id, icon: 'inbox',
        title: `${kind === 'testimonial' ? 'A testimonial' : kind === 'question' ? 'A question' : 'A note'} from ${f.content.authorName || 'someone'}`,
        sub: `Waiting for your decision · ${this.agoWords(f.content.submittedAt)}`,
        action: { label: 'Decide', link: ['/admin/feedback', f.content.id] }
      });
    }
    for (const c of (this.chats() ?? []).filter(x => x.hasPending && x.face === 'Owner').slice(0, 2)) {
      out.push({
        key: 'c' + c.id, icon: 'message', title: 'Your copilot asks for a yes or no',
        sub: c.firstQuestion ? `About “${c.firstQuestion}”` : `Since ${this.agoWords(c.lastActivityAt)}`,
        action: { label: 'Answer', link: ['/admin/studio/assistant'], query: { conversation: c.id } }
      });
    }
    for (const m of (this.parked()?.items ?? []).slice(0, 2)) {
      out.push({
        key: 'm' + m.messageId, icon: 'bell', title: `${eventName(m.type)} did not go out`,
        sub: m.lastError ? `${this.firstLine(m.lastError)} · ${this.tries(m.attempts)}` : `It stopped after ${this.tries(m.attempts)}`,
        action: { label: 'Retry', run: () => void this.retry(m) }
      });
    }
    // A draft someone handed over: the owner publishes it, or sends it back (docs/ROLES.md).
    for (const p of this.handedOver().slice(0, 3)) {
      out.push({
        key: 'r' + p.id, icon: 'check', title: `${p.title} is ready to publish`,
        sub: `Handed over by ${this.helperName(p.readyById)} · ${this.agoWords(p.readyAt!)}`,
        action: { label: 'Review', link: ['/admin/work', p.id] }
      });
    }
    for (const p of this.scheduled().slice(0, 2)) {
      out.push({
        key: 's' + p.id, icon: 'folder', title: `${p.title} is scheduled`,
        sub: `Publishes ${this.when(p.scheduledPublishAt!)}`, meta: this.shortWhen(p.scheduledPublishAt!)
      });
    }
    return out;
  });

  /** The drafts handed over as ready, oldest first: the one waiting longest is answered first. */
  readonly handedOver = computed(() =>
    (this.work()?.items ?? []).filter(p => p.state === 'Draft' && p.readyAt)
      .sort((a, b) => a.readyAt!.localeCompare(b.readyAt!)));

  /** Someone who helps sees the drafts, newest change first. */
  readonly draftList = computed(() => (this.work()?.items ?? []).filter(p => p.state === 'Draft').slice(0, 8));

  /** Who helps, by account id, for "handed over by Nino"; read with the portfolio. */
  private readonly helpers = signal<Record<string, string>>({});
  helperName(id: string | null | undefined): string {
    return (id && this.helpers()[id]) || (id && id === this.session.user()?.userId ? 'you' : 'someone who helps');
  }

  /** The owner's own writes, newest first: not visitors' sessions, not sign-ins, not uploads in flight. */
  private readonly mine = computed(() => {
    const me = this.session.user()?.userId;
    return (this.audit() ?? []).filter(e => (!me || e.actorId === me) && !NOT_ACTIVITY.has(e.entityType) && this.meant(e));
  });

  readonly done = computed<Done[]>(() => {
    if (!this.admin()) {
      return (this.links() ?? []).filter(l => l.lastViewedAt)
        .sort((a, b) => (b.lastViewedAt ?? '').localeCompare(a.lastViewedAt ?? ''))
        .slice(0, 5)
        .map(l => ({ key: l.id, icon: 'share' as IconName, title: l.label, sub: `Opened ${count(l.viewCount, 'time')}`, at: l.lastViewedAt!, link: ['/admin/share-links', l.id] }));
    }
    const pieces = new Map((this.work()?.items ?? []).map(p => [sameId(p.id), p]));
    const links = new Map((this.links() ?? []).map(l => [sameId(l.id), l]));
    const notes = new Map((this.pending()?.items ?? []).map(f => [sameId(f.content.id), f]));
    const seen = new Set<string>();
    const out: Done[] = [];
    for (const e of this.mine()) {
      // One row per thing: five saves of the same piece in a minute are one change to it.
      const key = e.entityType + ':' + e.entityId;
      if (seen.has(key)) continue;
      seen.add(key);
      const id = sameId(e.entityId);
      const piece = e.entityType === 'WorkItem' ? pieces.get(id) : undefined;
      const link = e.entityType === 'ShareLink' ? links.get(id) : undefined;
      const note = e.entityType === 'Feedback' ? notes.get(id) : undefined;
      out.push({
        key: String(e.sequence),
        icon: ACTIVITY_ICON[e.entityType] ?? 'pencil',
        title: piece?.title ?? link?.label ?? (note ? `Feedback from ${note.content.authorName || 'someone'}` : null) ?? ACTIVITY_NAME[e.entityType] ?? this.words(e.entityType),
        sub: this.what(e),
        at: e.at,
        link: piece && e.action !== 'Deleted' ? ['/admin/work', piece.id] : link ? ['/admin/share-links', link.id] : note ? ['/admin/feedback', note.content.id] : undefined
      });
      if (out.length === 5) break;
    }
    return out;
  });

  /** The pieces by their last change, newest first: the six the owner most likely means. */
  readonly recent = computed(() => [...(this.work()?.items ?? [])]
    .sort((a, b) => (b.updatedAt ?? b.publishedAt ?? '').localeCompare(a.updatedAt ?? a.publishedAt ?? ''))
    .slice(0, 6));

  constructor() {
    void this.load();
    whileWatched(() => void this.load());
  }

  refresh(): void { void this.load(); }

  thumb(key: string): string { return this.api.mediaUrl(key); }
  sessions(n: number): string { return count(n, 'session'); }
  opens(n: number): string { return count(n, 'open'); }
  tries(n: number): string { return count(n, 'try', 'tries'); }

  /** The face a piece belongs to: the profession whose disciplines it shares, by its short name. */
  /** A row's "⋯" here: open the piece, or see it where readers do once it is published. */
  rowMenu(p: Piece): RowMenuItem[] {
    const items: RowMenuItem[] = [{ label: 'Edit', link: ['/admin/work', p.id] }];
    if (p.state === 'Published') items.push({ label: 'View on the site', href: `/work/${p.slug}` });
    return items;
  }

  face(p: Piece): string {
    const own = new Set(p.disciplineIds);
    const f = this.professions().find(x => x.disciplineIds.some(d => own.has(d)));
    return f ? (f.shortLabel || f.title) : '—';
  }

  stateLabel(p: Piece): string {
    if (p.state === 'Published') return 'Published';
    if (p.state === 'Archived') return 'Archived';
    if (p.scheduledPublishAt) return `Scheduled · ${this.shortWhen(p.scheduledPublishAt)}`;
    return 'Draft';
  }

  stateClass(p: Piece): string {
    if (p.state === 'Published') return 'state--published';
    if (p.state === 'Archived') return 'state--archived';
    return p.scheduledPublishAt ? 'state--scheduled' : 'state--draft';
  }

  updated(p: Piece): string {
    const at = p.updatedAt ?? p.publishedAt;
    if (!at) return '—';
    const day = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
    const diff = Math.round((day(new Date()) - day(new Date(at))) / 864e5);
    if (diff === 0) return 'today';
    if (diff === 1) return 'yesterday';
    return new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  /** The piece's own page among the thirty days' most visited, else a dash: fewer than the tenth. */
  views(p: Piece): string {
    if (p.state !== 'Published') return '—';
    const hit = this.visits()?.topPages.find(e => e.key === `/work/${p.slug}`);
    return hit ? hit.count.toLocaleString('en-GB') : '—';
  }

  /** "2 h", "3 d", "now" - the age of a row, short enough for its column. */
  ago(at: string): string {
    const s = Math.max(0, (Date.now() - Date.parse(at)) / 1000);
    if (s < 60) return 'now';
    if (s < 3600) return `${Math.floor(s / 60)} min`;
    if (s < 86400) return `${Math.floor(s / 3600)} h`;
    if (s < 86400 * 30) return `${Math.floor(s / 86400)} d`;
    return new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  agoWords(at: string): string {
    const s = Math.max(0, (Date.now() - Date.parse(at)) / 1000);
    if (s < 60) return 'just now';
    if (s < 3600) return `${count(Math.floor(s / 60), 'minute')} ago`;
    if (s < 86400) return `${count(Math.floor(s / 3600), 'hour')} ago`;
    if (s < 86400 * 2) return 'yesterday';
    if (s < 86400 * 30) return `${Math.floor(s / 86400)} days ago`;
    return `on ${new Date(at).toLocaleDateString('en-GB', { day: 'numeric', month: 'long' })}`;
  }

  /** "Friday 10:00" within the week, else "12 October 10:00". */
  private when(at: string): string {
    const d = new Date(at);
    const soon = d.getTime() - Date.now() < 6 * 864e5;
    const time = d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
    return soon ? `${d.toLocaleDateString('en-GB', { weekday: 'long' })} ${time}`
      : `${d.toLocaleDateString('en-GB', { day: 'numeric', month: 'long' })} ${time}`;
  }

  private shortWhen(at: string): string {
    const d = new Date(at);
    const soon = d.getTime() - Date.now() < 6 * 864e5;
    const time = d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
    return soon ? `${d.toLocaleDateString('en-GB', { weekday: 'short' })} ${time}`
      : `${d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })} ${time}`;
  }

  /** A write the owner meant: anything but a change to bookkeeping columns alone. */
  private meant(e: AuditEntry): boolean {
    if (e.action !== 'Modified') return true;
    return (e.changedProperties ?? '').split(',').map(c => c.trim()).some(c => c && !QUIET_COLUMNS.has(c));
  }

  /** "Changed: title, summary" - the columns that moved, in words, the bookkeeping ones left out. */
  private what(e: AuditEntry): string {
    if (e.action === 'Added') return 'Created';
    if (e.action === 'Deleted') return 'Deleted';
    const cols = (e.changedProperties ?? '').split(',').map(c => c.trim()).filter(c => c && !QUIET_COLUMNS.has(c)).map(c => this.words(c.replace(/^_+/, '')).toLowerCase());
    const unique = [...new Set(cols)];
    if (!unique.length) return 'Changed';
    return 'Changed: ' + (unique.length > 4 ? unique.slice(0, 4).join(', ') + ` and ${unique.length - 4} more` : unique.join(', '));
  }

  private words(name: string): string {
    const spaced = name.replace(/Json$/, '').replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/_/g, ' ').trim();
    return spaced.charAt(0).toUpperCase() + spaced.slice(1);
  }

  /** The error's first line, whole - the row wraps it rather than cutting it. */
  private firstLine(text: string): string {
    return text.split('\n')[0].trim();
  }

  /** Every calendar day of a summary's window, oldest first, a day with no row counted as nought. */
  private days(v: VisitSummary | null): { date: string; visits: number }[] {
    if (!v) return [];
    const byDate = new Map(v.series.map(d => [d.date, d.visits]));
    const out: { date: string; visits: number }[] = [];
    const day = new Date(v.from + 'T00:00:00Z');
    const end = new Date(v.to + 'T00:00:00Z');
    while (day <= end && out.length < 400) {
      const key = day.toISOString().slice(0, 10);
      out.push({ date: key, visits: byDate.get(key) ?? 0 });
      day.setUTCDate(day.getUTCDate() + 1);
    }
    return out;
  }

  private async retry(m: Parked): Promise<void> {
    if (this.retrying()) return;
    this.retrying.set(true);
    try { await firstValueFrom(this.system.retryOutbox(m.messageId)); } catch { /* the row stays; the delivery screen says why */ }
    finally { this.retrying.set(false); }
    await this.load();
  }

  /**
   * Every part at once. Each keeps what it last showed until its new answer arrives, so a
   * refresh never blanks the page, and a part that failed before is cleared when it answers.
   */
  private async load(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const admin = await this.access.check().catch(() => false);
    this.admin.set(admin);
    const part = <T>(k: Part, call: Observable<T>, into: (v: T) => void) =>
      firstValueFrom(call).then(
        v => { into(v); this.failed.update(f => ({ ...f, [k]: false })); },
        () => this.failed.update(f => ({ ...f, [k]: true })));
    const visits = (days: number) => this.http.get<VisitSummary>(`${this.base}/portfolios/${id}/visits/summary`, { params: new HttpParams().set('days', days) });
    const pieces = (state: string | null, size: number) => {
      let params = new HttpParams().set('page', 1).set('size', size);
      if (state) params = params.set('state', state);
      return this.http.get<Pieces>(`${this.base}/portfolios/${id}/work`, { params });
    };
    if (this.session.helping()) {
      await Promise.all([
        part('work', pieces(null, 50), v => this.work.set(v)),
        part('work', pieces('Draft', 1), v => this.drafts.set(v.totalCount)),
        part('work', pieces('Published', 1), v => this.published.set(v.totalCount)),
        firstValueFrom(this.api.portfolio(id)).then(p => this.professions.set(p.content.professions ?? []), () => { /* a dash */ })
      ]);
      return;
    }
    const calls: Promise<void>[] = [
      part('visits', visits(30), v => this.visits.set(v)),
      part('visits', visits(60), v => this.window.set(v)),
      part('feedback', this.http.get<{ items: Feedback[]; totalCount: number }>(`${this.base}/portfolios/${id}/feedback`, { params: new HttpParams().set('status', 'Pending').set('size', 20) }), v => this.pending.set(v)),
      part('links', this.http.get<ShareLink[]>(`${this.base}/portfolios/${id}/share-links`), v => this.links.set(v)),
      part('work', pieces(null, 50), v => this.work.set(v)),
      // Counted on the server by state, so archived pieces are not drafts and no page limit hides one.
      part('work', pieces('Draft', 1), v => this.drafts.set(v.totalCount)),
      part('work', pieces('Published', 1), v => this.published.set(v.totalCount)),
      part('chats', this.studio.conversations(id, 200), v => this.chats.set(v)),
      firstValueFrom(this.api.portfolio(id)).then(p => {
        this.professions.set(p.content.professions ?? []);
        this.helpers.set(Object.fromEntries((p.collaborators ?? []).map(c => [c.userId, c.displayName])));
      }, () => { /* the face column says a dash */ })
    ];
    if (admin) {
      calls.push(part('delivery', this.system.outbox('parked', 1, 5), v => this.parked.set(v)));
      calls.push(part('activity', this.system.audit({}, 1, 100), v => this.audit.set(v.items)));
    }
    await Promise.all(calls);
  }
}
