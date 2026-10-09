import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Icon, IconName } from 'design';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi, CvLensSettings, CvSectionSetting, PortfolioAdmin } from '../admin-api';
import { AdminSession } from '../admin-session';
import { NotificationsApi } from '../notifications/notifications-api';
import { count } from '../shared/plural';
import { SectionTabs } from '../shared/section-tabs';
import { unsavedGuard } from '../shared/unsaved';
import { allWork, problemText } from '../site/site-api';

type Lens = 'Recruiter' | 'Engineer' | 'Client';

const LENSES: readonly { lens: Lens; name: string; who: string }[] = [
  { lens: 'Recruiter', name: 'For a recruiter', who: 'One page: results, stack, dates.' },
  { lens: 'Engineer', name: 'For an engineer', who: 'Depth: repositories and decisions.' },
  { lens: 'Client', name: 'For a client', who: 'Outcomes: media and design first.' }
];

/** The parts a CV is made of, with the name, the icon and the screen each one is written on. */
const PARTS: Record<string, { name: string; icon: IconName; edit: string | null }> = {
  Summary: { name: 'Summary', icon: 'user', edit: '/admin/profile' },
  Experience: { name: 'Experience', icon: 'briefcase', edit: '/admin/history/experience' },
  Projects: { name: 'Selected work', icon: 'folder', edit: null },
  Education: { name: 'Education', icon: 'graduation', edit: '/admin/history/education' },
  Certificates: { name: 'Certificates', icon: 'certificate', edit: '/admin/history/certificates' },
  Skills: { name: 'Skills', icon: 'wrench', edit: '/admin/history/skills' },
  Languages: { name: 'Languages', icon: 'languages', edit: '/admin/history/languages' },
  Awards: { name: 'Awards', icon: 'award', edit: '/admin/history/awards' }
};

interface Draft {
  headline: string;
  sections: CvSectionSetting[];
  projects: string[];
  attachPdfToFirstAnswer: boolean;
}

/**
 * How each CV is shaped, one lens at a time (sheet section 18b). The site decides what the CV
 * says from the same records the pages read; this decides what it shows: a headline written for
 * this reader, the parts and their order, the pieces to put forward (picked from the owner's own
 * work, never typed). Nothing here can put a word on the CV that is not on the site.
 *
 * Every lens is answered by the server, shaped or default, so no lens is ever empty; a lens the
 * owner never touched prints everything in the record's own order. Changes are kept per lens
 * until Save, which sends every lens that changed.
 *
 * The rail draws the CV as it stands in this screen - the unsaved headline, order and picks - from
 * the owner's own records; Preview and Save as PDF open the site's CV, which prints what is saved.
 */
@Component({
  selector: 'folio-admin-cv-settings',
  imports: [SectionTabs, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head cv__head">
        <div>
          <h1 class="screen__title">CV</h1>
          <p class="screen__lead">One CV per reader, built from the same records as the site. Print it, save it as a PDF, or let a reader request it from the Contact page.</p>
        </div>
        @if (loaded()) {
          <div class="actions cv__acts">
            <a class="button button--quiet" [routerLink]="['/cv']" [queryParams]="cvQuery(false)" target="_blank" rel="noopener"><folio-icon name="eye" />Preview</a>
            <a class="button button--quiet" [routerLink]="['/cv']" [queryParams]="cvQuery(true)" target="_blank" rel="noopener"><folio-icon name="download" />Save as PDF</a>
            @if (dirtyLenses().length) {
              <button class="button button--quiet" type="button" (click)="discard()" [disabled]="busy()">Discard</button>
            }
            <button class="button" type="button" (click)="save()" [disabled]="busy() || !dirtyLenses().length">{{ busy() ? 'Saving…' : 'Save' }}</button>
          </div>
        }
      </header>
      <folio-admin-tabs />

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (!loaded()) {
        <p class="empty">Reading the CV settings…</p>
      } @else {
        @let d = draft();
        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        @if (dirtyLenses().length) { <p class="cv__unsaved" role="status"><span class="cv__dot" aria-hidden="true"></span>{{ unsavedLine() }}</p> }

        <div class="cv">
          <div class="cv__main">
            <section class="panel" aria-labelledby="cv-which">
              <div class="panel__h"><h2 class="panel__title" id="cv-which">Which CV</h2><span class="panel__aside">A lens picks the wording and the order</span></div>
              <div class="cv__row">
                <label class="field">
                  <span class="field__label">Lens</span>
                  <select class="input" (change)="lens.set(asLens($event))">
                    @for (l of lenses; track l.lens) {
                      <option [value]="l.lens" [selected]="l.lens === lens()">{{ l.name }}{{ dirtyLenses().includes(l.lens) ? ' · unsaved' : '' }}</option>
                    }
                  </select>
                  <span class="field__help">{{ who() }}</span>
                </label>
                <label class="field">
                  <span class="field__label">Language <em>for the preview and the PDF</em></span>
                  <select class="input" (change)="language.set(asSelect($event).value)">
                    @for (l of languages(); track l.code) {
                      <option [value]="l.code" [selected]="l.code === language()">{{ l.name }}</option>
                    }
                  </select>
                  <span class="field__help">A line with no translation prints in {{ defaultLanguageName() }}.</span>
                </label>
              </div>
              <label class="field">
                <span class="field__label">Headline for this CV</span>
                <input class="input" [value]="d.headline" (input)="patch({ headline: asInput($event).value })" maxlength="120" [placeholder]="profileHeadline() || 'e.g. Backend engineer who ships films'" />
                <span class="field__help">
                  @if (profileHeadline(); as h) { Empty keeps the profile's own: “{{ h }}” } @else { Empty keeps the profile's headline, which is empty too. }
                </span>
              </label>
            </section>

            <section class="panel" aria-labelledby="cv-parts">
              <div class="panel__h"><h2 class="panel__title" id="cv-parts">Sections and order</h2><span class="panel__aside">Switch off what this reader does not need</span></div>
              <ol class="secs">
                @for (s of d.sections; track s.section; let i = $index, first = $first, last = $last) {
                  <li class="sec" [class.sec--off]="!s.visible">
                    <span class="sec__tile" aria-hidden="true"><folio-icon [name]="partIcon(s.section)" /></span>
                    <span class="sec__text">
                      <b>{{ partName(s.section) }}</b>
                      <span [class.sec__warn]="s.visible && partEmpty(s.section)">{{ partLine(s.section) }}</span>
                    </span>
                    <span class="sec__acts">
                      <label class="check check--switch sec__switch">
                        <input type="checkbox" [checked]="s.visible" (change)="toggleSection(i, asInput($event).checked)" [attr.aria-label]="'Print ' + partName(s.section)" />
                        <span class="sec__state" aria-hidden="true">{{ s.visible ? 'On' : 'Off' }}</span>
                      </label>
                      <button class="ibtn ibtn--small" type="button" (click)="moveSection(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + partName(s.section) + ' up'"><folio-icon name="chevron-up" /></button>
                      <button class="ibtn ibtn--small" type="button" (click)="moveSection(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + partName(s.section) + ' down'"><folio-icon name="chevron-down" /></button>
                      @if (partEdit(s.section); as to) {
                        <a class="button button--quiet button--small" [routerLink]="to" [attr.aria-label]="'Edit ' + partName(s.section)">Edit</a>
                      } @else {
                        <button class="button button--quiet button--small" type="button" (click)="toPieces()" aria-label="Choose the pieces of work">Choose</button>
                      }
                    </span>
                  </li>
                }
              </ol>
            </section>

            <section class="panel" id="cv-pieces" aria-labelledby="cv-pieces-h">
              <div class="panel__h">
                <h2 class="panel__title" id="cv-pieces-h">Projects on this CV</h2>
                <span class="panel__aside">{{ d.projects.length }} of at most {{ max }}; none lets the lens make its own cut</span>
              </div>
              @if (work().length) {
                <div class="chips" role="group" aria-label="Your work: pick what this CV puts forward">
                  @for (w of work(); track w.id) {
                    <button type="button" class="chip" [class.on]="d.projects.includes(w.id)" [attr.aria-pressed]="d.projects.includes(w.id)"
                            (click)="togglePick(w.id)" [disabled]="!d.projects.includes(w.id) && full()">
                      {{ w.title }}@if (w.state !== 'Published') { <small>{{ w.state }}</small> }
                    </button>
                  }
                </div>
              } @else {
                <p class="empty">No work yet: a piece put forward is picked from the work list.</p>
              }
              @if (d.projects.length) {
                <h3 class="cv__sub">In this order</h3>
                <ol class="picks">
                  @for (id of d.projects; track id; let i = $index, first = $first, last = $last) {
                    <li class="pick">
                      <span class="pick__pos">{{ i + 1 }}</span>
                      @if (byId().get(id); as w) {
                        <span class="pick__thumb">@if (thumb(w); as src) { <img [src]="src" alt="" loading="lazy" /> }</span>
                        <span class="pick__text">
                          <a [routerLink]="['/admin/work', w.id]">{{ w.title }}</a>
                          @if (w.state !== 'Published') { <small class="note">{{ w.state }}: not on the CV until it is published</small> }
                        </span>
                        <span class="pick__acts">
                          <button class="ibtn ibtn--small" type="button" (click)="moveProject(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + w.title + ' up'"><folio-icon name="chevron-up" /></button>
                          <button class="ibtn ibtn--small" type="button" (click)="moveProject(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + w.title + ' down'"><folio-icon name="chevron-down" /></button>
                          <button class="ibtn ibtn--small" type="button" (click)="dropProject(id)" [attr.aria-label]="'Take ' + w.title + ' off this CV'"><folio-icon name="close" /></button>
                        </span>
                      } @else {
                        <span class="pick__thumb"></span>
                        <span class="pick__text note note--bad">A piece that is no longer in the work list</span>
                        <span class="pick__acts">
                          <button class="ibtn ibtn--small" type="button" (click)="dropProject(id)" aria-label="Take the missing piece off this CV"><folio-icon name="close" /></button>
                        </span>
                      }
                    </li>
                  }
                </ol>
              } @else {
                <p class="field__help">No pick: the lens chooses. A recruiter gets four across every practice; the others get everything published.</p>
              }
            </section>

            <section class="panel" aria-labelledby="cv-req">
              <div class="panel__h"><h2 class="panel__title" id="cv-req">Requests</h2><span class="panel__aside">What a reader gets from the Contact page</span></div>
              <div class="sec sec--flat">
                <span class="sec__tile" aria-hidden="true"><folio-icon name="mail" /></span>
                <span class="sec__text">
                  <b>Readers can request the CV by email</b>
                  <span>{{ emailLine() }}</span>
                </span>
                <span class="sec__acts">
                  @if (emailReady() !== null) {
                    <span class="state" [class.state--ok]="emailReady()" [class.state--draft]="!emailReady()">{{ emailReady() ? 'On' : 'Off' }}</span>
                  }
                </span>
              </div>
              <p class="field__help">
                A reader who asks gets a signed link to the recruiter's CV that works for 14 days: a link, never an attachment, so it can be taken back.
                Each one is listed under <a routerLink="/admin/share-links">Share links</a> with who opened it, and you hear about it the way <a routerLink="/admin/notifications">Notifications</a> says.
              </p>
              @if (emailReady() === false) {
                <div class="actions"><a class="button button--quiet button--small" routerLink="/admin/notifications" fragment="setup-channels"><folio-icon name="mail" />Set up email</a></div>
              }
            </section>
          </div>

          <aside class="cv__rail" aria-label="The CV as it stands">
            <div class="rail__box">
              <div class="rail__h"><h2>Preview</h2><span class="meta">A4 · {{ lensName() }}</span></div>
              <div class="paper">
                <b class="paper__name">{{ fullName() }}</b>
                @if (d.headline.trim() || profileHeadline(); as h) { <span class="paper__head">{{ h }}</span> }
                <span class="paper__rule" aria-hidden="true"></span>
                @for (s of shownParts(); track s) {
                  <span class="paper__part">{{ partName(s) }}</span>
                  @for (line of paperLines(s); track $index) { <span class="paper__line">{{ line }}</span> }
                } @empty {
                  <span class="paper__line">Every part is switched off: the CV prints the name and the headline only.</span>
                }
              </div>
              @if (dirtyLenses().length) { <p class="rail__hint">The site prints what is saved: save to see these changes there.</p> }
              <a class="button button--quiet button--small" [routerLink]="['/cv']" [queryParams]="cvQuery(false)" target="_blank" rel="noopener">Open the print view<folio-icon name="external" /></a>
            </div>
            <div class="rail__box">
              <div class="rail__h"><h2>Fill from a CV</h2></div>
              <p class="rail__p">Upload a PDF CV: the records it finds are proposed, and nothing is written until you confirm each one.</p>
              <a class="button button--quiet button--small" routerLink="/admin/studio/cv-import"><folio-icon name="upload" />Upload a CV…</a>
            </div>
          </aside>
        </div>

        <!-- Under 900 the head scrolls away with the page, so the changes keep their own bar at the bottom. -->
        @if (dirtyLenses().length) {
          <div class="cv__dock" role="region" aria-label="Unsaved changes">
            <span class="cv__unsaved"><span class="cv__dot" aria-hidden="true"></span>{{ dirtyLenses().length === 1 ? 'Unsaved changes' : count(dirtyLenses().length, 'lens', 'lenses') + ' changed' }}</span>
            <span class="cv__dockacts">
              <button class="button button--quiet button--small" type="button" (click)="discard()" [disabled]="busy()">Discard</button>
              <button class="button button--small" type="button" (click)="save()" [disabled]="busy()">{{ busy() ? 'Saving…' : 'Save' }}</button>
            </span>
          </div>
        }
      }
    </div>
  `,
  styles: `
    /* On a wide screen the head stays under the top bar while the lens is shaped, so Save is one
       click away; narrower, it would cover a third of the screen, and the dock below takes over. */
    @container admin-screen (min-width: 900px) {
      .cv__head {
        position: sticky; inset-block-start: 56px; z-index: 20;
        margin-block: -8px -12px; padding-block: 8px 12px;
        background: color-mix(in oklab, var(--folio-bg) 92%, transparent); backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
      }
    }
    .cv__dock {
      position: sticky; inset-block-end: 0; z-index: 20;
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px 12px;
      margin-inline: -4px; padding: 10px 12px calc(10px + env(safe-area-inset-bottom, 0px));
      border: 1px solid var(--folio-border); border-radius: 14px;
      background: color-mix(in oklab, var(--folio-surface) 94%, transparent); backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
      box-shadow: 0 8px 24px rgb(11 12 15 / 0.12);
    }
    .cv__dockacts { display: flex; gap: 8px; }
    @container admin-screen (min-width: 900px) { .cv__dock { display: none; } }
    .cv__unsaved { display: flex; align-items: center; gap: 8px; margin: 0; font-size: 13.5px; color: var(--folio-text-muted); }
    .cv__dot { inline-size: 6px; block-size: 6px; border-radius: 50%; background: var(--admin-warn); flex-shrink: 0; }

    /* The settings beside the rail: 1fr + 300 when the screen has the room, one column under it. */
    .cv { display: grid; grid-template-columns: minmax(0, 1fr); gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .cv { grid-template-columns: minmax(0, 1fr) 300px; } }
    .cv__main { display: grid; gap: 16px; min-inline-size: 0; }
    .panel__h { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 4px 12px; }
    .panel__aside { font-size: 13px; color: var(--folio-text-muted); }
    .cv__row { display: grid; gap: 16px; }
    @container admin-screen (min-width: 600px) { .cv__row { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } }
    .cv__sub { margin: 4px 0 0; font-size: 13px; font-weight: 600; color: var(--folio-text-title); }

    /* A part of the CV: its tile, its name and what it holds, then on/off, the order and Edit. */
    .secs, .picks { list-style: none; margin: 0; padding: 0; display: grid; }
    .sec { display: grid; grid-template-columns: 36px minmax(0, 1fr); align-items: center; gap: 10px 12px; padding-block: 12px; border-block-end: 1px solid var(--folio-border); }
    .sec:last-child, .sec--flat { border-block-end: 0; }
    .sec--flat { padding-block: 0; }
    .sec__tile { display: grid; place-items: center; inline-size: 36px; block-size: 36px; border-radius: 10px; background: var(--folio-ground); color: var(--folio-text-muted); font-size: 18px; }
    .sec__text { display: grid; gap: 2px; min-inline-size: 0; }
    .sec__text b { font-size: 14.5px; font-weight: 600; color: var(--folio-text-title); }
    .sec__text span { font-size: 13px; line-height: 1.45; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .sec__text .sec__warn { color: var(--admin-warn); }
    .sec--off .sec__tile { opacity: 0.5; }
    .sec--off .sec__text b { color: var(--folio-text-muted); }
    .sec__acts { grid-column: 1 / -1; display: flex; flex-wrap: wrap; align-items: center; justify-content: flex-end; gap: 6px; }
    .sec__switch { min-block-size: 32px; margin-inline-end: 6px; gap: 8px; }
    .sec__state { font-size: 13px; color: var(--folio-text-muted); min-inline-size: 2.2em; }
    .sec__acts > .button { min-inline-size: 76px; }
    @container admin-screen (min-width: 600px) {
      .sec { grid-template-columns: 36px minmax(0, 1fr) auto; }
      .sec__acts { grid-column: auto; }
    }

    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip {
      display: inline-flex; align-items: center; gap: 6px; min-block-size: 32px; padding: 4px 12px;
      border: 1px solid var(--folio-border); border-radius: 999px; background: var(--folio-surface);
      font: inherit; font-size: 13.5px; font-weight: 500; line-height: 1.3; color: var(--folio-text-muted); cursor: pointer; text-align: start;
    }
    .chip small { font-family: var(--folio-font-mono); font-size: 10.5px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .chip:hover:not(:disabled) { border-color: var(--folio-control); color: var(--folio-text-title); }
    .chip.on { background: var(--folio-text-title); border-color: var(--folio-text-title); color: var(--folio-bg); }
    .chip.on small { color: color-mix(in oklab, var(--folio-bg) 70%, transparent); }
    .chip:disabled { opacity: 0.45; cursor: not-allowed; }
    .chip:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .pick { display: grid; grid-template-columns: 1.5ch 56px minmax(0, 1fr); align-items: center; gap: 8px 12px; padding-block: 10px; border-block-end: 1px solid var(--folio-border); }
    .pick:last-child { border-block-end: 0; }
    .pick__pos { font-family: var(--folio-font-mono); font-size: 12px; font-variant-numeric: tabular-nums; color: var(--folio-text-faint); }
    .pick__thumb { inline-size: 56px; aspect-ratio: 4 / 3; border-radius: 8px; background: var(--folio-ground); overflow: hidden; }
    .pick__thumb img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .pick__text { display: grid; gap: 2px; min-inline-size: 0; overflow-wrap: anywhere; }
    .pick__text small { font-size: 12.5px; }
    .pick__acts { grid-column: 1 / -1; display: flex; justify-content: flex-end; gap: 4px; }
    @container admin-screen (min-width: 600px) {
      .pick { grid-template-columns: 1.5ch 56px minmax(0, 1fr) auto; }
      .pick__acts { grid-column: auto; }
    }

    .cv__rail { display: grid; gap: 12px; min-inline-size: 0; }
    @container admin-screen (min-width: 900px) { .cv__rail { position: sticky; inset-block-start: 148px; } }
    .rail__box { display: grid; gap: 10px; padding: 16px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface); }
    .rail__box > .button { inline-size: 100%; justify-content: center; }
    .rail__h { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
    .rail__h h2 { margin: 0; font-size: 14.5px; font-weight: 600; color: var(--folio-text-title); }
    .meta { font-family: var(--folio-font-mono); font-size: 11.5px; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .rail__p { margin: 0; font-size: 14px; line-height: 1.5; color: var(--folio-text-muted); }
    .rail__hint { margin: 0; font-size: 12.5px; line-height: 1.45; color: var(--admin-warn); }

    /* The sheet in small: white paper in both themes, the way it prints. */
    .paper {
      display: grid; gap: 3px; align-content: start; min-block-size: 220px; padding: 18px 16px;
      border: 1px solid var(--folio-border); border-radius: 6px; background: #FFFFFF; color: #23252B;
      box-shadow: 0 1px 2px rgb(11 12 15 / 0.06);
    }
    .paper__name { font-size: 15px; font-weight: 700; letter-spacing: -0.01em; color: #0B0C0F; overflow-wrap: anywhere; }
    .paper__head { font-size: 12px; line-height: 1.4; color: #575C68; overflow-wrap: anywhere; }
    .paper__rule { block-size: 1px; margin-block: 8px 4px; background: #E2E4E9; }
    .paper__part { margin-block-start: 6px; font-family: var(--folio-font-mono); font-size: 11px; letter-spacing: 0.08em; text-transform: uppercase; color: #575C68; }
    .paper__line { font-size: 11.5px; line-height: 1.4; color: #23252B; overflow-wrap: anywhere; }

    @container admin-screen (max-width: 600px) {
      .cv__acts { inline-size: 100%; }
      .cv__acts > * { flex: 1 1 auto; }
    }
  `
})
export class CvSettingsScreen {
  private readonly api = inject(AdminApi);
  private readonly channels = inject(NotificationsApi);
  private readonly session = inject(AdminSession);

  readonly lenses = LENSES;
  readonly max = 8;
  readonly count = count;

  readonly lens = signal<Lens>('Recruiter');
  readonly language = signal('en');
  readonly portfolio = signal<PortfolioAdmin | null>(null);
  readonly work = signal<WorkItemSummary[]>([]);
  readonly saved = signal<Record<string, Draft> | null>(null);
  readonly drafts = signal<Record<string, Draft>>({});
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  /** Whether the server can send mail, which is what puts the request form on the Contact page; null until known. */
  readonly emailReady = signal<boolean | null>(null);

  readonly loaded = computed(() => this.saved() !== null);
  readonly draft = computed(() => this.drafts()[this.lens()]);
  readonly lensName = computed(() => LENSES.find(l => l.lens === this.lens())!.name.replace(/^For an? /, ''));
  readonly who = computed(() => LENSES.find(l => l.lens === this.lens())!.who);
  readonly byId = computed(() => new Map(this.work().map(w => [w.id, w])));
  readonly full = computed(() => (this.draft()?.projects.length ?? 0) >= this.max);
  readonly dirtyLenses = computed<Lens[]>(() => {
    const saved = this.saved();
    if (!saved) return [];
    return LENSES.map(l => l.lens).filter(l => JSON.stringify(this.drafts()[l]) !== JSON.stringify(saved[l]));
  });
  readonly unsavedLine = computed(() => {
    const names = this.dirtyLenses().map(l => LENSES.find(x => x.lens === l)!.name.replace('For ', ''));
    return `Unsaved changes in the CV for ${names.length > 1 ? names.slice(0, -1).join(', ') + ' and ' + names.at(-1) : names[0]}.`;
  });

  private readonly content = computed(() => this.portfolio()?.content ?? null);
  readonly fullName = computed(() => this.content()?.fullName ?? '');
  readonly profileHeadline = computed(() => this.content()?.headline?.trim() ?? '');
  /** The site's languages, each in its own name: the default first, then its translations. */
  readonly languages = computed(() => {
    const c = this.content();
    const codes = [c?.defaultLocale ?? 'en', ...(c?.translations ?? [])].filter((x, i, all) => all.indexOf(x) === i);
    return codes.map(code => ({ code, name: ownName(code) }));
  });
  readonly defaultLanguageName = computed(() => ownName(this.content()?.defaultLocale ?? 'en'));
  readonly shownParts = computed(() => (this.draft()?.sections ?? []).filter(s => s.visible).map(s => s.section));
  readonly emailLine = computed(() => {
    const ready = this.emailReady();
    if (ready === null) return 'Checking whether the site can send email…';
    return ready
      ? 'The form is on the Contact page.'
      : 'Email is not set up on the server, so the Contact page leaves the form out.';
  });

  private readonly guard = unsavedGuard(() => this.dirtyLenses().length > 0, () => `the CV for ${this.dirtyLenses().join(', ')}`);
  askLeave() { return this.guard.ask(); }

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  reload(): void {
    const id = this.portfolioId();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    firstValueFrom(this.channels.integrations()).then(
      i => this.emailReady.set(i.channels.some(c => c.channel === 'Email' && c.configured)),
      () => this.emailReady.set(null));
    try {
      const [settings, work, portfolio] = await Promise.all([
        firstValueFrom(this.api.cvSettings(id)), allWork(this.api, id), firstValueFrom(this.api.portfolio(id))
      ]);
      const byLens: Record<string, Draft> = {};
      for (const l of settings.lenses) {
        byLens[l.lens] = { headline: l.headline ?? '', sections: l.sections.map(s => ({ ...s })), projects: [...l.projects], attachPdfToFirstAnswer: l.attachPdfToFirstAnswer };
      }
      this.work.set(work);
      this.portfolio.set(portfolio);
      this.language.set(portfolio.content.defaultLocale || 'en');
      this.saved.set(byLens);
      this.drafts.set(structuredClone(byLens));
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  partName(section: string): string { return PARTS[section]?.name ?? section; }
  partIcon(section: string): IconName { return PARTS[section]?.icon ?? 'page'; }
  partEdit(section: string): string | null { return PARTS[section]?.edit ?? null; }

  /** How many records a part holds, from the owner's own copy; null for the parts that are not a list. */
  private records(section: string): number | null {
    const c = this.content();
    if (!c) return null;
    switch (section) {
      case 'Experience': return c.experience.length;
      case 'Education': return c.education.length;
      case 'Certificates': return c.certificates.length;
      case 'Skills': return c.skills.length;
      case 'Languages': return c.languages.length;
      case 'Awards': return this.portfolio()?.awards?.length ?? 0;
      default: return null;
    }
  }

  /** A part with nothing to print: switched on, it prints no heading at all. */
  partEmpty(section: string): boolean {
    if (section === 'Summary') return !this.content()?.bio?.trim();
    return this.records(section) === 0;
  }

  /** The line under a part's name: what it holds, so an empty part is seen before it is printed. */
  partLine(section: string): string {
    switch (section) {
      case 'Summary': return this.content()?.bio?.trim() ? "From your profile's bio" : 'Empty: your profile has no bio yet';
      case 'Projects': {
        const n = this.draft()?.projects.length ?? 0;
        return n ? `${count(n, 'piece')} picked below` : "The lens's own cut, or pick below";
      }
      case 'Experience': return count(this.records(section), 'role', 'roles', 'No roles yet: nothing prints');
      case 'Education': return count(this.records(section), 'place of study', 'places of study', 'No education yet: nothing prints');
      case 'Certificates': return count(this.records(section), 'certificate', 'certificates', 'No certificates yet: nothing prints');
      case 'Skills': return count(this.records(section), 'skill', 'skills', 'No skills yet: nothing prints');
      case 'Languages': return count(this.records(section), 'language', 'languages', 'No languages yet: nothing prints');
      case 'Awards': return count(this.records(section), 'award', 'awards', 'No awards yet: nothing prints');
      default: return '';
    }
  }

  /** What the small sheet shows under a part: the first lines of the real records. */
  paperLines(section: string): string[] {
    const c = this.content();
    if (!c) return [];
    switch (section) {
      case 'Summary': {
        const bio = c.bio?.trim();
        return bio ? [bio.split(/(?<=[.!?])\s/)[0]] : [];
      }
      case 'Experience': return c.experience.slice(0, 2).map(e => `${e.role}, ${e.company}`);
      case 'Education': return c.education.slice(0, 2).map(e => `${e.program}, ${e.institution}`);
      case 'Certificates': return c.certificates.slice(0, 2).map(x => `${x.title}, ${x.issuer}`);
      case 'Skills': return listLine(c.skills.map(s => s.technologyName ?? '').filter(Boolean), 6);
      case 'Languages': return listLine(c.languages.map(l => l.name), 6);
      case 'Awards': return (this.portfolio()?.awards ?? []).slice(0, 2).map(a => a.title);
      case 'Projects': {
        const picked = this.draft()?.projects ?? [];
        return picked.length
          ? picked.slice(0, 3).map(id => this.byId().get(id)?.title ?? '').filter(Boolean)
          : ["The lens's own cut"];
      }
      default: return [];
    }
  }

  cvQuery(print: boolean): Record<string, string> {
    return print ? { lens: this.lens(), lang: this.language(), print: '1' } : { lens: this.lens(), lang: this.language() };
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
  asLens(e: Event): Lens { return (e.target as HTMLSelectElement).value as Lens; }
  thumb(w: WorkItemSummary): string | null { return w.coverImage ? this.api.mediaUrl(w.coverImage.storageKey) : null; }

  patch(change: Partial<Draft>): void {
    this.drafts.update(all => ({ ...all, [this.lens()]: { ...all[this.lens()], ...change } }));
    this.note.set(null);
  }

  toggleSection(i: number, visible: boolean): void {
    this.patch({ sections: this.draft().sections.map((s, j) => (j === i ? { ...s, visible } : s)) });
  }

  moveSection(i: number, by: -1 | 1): void {
    const next = [...this.draft().sections];
    const j = i + by;
    if (j < 0 || j >= next.length) return;
    [next[i], next[j]] = [next[j], next[i]];
    this.patch({ sections: next });
  }

  togglePick(id: string): void {
    if (this.draft().projects.includes(id)) this.dropProject(id);
    else if (!this.full()) this.patch({ projects: [...this.draft().projects, id] });
  }

  dropProject(id: string): void { this.patch({ projects: this.draft().projects.filter(x => x !== id) }); }

  moveProject(i: number, by: -1 | 1): void {
    const next = [...this.draft().projects];
    const j = i + by;
    if (j < 0 || j >= next.length) return;
    [next[i], next[j]] = [next[j], next[i]];
    this.patch({ projects: next });
  }

  toPieces(): void {
    document.getElementById('cv-pieces')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  discard(): void {
    const saved = this.saved();
    if (!saved) return;
    this.drafts.set(structuredClone(saved));
    this.note.set(null);
  }

  /** Sends every lens that changed, one after the other; a lens that fails stays unsaved and says why. */
  async save(): Promise<void> {
    const id = this.portfolioId();
    const dirty = this.dirtyLenses();
    if (!id || !dirty.length) return;
    this.busy.set(true);
    this.note.set(null);
    const done: string[] = [];
    try {
      for (const lens of dirty) {
        const d = this.drafts()[lens];
        const body: CvLensSettings = {
          headline: d.headline.trim() || null,
          sections: d.sections,
          projects: d.projects,
          attachPdfToFirstAnswer: d.attachPdfToFirstAnswer
        };
        await firstValueFrom(this.api.updateCvSettings(id, lens, body));
        const kept = { ...d, headline: d.headline.trim() };
        this.saved.update(s => ({ ...(s ?? {}), [lens]: structuredClone(kept) }));
        this.drafts.update(all => ({ ...all, [lens]: kept }));
        done.push(LENSES.find(l => l.lens === lens)!.name.replace('For ', ''));
      }
      this.note.set({ text: `Saved the CV for ${done.join(' and ')}.`, bad: false });
    } catch (e) {
      const saved = done.length ? `Saved the CV for ${done.join(' and ')}; ` : '';
      this.note.set({ text: `${saved}${problemText(e)}`, bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}

/** A language in its own name - "ქართული", "English" - and the code when the browser has no name for it. */
function ownName(code: string): string {
  try {
    const name = new Intl.DisplayNames([code], { type: 'language' }).of(code);
    return name ? name.charAt(0).toLocaleUpperCase(code) + name.slice(1) : code;
  } catch {
    return code;
  }
}

/** Names on one line, the rest counted: ".NET · PostgreSQL · Angular and 4 more". */
function listLine(names: string[], at: number): string[] {
  if (!names.length) return [];
  const shown = names.slice(0, at).join(' · ');
  return [names.length > at ? `${shown} and ${names.length - at} more` : shown];
}
