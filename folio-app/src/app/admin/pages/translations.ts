import { AdminConfirm } from '../shared/confirm';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, WorkItemSummary } from '../../core/api/models';
import { AdminApi, PortfolioAdmin } from '../admin-api';
import { AdminSession } from '../admin-session';
import { BlockEditor } from '../shared/content/block-editor';
import { BLOCK_KINDS } from '../shared/content/block-words';
import { AdminEnums, languageName } from '../shared/enums';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { allWork } from '../site/site-api';
import { Block, OwnerPage, PagesApi, Thread } from './pages-api';

import { SectionTabs } from '../shared/section-tabs';
type Kind = 'profile' | 'page' | 'thread' | 'work' | 'story';
type Note = { text: string; bad: boolean };
/** What is known about a translation before the owner opens it. */
type Known = 'reading' | 'exists' | 'none' | 'unknown';
type Meta = { known: Known; busy: boolean; confirming: boolean; note: Note | null };

type FaceDraft = { headline: string; bio: string };
type ProfileDraft = { headline: string; bio: string; availabilityNote: string; responseTime: string; location: string; sectionTitles: Partial<Record<string, string>>; faces: Partial<Record<string, FaceDraft>> };
type PageDraft = { title: string; blocks: Block[] };
type ThreadDraft = { title: string; claim: string };
/** `blocks` null: the story shows in the original; `stored`: translated blocks are on the server. */
type WorkDraft = { title: string; summary: string; blocks: Block[] | null; stored: boolean };

/** What the screen reads: the profile, and the three lists, each carrying which languages it has. */
interface Content {
  profile: PortfolioAdmin['content'];
  pages: OwnerPage[];
  threads: Thread[];
  work: WorkItemSummary[];
}

// The domain's limits on a translation (ProfileTranslation, Page, Thread, Translation).
const LIMITS = { headline: 120, bio: 2000, availabilityNote: 140, responseTime: 80, location: 80, sectionTitle: 80, faceHeadline: 160, faceBio: 2000, pageTitle: 120, pageBlocks: 60, threadTitle: 80, threadClaim: 300, workTitle: 120, workSummary: 400 };

const blankMeta = (): Meta => ({ known: 'unknown', busy: false, confirming: false, note: null });

/**
 * The site in another language: pick the language, then every translatable thing - the profile,
 * each page, each throughline, each piece of work - with whether it is translated shown on its
 * row before anything is opened, and a switch to see only what is missing. Opening an item shows
 * the original on the left and the translation on the right, saved or removed one item at a time.
 * The fields are exactly what each translation request takes: the profile's headline, bio,
 * availability note and section titles; a page's title and whole body; a throughline's title and
 * claim; a piece's title and summary (a piece's blocks cannot be translated yet - the API does not
 * take them - and its row says so).
 *
 * What is read is what the rows need: the portfolio, the page and throughline lists, the work list,
 * and each piece on its own for its list of languages - not the whole portfolio export. Opening an
 * item reads its existing translation from its owner route. `?work=` or `?page=` opens that item,
 * so the work and page editors can link straight to it. Leaving with an unsaved translation asks.
 */
@Component({
  selector: 'folio-admin-translations',
  imports: [SectionTabs, BlockEditor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Translations</h1>
          <p class="screen__lead">
            @if (content(); as c) { Written in {{ languageName(c.profile.defaultLocale) }}. }
            Anything without a translation shows the original.
          </p>
        </div>
        @if (languages().length) {
          <div class="actions">
            <label class="field field--inline"><span class="field__label">Translate into</span>
              <select class="input" (change)="switchLanguage($event)">
                @for (l of languages(); track l.code) { <option [value]="l.code" [selected]="l.code === lang()">{{ l.name }}</option> }
              </select></label>
            <label class="check"><input type="checkbox" [checked]="onlyMissing()" (change)="onlyMissing.set(checked($event))" /> Only what is not translated yet</label>
          </div>
        }
      </header>
      <folio-admin-tabs />

      @if (problem(); as p) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ p }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      }

      @if (content(); as c) {
        @if (!languages().length) {
          <p class="empty">There is no other language to translate into.</p>
        }
        @for (l of current(); track l) {
          <p class="note">{{ summary() }}</p>

          <!-- The profile -->
          @if (!onlyMissing() || !has(c.profile.translations, l)) {
            <section class="panel">
              <h2 class="panel__title">Profile</h2>
              <details class="item" (toggle)="opened('profile', c.profile.id, $event)">
                <summary class="item__head">
                  <span>{{ c.profile.fullName }}</span>
                  <span class="state" [class.state--published]="has(c.profile.translations, l)">{{ has(c.profile.translations, l) ? 'Translated' : 'Not translated' }}</span>
                </summary>
                @if (profileDraft(); as d) {
                  <div class="pair pair--head"><span class="note">Original</span><span class="note">{{ languageName(l) }}</span></div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Headline</span><p>{{ c.profile.headline || '—' }}</p></div>
                    <label class="field"><span class="field__label">Headline <em>{{ d.headline.length }} of {{ limits.headline }}</em></span>
                      <input class="input" [value]="d.headline" (input)="setProfile('headline', text($event))" [attr.maxlength]="limits.headline" /></label>
                  </div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Bio</span><p class="prose">{{ c.profile.bio || '—' }}</p></div>
                    <label class="field"><span class="field__label">Bio <em>{{ d.bio.length }} of {{ limits.bio }}</em></span>
                      <textarea class="input input--area" rows="8" [value]="d.bio" (input)="setProfile('bio', text($event))" [attr.maxlength]="limits.bio"></textarea></label>
                  </div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Availability note</span><p>{{ c.profile.availabilityNote || '—' }}</p></div>
                    <label class="field"><span class="field__label">Availability note <em>{{ d.availabilityNote.length }} of {{ limits.availabilityNote }}</em></span>
                      <input class="input" [value]="d.availabilityNote" (input)="setProfile('availabilityNote', text($event))" [attr.maxlength]="limits.availabilityNote" /></label>
                  </div>
                  <div class="pair">
                    <div class="original"><span class="field__label">How soon you answer</span><p>{{ c.profile.responseTime || '—' }}</p></div>
                    <label class="field"><span class="field__label">How soon you answer <em>{{ d.responseTime.length }} of {{ limits.responseTime }}</em></span>
                      <input class="input" [value]="d.responseTime" (input)="setProfile('responseTime', text($event))" [attr.maxlength]="limits.responseTime" /></label>
                  </div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Where you are</span><p>{{ c.profile.location || '—' }}</p></div>
                    <label class="field"><span class="field__label">Where you are <em>{{ d.location.length }} of {{ limits.location }}</em></span>
                      <input class="input" [value]="d.location" (input)="setProfile('location', text($event))" [attr.maxlength]="limits.location" /></label>
                  </div>
                  @for (s of c.profile.sections; track s.key) {
                    <div class="pair">
                      <div class="original"><span class="field__label">The {{ s.kind }} section's title</span><p>{{ s.title || '—' }}</p></div>
                      <label class="field"><span class="field__label">Its title <em>empty keeps the original</em></span>
                        <input class="input" [value]="d.sectionTitles[s.key] ?? ''" (input)="setSectionTitle(s.key, text($event))" [attr.maxlength]="limits.sectionTitle" /></label>
                    </div>
                  }
                  @for (f of c.profile.professions; track f.slug) {
                    <div class="pair">
                      <div class="original"><span class="field__label">{{ f.title }}: headline</span><p>{{ f.headline || '—' }}</p></div>
                      <label class="field"><span class="field__label">Its headline <em>empty keeps the original</em></span>
                        <input class="input" [value]="d.faces[f.slug]?.headline ?? ''" (input)="setFace(f.slug, 'headline', text($event))" [attr.maxlength]="limits.faceHeadline" /></label>
                    </div>
                    <div class="pair">
                      <div class="original"><span class="field__label">{{ f.title }}: About</span><p class="prose">{{ f.bio || 'The profile’s bio' }}</p></div>
                      <label class="field"><span class="field__label">Its About <em>empty keeps the original</em></span>
                        <textarea class="input input--area" rows="4" [value]="d.faces[f.slug]?.bio ?? ''" (input)="setFace(f.slug, 'bio', text($event))" [attr.maxlength]="limits.faceBio"></textarea></label>
                    </div>
                  }
                  <div class="item__foot">
                    <p class="note">{{ knownText('profile', c.profile.id) }}</p>
                    @if (metaOf('profile', c.profile.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="saveProfile()" [disabled]="metaOf('profile', c.profile.id).busy">Save the translation</button>
                      @if (has(c.profile.translations, l)) {
                        <button class="button button--danger" type="button" (click)="askRemoveProfile()" [disabled]="metaOf('profile', c.profile.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            </section>
          }

          <!-- Pages -->
          <section class="panel">
            <h2 class="panel__title">Pages <em class="note">{{ shownPages().length }} of {{ countOf(c.pages.length, 'page') }}</em></h2>
            @for (p of shownPages(); track p.id) {
              <details class="item" [id]="'page-' + p.id" [open]="focus() === p.id" (toggle)="opened('page', p.id, $event)">
                <summary class="item__head">
                  <span>{{ p.title }} <small class="note">{{ p.state }}</small></span>
                  <span class="state" [class.state--published]="has(p.translations, l)">{{ has(p.translations, l) ? 'Translated' : 'Not translated' }}</span>
                </summary>
                @if (pageDraft(p.id); as d) {
                  <div class="pair pair--head"><span class="note">Original</span><span class="note">{{ languageName(l) }}</span></div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Title</span><p>{{ p.title }}</p></div>
                    <label class="field"><span class="field__label">Title <em>{{ d.title.length }} of {{ limits.pageTitle }}</em></span>
                      <input class="input" [value]="d.title" (input)="setPage(p.id, 'title', text($event))" [attr.maxlength]="limits.pageTitle" /></label>
                  </div>
                  <div class="pair">
                    <div class="original">
                      <span class="field__label">Content</span>
                      @for (b of p.blocks; track $index) {
                        <div class="original__block"><span class="state">{{ kindName(b.type) }}</span><p class="prose">{{ blockText(b) }}</p></div>
                      } @empty { <p>—</p> }
                    </div>
                    <div class="field">
                      <span class="field__label">Content <em>the whole body, in this language</em></span>
                      @if (!d.blocks.length) { <div class="actions"><button class="button button--quiet" type="button" (click)="startFromOriginal(p)">Start from a copy of the original</button></div> }
                      <folio-block-editor [blocks]="d.blocks" (blocksChange)="setPage(p.id, 'blocks', $event)" [max]="limits.pageBlocks" emptyText="No content yet. A translated page needs at least one block." />
                    </div>
                  </div>
                  <div class="item__foot">
                    <p class="note">{{ knownText('page', p.id) }}</p>
                    @if (metaOf('page', p.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="savePage(p)" [disabled]="metaOf('page', p.id).busy">Save the translation</button>
                      @if (has(p.translations, l)) {
                        <button class="button button--danger" type="button" (click)="askRemovePage(p)" [disabled]="metaOf('page', p.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <p class="empty">{{ c.pages.length ? 'Every page is translated.' : 'No pages to translate.' }}</p>
            }
          </section>

          <!-- Throughlines -->
          <section class="panel">
            <h2 class="panel__title">Throughlines <em class="note">{{ shownThreads().length }} of {{ countOf(c.threads.length, 'throughline') }}</em></h2>
            @for (t of shownThreads(); track t.id) {
              <details class="item" (toggle)="opened('thread', t.id, $event)">
                <summary class="item__head">
                  <span>{{ t.title }}</span>
                  <span class="state" [class.state--published]="has(t.translations, l)">{{ has(t.translations, l) ? 'Translated' : 'Not translated' }}</span>
                </summary>
                @if (threadDraft(t.id); as d) {
                  <div class="pair pair--head"><span class="note">Original</span><span class="note">{{ languageName(l) }}</span></div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Title</span><p>{{ t.title }}</p></div>
                    <label class="field"><span class="field__label">Title <em>{{ d.title.length }} of {{ limits.threadTitle }}</em></span>
                      <input class="input" [value]="d.title" (input)="setThread(t.id, 'title', text($event))" [attr.maxlength]="limits.threadTitle" /></label>
                  </div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Claim</span><p class="prose">{{ t.claim }}</p></div>
                    <label class="field"><span class="field__label">Claim <em>{{ d.claim.length }} of {{ limits.threadClaim }}</em></span>
                      <textarea class="input input--area" rows="3" [value]="d.claim" (input)="setThread(t.id, 'claim', text($event))" [attr.maxlength]="limits.threadClaim"></textarea></label>
                  </div>
                  <div class="item__foot">
                    <p class="note">{{ knownText('thread', t.id) }}</p>
                    @if (metaOf('thread', t.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="saveThread(t)" [disabled]="metaOf('thread', t.id).busy">Save the translation</button>
                      @if (has(t.translations, l)) {
                        <button class="button button--danger" type="button" (click)="askRemoveThread(t)" [disabled]="metaOf('thread', t.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <p class="empty">{{ c.threads.length ? 'Every throughline is translated.' : 'No throughlines to translate.' }}</p>
            }
          </section>

          <!-- Work -->
          <section class="panel">
            <h2 class="panel__title">Work <em class="note">{{ shownWork().length }} of {{ countOf(c.work.length, 'piece') }}</em></h2>
            <p class="note">A piece's title and summary are translated here, and then its story, block by block. Until the story is translated it shows in the original.</p>
            @for (w of shownWork(); track w.id) {
              <details class="item" [id]="'work-' + w.id" [open]="focus() === w.id" (toggle)="opened('work', w.id, $event)">
                <summary class="item__head">
                  <span>{{ w.title }} <small class="note">{{ w.state }}</small></span>
                  <span class="state" [class.state--published]="workHas(w.id, l)">{{ w.primaryLanguage === l ? 'Written in it' : workStatus(w.id, l) }}</span>
                </summary>
                @if (w.primaryLanguage === l) {
                  <p class="note">This piece is written in {{ languageName(l) }}; it has no translation into its own language.</p>
                } @else if (workDraft(w.id); as d) {
                  <div class="pair pair--head"><span class="note">Original ({{ languageName(w.primaryLanguage) }})</span><span class="note">{{ languageName(l) }}</span></div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Title</span><p>{{ w.title }}</p></div>
                    <label class="field"><span class="field__label">Title <em>{{ d.title.length }} of {{ limits.workTitle }}</em></span>
                      <input class="input" [value]="d.title" (input)="setWork(w.id, 'title', text($event))" [attr.maxlength]="limits.workTitle" /></label>
                  </div>
                  <div class="pair">
                    <div class="original"><span class="field__label">Summary</span><p class="prose">{{ w.summary }}</p></div>
                    <label class="field"><span class="field__label">Summary <em>{{ d.summary.length }} of {{ limits.workSummary }}</em></span>
                      <textarea class="input input--area" rows="3" [value]="d.summary" (input)="setWork(w.id, 'summary', text($event))" [attr.maxlength]="limits.workSummary"></textarea></label>
                  </div>
                  <div class="story">
                    <span class="field__label">The story <em>{{ d.blocks ? countOf(d.blocks.length, 'block') + ' in ' + languageName(l) : 'shown in ' + languageName(w.primaryLanguage) }}</em></span>
                    @if (d.blocks) {
                      <folio-block-editor [blocks]="d.blocks" (blocksChange)="setWorkBlocks(w.id, $event)" [max]="limits.pageBlocks" emptyText="No blocks. Show the original instead, or add a block." />
                      @if (metaOf('story', w.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                      <div class="actions">
                        <button class="button" type="button" (click)="saveWorkBlocks(w)" [disabled]="metaOf('story', w.id).busy || !workHas(w.id, l) || !d.blocks.length">Save the story</button>
                        <button class="button button--quiet" type="button" (click)="dropWorkBlocks(w)" [disabled]="metaOf('story', w.id).busy">{{ d.stored ? 'Remove the translated story' : 'Show the original instead' }}</button>
                      </div>
                      @if (!workHas(w.id, l)) { <p class="field__help">Save the title and summary first; the story is saved under them.</p> }
                    } @else {
                      <p class="field__help">Starts from a copy of the original's blocks, to be rewritten in {{ languageName(l) }}. Pictures and films stay the same.</p>
                      @if (metaOf('story', w.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                      <div class="actions"><button class="button button--quiet" type="button" (click)="startWorkBlocks(w)" [disabled]="metaOf('story', w.id).busy">Translate the story too</button></div>
                    }
                  </div>
                  <div class="item__foot">
                    <p class="note">{{ knownText('work', w.id) }}</p>
                    @if (metaOf('work', w.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="saveWork(w)" [disabled]="metaOf('work', w.id).busy">Save the translation</button>
                      @if (workHas(w.id, l)) {
                        <button class="button button--danger" type="button" (click)="askRemoveWork(w)" [disabled]="metaOf('work', w.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <p class="empty">{{ c.work.length ? 'Every piece is translated.' : 'No work to translate.' }}</p>
            }
          </section>
        }
      } @else if (!problem()) {
        <p class="empty" role="status">Reading what there is to translate…</p>
      }
    </div>
  `,
  styles: `
    .field--inline { min-inline-size: 14rem; }
    .item { border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .item[open] { display: grid; gap: var(--folio-space-3); padding-block-end: var(--folio-space-3); }
    .item > :not(summary) { margin-inline: var(--folio-space-3); }
    .item__head { position: relative; display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-2); padding: var(--folio-space-2) var(--folio-space-3); cursor: pointer; font-size: var(--folio-step--1); font-weight: 500; }
    .item__head::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    .item__foot { display: grid; gap: var(--folio-space-2); }
    .pair { display: grid; gap: var(--folio-space-3); }
    .pair--head { display: none; }
    @media (min-width: 900px) {
      .pair { grid-template-columns: 1fr 1fr; align-items: start; }
      .pair--head { display: grid; }
    }
    .original { display: grid; gap: var(--folio-space-1); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .original p { margin: 0; }
    .original__block { display: grid; gap: var(--folio-space-1); padding-block: var(--folio-space-1); border-block-start: 1px solid var(--folio-border); }
    .original__block .state { justify-self: start; }
    .prose { white-space: pre-wrap; }
    .story { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); min-inline-size: 0; }
  `
})
export class Translations {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(PagesApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly enums = inject(AdminEnums);
  private readonly route = inject(ActivatedRoute);

  readonly limits = LIMITS;
  readonly content = signal<Content | null>(null);
  readonly problem = signal<string | null>(null);
  readonly lang = signal('');
  readonly onlyMissing = signal(false);
  /** Each piece's languages, read piece by piece; null while its read is on the way. */
  private readonly workLanguages = signal<Record<string, string[] | null>>({});

  /** The item `?work=` or `?page=` names, opened when the screen arrives. */
  private readonly query = toSignal(this.route.queryParamMap, { initialValue: null });
  readonly focus = computed(() => this.query()?.get('work') ?? this.query()?.get('page') ?? null);

  /** Every language the domain supports but the one the portfolio is written in. */
  readonly languages = computed(() => {
    const own = this.content()?.profile.defaultLocale;
    return this.enums.languages().filter(code => code !== own).map(code => ({ code, name: languageName(code) }));
  });
  /** One element while a language is chosen: re-renders the items, closed, when it changes. */
  readonly current = computed(() => (this.lang() ? [this.lang()] : []));

  readonly shownPages = computed(() => (this.content()?.pages ?? []).filter(p => !this.onlyMissing() || !this.has(p.translations, this.lang())));
  readonly shownThreads = computed(() => (this.content()?.threads ?? []).filter(t => !this.onlyMissing() || !this.has(t.translations, this.lang())));
  readonly shownWork = computed(() => (this.content()?.work ?? []).filter(w => !this.onlyMissing() || (w.primaryLanguage !== this.lang() && !this.workHas(w.id, this.lang()))));

  /** How much is translated into the chosen language, in a line. */
  readonly summary = computed(() => {
    const c = this.content();
    const l = this.lang();
    if (!c || !l) return '';
    const work = c.work.filter(w => w.primaryLanguage !== l);
    const done = (this.has(c.profile.translations, l) ? 1 : 0) + c.pages.filter(p => this.has(p.translations, l)).length
      + c.threads.filter(t => this.has(t.translations, l)).length + work.filter(w => this.workHas(w.id, l)).length;
    const all = 1 + c.pages.length + c.threads.length + work.length;
    return `${done} of ${count(all, 'item')} translated into ${languageName(l)}.`;
  });

  private readonly meta = signal<Record<string, Meta>>({});
  private readonly profiles = signal<Record<string, ProfileDraft>>({});
  private readonly pages = signal<Record<string, PageDraft>>({});
  private readonly threads = signal<Record<string, ThreadDraft>>({});
  private readonly works = signal<Record<string, WorkDraft>>({});
  /** Drafts typed into and not yet saved, by `kind|id|language`. */
  private readonly edited = signal(new Set<string>());

  private readonly guard = unsavedGuard(() => this.edited().size > 0, 'the translations you have not saved');
  askLeave() { return this.guard.ask(); }

  constructor() {
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (id) untracked(() => void this.load(id));
    });
    effect(() => {
      const options = this.languages();
      if (options.length && !options.some(l => l.code === this.lang())) untracked(() => this.lang.set(options[0].code));
    });
    // The item a link names is scrolled to once it is on screen.
    effect(() => {
      const f = this.focus();
      if (f && this.content() && this.lang()) setTimeout(() => document.getElementById(`work-${f}`)?.scrollIntoView({ block: 'start' }) ?? document.getElementById(`page-${f}`)?.scrollIntoView({ block: 'start' }));
    });
  }

  retry(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  private async load(portfolioId: string): Promise<void> {
    this.problem.set(null);
    try {
      const [portfolio, pages, threads, work] = await Promise.all([
        firstValueFrom(this.admin.portfolio(portfolioId)),
        firstValueFrom(this.api.pages(portfolioId)),
        firstValueFrom(this.api.threads(portfolioId)),
        allWork(this.admin, portfolioId)
      ]);
      this.content.set({
        profile: portfolio.content,
        pages: [...pages].sort((a, b) => a.order - b.order),
        threads: [...threads].sort((a, b) => a.order - b.order),
        work: [...work].sort((a, b) => a.title.localeCompare(b.title))
      });
      void this.readWorkLanguages(work);
    } catch (e) {
      this.problem.set(`What there is to translate could not be read: ${problemText(e)}`);
    }
  }

  /** The work list does not say which languages a piece has, so each piece is read, four at a time. */
  private async readWorkLanguages(work: WorkItemSummary[]): Promise<void> {
    this.workLanguages.set(Object.fromEntries(work.map(w => [w.id, null])));
    const queue = [...work];
    const worker = async () => {
      for (let w = queue.shift(); w; w = queue.shift()) {
        const id = w.id;
        try {
          const item = await firstValueFrom(this.admin.workItem(id));
          this.workLanguages.update(m => ({ ...m, [id]: item.translations ?? [] }));
        } catch {
          this.workLanguages.update(m => { const n = { ...m }; delete n[id]; return n; });
        }
      }
    };
    await Promise.all([worker(), worker(), worker(), worker()]);
  }

  /** Changing the language with unsaved translations asks first: their forms close. */
  async switchLanguage(e: Event): Promise<void> {
    const select = e.target as HTMLSelectElement;
    const code = select.value;
    if (code === this.lang()) return;
    if (!(await this.guard.confirmDiscard())) {
      select.value = this.lang();
      return;
    }
    this.edited.set(new Set());
    this.lang.set(code);
  }

  // --- drafts, keyed by item and language ------------------------------------------------------

  private key(kind: Kind, id: string): string { return `${kind}|${id}|${this.lang()}`; }
  private draftKey(id: string): string { return `${id}|${this.lang()}`; }
  private touch(kind: Kind, id: string): void { this.edited.update(s => new Set(s).add(this.key(kind, id))); }
  private settle(kind: Kind, id: string, lang: string): void {
    this.edited.update(s => { const n = new Set(s); n.delete(`${kind}|${id}|${lang}`); return n; });
  }

  metaOf(kind: Kind, id: string): Meta { return this.meta()[this.key(kind, id)] ?? blankMeta(); }
  private patchMeta(kind: Kind, id: string, patch: Partial<Meta>, lang = this.lang()): void {
    const k = `${kind}|${id}|${lang}`;
    this.meta.update(m => ({ ...m, [k]: { ...(m[k] ?? blankMeta()), ...patch } }));
  }

  profileDraft(): ProfileDraft | null {
    const id = this.content()?.profile.id;
    return id ? this.profiles()[this.draftKey(id)] ?? null : null;
  }
  pageDraft(id: string): PageDraft | null { return this.pages()[this.draftKey(id)] ?? null; }
  threadDraft(id: string): ThreadDraft | null { return this.threads()[this.draftKey(id)] ?? null; }
  workDraft(id: string): WorkDraft | null { return this.works()[this.draftKey(id)] ?? null; }

  setProfile(key: 'headline' | 'bio' | 'availabilityNote' | 'responseTime' | 'location', value: string): void {
    const id = this.content()?.profile.id;
    if (!id) return;
    const k = this.draftKey(id);
    this.profiles.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
    this.touch('profile', id);
  }
  setSectionTitle(sectionKey: string, value: string): void {
    const id = this.content()?.profile.id;
    if (!id) return;
    const k = this.draftKey(id);
    this.profiles.update(d => (d[k] ? { ...d, [k]: { ...d[k], sectionTitles: { ...d[k].sectionTitles, [sectionKey]: value } } } : d));
    this.touch('profile', id);
  }
  setFace(slug: string, key: keyof FaceDraft, value: string): void {
    const id = this.content()?.profile.id;
    if (!id) return;
    const k = this.draftKey(id);
    this.profiles.update(d => {
      const draft = d[k];
      if (!draft) return d;
      const was = draft.faces[slug] ?? { headline: '', bio: '' };
      return { ...d, [k]: { ...draft, faces: { ...draft.faces, [slug]: { ...was, [key]: value } } } };
    });
    this.touch('profile', id);
  }

  setPage<K extends keyof PageDraft>(id: string, key: K, value: PageDraft[K]): void {
    const k = this.draftKey(id);
    this.pages.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
    this.touch('page', id);
  }
  setThread(id: string, key: keyof ThreadDraft, value: string): void {
    const k = this.draftKey(id);
    this.threads.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
    this.touch('thread', id);
  }
  setWork(id: string, key: keyof WorkDraft, value: string): void {
    const k = this.draftKey(id);
    this.works.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
    this.touch('work', id);
  }

  /** The original body as a starting point, without its block ids: the translation's blocks are its own. */
  startFromOriginal(p: OwnerPage): void {
    const blocks = p.blocks.map(b => { const copy: Block = { ...b }; delete copy.id; return copy; });
    const k = this.draftKey(p.id);
    this.pages.update(d => ({ ...d, [k]: { title: d[k]?.title || p.title, blocks } }));
    this.touch('page', p.id);
  }

  // --- opening an item: read what is already written in this language -----------------------

  /**
   * Opening an item reads its translations from its own owner route - drafts and unpublished
   * portfolios included - and fills the form with the one in the chosen language, if there is one.
   */
  async opened(kind: Kind, id: string, e: Event): Promise<void> {
    if (!(e.target as HTMLDetailsElement).open) return;
    const c = this.content();
    const lang = this.lang();
    if (!c || !lang) return;
    const k = `${id}|${lang}`;

    try {
      if (kind === 'profile') {
        if (this.profiles()[k]) return;
        this.profiles.update(d => ({ ...d, [k]: { headline: '', bio: '', availabilityNote: '', responseTime: '', location: '', sectionTitles: {}, faces: {} } }));
        this.patchMeta('profile', id, { known: 'reading' }, lang);
        const found = (await firstValueFrom(this.api.profileTranslations(id))).find(t => t.language === lang);
        if (found) {
          this.profiles.update(d => ({ ...d, [k]: {
            headline: found.headline ?? '', bio: found.bio ?? '', availabilityNote: found.availabilityNote ?? '',
            responseTime: found.responseTime ?? '', location: found.location ?? '',
            sectionTitles: { ...found.sectionTitles },
            faces: Object.fromEntries(Object.entries(found.faces ?? {}).map(([slug, w]) => [slug, { headline: w.headline ?? '', bio: w.bio ?? '' }]))
          } }));
        }
        this.patchMeta('profile', id, { known: found ? 'exists' : 'none' }, lang);
        return;
      }

      if (kind === 'page') {
        if (this.pages()[k]) return;
        this.pages.update(d => ({ ...d, [k]: { title: '', blocks: [] } }));
        this.patchMeta('page', id, { known: 'reading' }, lang);
        const found = (await firstValueFrom(this.api.pageTranslations(id))).find(t => t.language === lang);
        if (found) this.pages.update(d => ({ ...d, [k]: { title: found.title, blocks: found.blocks.map(b => ({ ...b })) } }));
        this.patchMeta('page', id, { known: found ? 'exists' : 'none' }, lang);
        return;
      }

      if (kind === 'thread') {
        if (this.threads()[k]) return;
        this.threads.update(d => ({ ...d, [k]: { title: '', claim: '' } }));
        this.patchMeta('thread', id, { known: 'reading' }, lang);
        const found = (await firstValueFrom(this.api.threadTranslations(id))).find(t => t.language === lang);
        if (found) this.threads.update(d => ({ ...d, [k]: { title: found.title, claim: found.claim } }));
        this.patchMeta('thread', id, { known: found ? 'exists' : 'none' }, lang);
        return;
      }

      if (this.works()[k]) return;
      const work = c.work.find(x => x.id === id);
      if (!work || work.primaryLanguage === lang) return;
      this.works.update(d => ({ ...d, [k]: { title: '', summary: '', blocks: null, stored: false } }));
      this.patchMeta('work', id, { known: 'reading' }, lang);
      const found = (await firstValueFrom(this.api.workTranslations(id))).find(t => t.language === lang);
      if (found) {
        const blocks = found.blocks?.length ? found.blocks.map(b => ({ ...b })) : null;
        this.works.update(d => ({ ...d, [k]: { title: found.title, summary: found.summary, blocks, stored: !!blocks } }));
      }
      this.patchMeta('work', id, { known: found ? 'exists' : 'none' }, lang);
    } catch {
      this.patchMeta(kind, id, { known: 'unknown' }, lang);
    }
  }

  // --- saving and removing ---------------------------------------------------------------------

  async saveProfile(): Promise<void> {
    const c = this.content();
    const d = this.profileDraft();
    if (!c || !d) return;
    const id = c.profile.id;
    const sectionTitles: Record<string, string> = {};
    for (const [key, title] of Object.entries(d.sectionTitles)) if (title?.trim()) sectionTitles[key] = title.trim();
    // A face's words: only the faces with something written, each field empty meaning "the original".
    const faces: Record<string, { headline: string | null; bio: string | null }> = {};
    for (const [slug, w] of Object.entries(d.faces)) {
      const headline = w?.headline.trim() || null;
      const bio = w?.bio.trim() || null;
      if (headline || bio) faces[slug] = { headline, bio };
    }
    const problem =
      !d.headline.trim() && !d.bio.trim() && !d.availabilityNote.trim() && !d.responseTime.trim() && !d.location.trim() && !Object.keys(sectionTitles).length && !Object.keys(faces).length
        ? 'A translation has to say something: a headline, a bio, a note, a section title or a face’s words.'
        : d.headline.length > LIMITS.headline ? `The headline is at most ${LIMITS.headline} characters.`
        : d.bio.length > LIMITS.bio ? `The bio is at most ${LIMITS.bio} characters.`
        : d.availabilityNote.length > LIMITS.availabilityNote ? `The availability note is at most ${LIMITS.availabilityNote} characters.`
        : d.responseTime.trim().length > LIMITS.responseTime ? `How soon you answer is at most ${LIMITS.responseTime} characters.`
        : d.location.trim().length > LIMITS.location ? `Where you are is at most ${LIMITS.location} characters.`
        : null;
    await this.write('profile', id, problem, async lang => {
      await firstValueFrom(this.api.setProfileTranslation(id, lang, {
        headline: d.headline.trim() || null, bio: d.bio.trim() || null,
        availabilityNote: d.availabilityNote.trim() || null, responseTime: d.responseTime.trim() || null,
        location: d.location.trim() || null, sectionTitles, faces
      }));
      this.content.update(x => x && ({ ...x, profile: { ...x.profile, translations: add(x.profile.translations, lang) } }));
    });
  }

  /** Before a translation goes: the original shows in its place until it is translated again. */
  private askRemoving(what: string): Promise<boolean> {
    return this.dialog.ask({
      title: `Remove the translation of ${what}?`,
      text: 'Readers in that language see the original in its place until it is translated again.',
      yes: 'Remove', danger: true
    });
  }

  async askRemoveProfile(): Promise<void> { if (await this.askRemoving('your profile')) await this.removeProfile(); }
  async askRemovePage(p: OwnerPage): Promise<void> { if (await this.askRemoving(`“${p.title}”`)) await this.removePage(p); }
  async askRemoveThread(t: Thread): Promise<void> { if (await this.askRemoving(`“${t.title}”`)) await this.removeThread(t); }
  async askRemoveWork(w: WorkItemSummary): Promise<void> { if (await this.askRemoving(`“${w.title}”`)) await this.removeWork(w); }

  async removeProfile(): Promise<void> {
    const id = this.content()?.profile.id;
    if (!id) return;
    await this.erase('profile', id, async lang => {
      await firstValueFrom(this.api.removeProfileTranslation(id, lang));
      this.content.update(x => x && ({ ...x, profile: { ...x.profile, translations: drop(x.profile.translations, lang) } }));
      this.profiles.update(d => ({ ...d, [`${id}|${lang}`]: { headline: '', bio: '', availabilityNote: '', responseTime: '', location: '', sectionTitles: {}, faces: {} } }));
    });
  }

  async savePage(p: OwnerPage): Promise<void> {
    const d = this.pageDraft(p.id);
    if (!d) return;
    const problem =
      !d.title.trim() || d.title.trim().length > LIMITS.pageTitle ? `A title is required (at most ${LIMITS.pageTitle} characters).`
        : !d.blocks.length ? 'A translated page needs content: at least one block.'
        : d.blocks.length > LIMITS.pageBlocks ? `At most ${LIMITS.pageBlocks} blocks.`
        : null;
    await this.write('page', p.id, problem, async lang => {
      await firstValueFrom(this.api.setPageTranslation(p.id, lang, { title: d.title.trim(), blocks: d.blocks }));
      this.content.update(x => x && ({ ...x, pages: x.pages.map(y => (y.id === p.id ? { ...y, translations: add(y.translations, lang) } : y)) }));
    });
  }

  async removePage(p: OwnerPage): Promise<void> {
    await this.erase('page', p.id, async lang => {
      await firstValueFrom(this.api.removePageTranslation(p.id, lang));
      this.content.update(x => x && ({ ...x, pages: x.pages.map(y => (y.id === p.id ? { ...y, translations: drop(y.translations, lang) } : y)) }));
      this.pages.update(d => ({ ...d, [`${p.id}|${lang}`]: { title: '', blocks: [] } }));
    });
  }

  async saveThread(t: Thread): Promise<void> {
    const d = this.threadDraft(t.id);
    if (!d) return;
    const problem =
      !d.title.trim() || d.title.trim().length > LIMITS.threadTitle ? `A title is required (at most ${LIMITS.threadTitle} characters).`
        : !d.claim.trim() || d.claim.trim().length > LIMITS.threadClaim ? `A claim is required (at most ${LIMITS.threadClaim} characters).`
        : null;
    await this.write('thread', t.id, problem, async lang => {
      await firstValueFrom(this.api.setThreadTranslation(t.id, lang, { title: d.title.trim(), claim: d.claim.trim() }));
      this.content.update(x => x && ({ ...x, threads: x.threads.map(y => (y.id === t.id ? { ...y, translations: add(y.translations, lang) } : y)) }));
    });
  }

  async removeThread(t: Thread): Promise<void> {
    await this.erase('thread', t.id, async lang => {
      await firstValueFrom(this.api.removeThreadTranslation(t.id, lang));
      this.content.update(x => x && ({ ...x, threads: x.threads.map(y => (y.id === t.id ? { ...y, translations: drop(y.translations, lang) } : y)) }));
      this.threads.update(d => ({ ...d, [`${t.id}|${lang}`]: { title: '', claim: '' } }));
    });
  }

  async saveWork(w: WorkItemSummary): Promise<void> {
    const d = this.workDraft(w.id);
    if (!d) return;
    const problem =
      !d.title.trim() || d.title.trim().length > LIMITS.workTitle ? `A translated title is required (at most ${LIMITS.workTitle} characters).`
        : !d.summary.trim() || d.summary.trim().length > LIMITS.workSummary ? `A translated summary is required (at most ${LIMITS.workSummary} characters).`
        : null;
    await this.write('work', w.id, problem, async lang => {
      await firstValueFrom(this.api.setWorkTranslation(w.id, lang, { title: d.title.trim(), summary: d.summary.trim() }));
      this.workLanguages.update(m => ({ ...m, [w.id]: add(m[w.id], lang) }));
    });
  }

  async removeWork(w: WorkItemSummary): Promise<void> {
    await this.erase('work', w.id, async lang => {
      await firstValueFrom(this.api.removeWorkTranslation(w.id, lang));
      this.workLanguages.update(m => ({ ...m, [w.id]: drop(m[w.id], lang) }));
      this.works.update(d => ({ ...d, [`${w.id}|${lang}`]: { title: '', summary: '', blocks: null, stored: false } }));
    });
  }

  setWorkBlocks(id: string, blocks: Block[]): void {
    const k = this.draftKey(id);
    this.works.update(d => (d[k] ? { ...d, [k]: { ...d[k], blocks } } : d));
    this.touch('story', id);
  }

  /** A copy of the original's blocks, without their ids: the translation's blocks are its own. */
  async startWorkBlocks(w: WorkItemSummary): Promise<void> {
    const lang = this.lang();
    const k = `${w.id}|${lang}`;
    this.patchMeta('story', w.id, { busy: true, note: null }, lang);
    try {
      const item = await firstValueFrom(this.admin.workItem(w.id));
      const blocks = item.blocks.map(b => { const copy: Block = { ...b }; delete copy.id; return copy; });
      this.works.update(d => (d[k] ? { ...d, [k]: { ...d[k], blocks } } : d));
      this.touch('story', w.id);
      this.patchMeta('story', w.id, { busy: false, note: blocks.length ? null : { text: 'The original has no blocks yet; add some here.', bad: false } }, lang);
    } catch (e) {
      this.patchMeta('story', w.id, { busy: false, note: { text: `The original could not be read: ${problemText(e)}`, bad: true } }, lang);
    }
  }

  async saveWorkBlocks(w: WorkItemSummary): Promise<void> {
    const d = this.workDraft(w.id);
    if (!d?.blocks) return;
    const blocks = d.blocks;
    const problem = !blocks.length ? 'Add at least one block, or show the original instead.'
      : blocks.length > LIMITS.pageBlocks ? `At most ${LIMITS.pageBlocks} blocks.` : null;
    await this.write('story', w.id, problem, async lang => {
      await firstValueFrom(this.api.setWorkBlockTranslation(w.id, lang, blocks));
      this.works.update(x => { const k = `${w.id}|${lang}`; return x[k] ? { ...x, [k]: { ...x[k], stored: true } } : x; });
    });
  }

  /** Back to the original story: the stored blocks go (the title and summary stay), or the unsaved copy is dropped. */
  async dropWorkBlocks(w: WorkItemSummary): Promise<void> {
    const d = this.workDraft(w.id);
    if (!d) return;
    const lang = this.lang();
    const k = `${w.id}|${lang}`;
    if (!d.stored) {
      this.works.update(x => (x[k] ? { ...x, [k]: { ...x[k], blocks: null } } : x));
      this.settle('story', w.id, lang);
      return;
    }
    await this.erase('story', w.id, async l => {
      await firstValueFrom(this.api.removeWorkBlockTranslation(w.id, l));
      this.works.update(x => { const kk = `${w.id}|${l}`; return x[kk] ? { ...x, [kk]: { ...x[kk], blocks: null, stored: false } } : x; });
    });
  }

  confirm(kind: Kind, id: string, on: boolean): void { this.patchMeta(kind, id, { confirming: on, note: null }); }

  private async write(kind: Kind, id: string, problem: string | null, call: (lang: string) => Promise<void>): Promise<void> {
    const lang = this.lang();
    if (problem) { this.patchMeta(kind, id, { note: { text: problem, bad: true } }, lang); return; }
    this.patchMeta(kind, id, { busy: true, note: null, confirming: false }, lang);
    try {
      await call(lang);
      this.settle(kind, id, lang);
      this.patchMeta(kind, id, { known: 'exists', note: { text: 'Saved. Visitors reading in this language see it now.', bad: false } }, lang);
    } catch (e) {
      this.patchMeta(kind, id, { note: { text: problemText(e), bad: true } }, lang);
    } finally {
      this.patchMeta(kind, id, { busy: false }, lang);
    }
  }

  private async erase(kind: Kind, id: string, call: (lang: string) => Promise<void>): Promise<void> {
    const lang = this.lang();
    this.patchMeta(kind, id, { busy: true, note: null }, lang);
    try {
      await call(lang);
      this.settle(kind, id, lang);
      this.patchMeta(kind, id, { known: 'none', note: { text: 'Removed. The original shows in its place.', bad: false } }, lang);
    } catch (e) {
      this.patchMeta(kind, id, { note: { text: problemText(e), bad: true } }, lang);
    } finally {
      this.patchMeta(kind, id, { busy: false, confirming: false }, lang);
    }
  }

  // --- words ------------------------------------------------------------------------------------

  knownText(kind: Kind, id: string): string {
    switch (this.metaOf(kind, id).known) {
      case 'exists': return 'A translation exists; the form shows it. Saving replaces it.';
      case 'none': return 'No translation yet; the site shows the original.';
      case 'reading': return 'Reading the translation…';
      default: return 'The translation could not be read just now, so the form starts empty. Saving replaces any translation there is.';
    }
  }

  workHas(id: string, lang: string): boolean { return (this.workLanguages()[id] ?? []).includes(lang); }
  workStatus(id: string, lang: string): string {
    const l = this.workLanguages()[id];
    if (l === null) return 'Reading…';
    if (l === undefined) return 'Open to see';
    return l.includes(lang) ? 'Translated' : 'Not translated';
  }

  has(list: string[] | null | undefined, lang: string): boolean { return (list ?? []).includes(lang); }
  countOf(n: number, noun: string): string { return count(n, noun); }
  languageName(code: string): string { return languageName(code); }
  kindName(type: string): string { return BLOCK_KINDS.find(k => k.value.toLowerCase() === type.toLowerCase())?.name ?? 'Block'; }
  text(e: Event): string { return (e.target as HTMLInputElement).value; }
  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }

  /** The words of a block, for reading beside its translation. */
  blockText(b: Block): string {
    const parts = [
      b.markdown, b.title, b.context, b.choice, b.tradeoff, b.code, b.diagramSource,
      ...(b.steps ?? []), ...(b.metrics ?? []).map(m => `${m.label}: ${m.value}${m.unit ? ' ' + m.unit : ''}`),
      b.url, b.caption
    ];
    return parts.filter((x): x is string => !!x && x.trim().length > 0).join('\n\n') || '—';
  }
}

function add(list: string[] | null | undefined, lang: string): string[] { return [...new Set([...(list ?? []), lang])]; }
function drop(list: string[] | null | undefined, lang: string): string[] { return (list ?? []).filter(l => l !== lang); }

function problemText(e: unknown): string {
  const p = (e ?? {}) as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}
