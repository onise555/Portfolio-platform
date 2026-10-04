import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { BlockEditor } from './block-editor';
import { Block, OwnerContent, OwnerPage, OwnerWork, PagesApi, SUPPORTED_LANGUAGES, Thread, kindName } from './pages-api';

type Kind = 'profile' | 'page' | 'thread' | 'work';
type Note = { text: string; bad: boolean };
/** What is known about a translation before the owner touches it. */
type Known = 'reading' | 'exists' | 'none' | 'unknown';
type Meta = { known: Known; busy: boolean; confirming: boolean; note: Note | null };

type ProfileDraft = { headline: string; bio: string; availabilityNote: string; sectionTitles: Partial<Record<string, string>> };
type PageDraft = { title: string; blocks: Block[] };
type ThreadDraft = { title: string; claim: string };
type WorkDraft = { title: string; summary: string };

// The domain's limits on a translation (ProfileTranslation, Page, Thread, Translation).
const LIMITS = { headline: 120, bio: 2000, availabilityNote: 140, sectionTitle: 80, pageTitle: 120, pageBlocks: 60, threadTitle: 80, threadClaim: 300, workTitle: 120, workSummary: 400 };

const blankMeta = (): Meta => ({ known: 'unknown', busy: false, confirming: false, note: null });

/**
 * The site in another language: pick the language, then every translatable thing the portfolio
 * holds - the profile, each page, each throughline, each piece of work - with the original on
 * the left and the translation on the right, saved or removed one item at a time. The fields
 * are exactly what each translation request takes: the profile's headline, bio, availability
 * note and section titles; a page's title and its whole body; a throughline's title and claim;
 * a piece's title and summary. Names, dates and addresses are the same in every language and
 * are not offered.
 *
 * A translation is optional and per item, so nothing here is required before publishing. The
 * portfolio's own language is not offered, because the API refuses it.
 *
 * No owner route returns an existing translation, so an item opened here asks the public site
 * what it shows in that language and fills the form from it. That works for published things
 * only: a draft's translation cannot be read back, and the item says so rather than pretending
 * the form is empty because nothing exists. A piece of work's public read does not say which
 * language it answered in, so its translation is recognised by differing from the original.
 */
@Component({
  selector: 'folio-admin-translations',
  imports: [BlockEditor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Translations</h1>
          <p class="screen__lead">
            @if (content(); as c) { Written in {{ languageName(c.portfolio.content.defaultLocale) }}. }
            Anything without a translation falls back to the original.
          </p>
        </div>
        @if (languages().length) {
          <label class="field field--inline"><span class="field__label">Translate into</span>
            <select class="input" [value]="lang()" (change)="lang.set(text($event))">
              @for (l of languages(); track l.code) { <option [value]="l.code">{{ l.name }} ({{ l.code }})</option> }
            </select></label>
        }
      </header>

      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }

      @if (content(); as c) {
        @if (!languages().length) {
          <p class="empty">There is no other language to translate into.</p>
        }
        @for (l of current(); track l) {
          <!-- The profile -->
          <section class="panel">
            <h2 class="panel__title">Profile</h2>
            <details class="item" (toggle)="opened('profile', c.portfolio.content.id, $event)">
              <summary class="item__head">
                <span>{{ c.portfolio.content.fullName }}</span>
                <span class="state" [class.state--published]="has(c.portfolio.content.translations, l)">{{ has(c.portfolio.content.translations, l) ? 'Translated' : 'Not translated' }}</span>
              </summary>
              @if (profileDraft(); as d) {
                <div class="pair pair--head"><span class="note">Original</span><span class="note">{{ languageName(l) }}</span></div>
                <div class="pair">
                  <div class="original"><span class="field__label">Headline</span><p>{{ c.portfolio.content.headline || '—' }}</p></div>
                  <label class="field"><span class="field__label">Headline <em>{{ d.headline.length }} of {{ limits.headline }}</em></span>
                    <input class="input" [value]="d.headline" (input)="setProfile('headline', text($event))" [attr.maxlength]="limits.headline" /></label>
                </div>
                <div class="pair">
                  <div class="original"><span class="field__label">Bio</span><p class="prose">{{ c.portfolio.content.bio || '—' }}</p></div>
                  <label class="field"><span class="field__label">Bio <em>{{ d.bio.length }} of {{ limits.bio }}</em></span>
                    <textarea class="input input--area" rows="8" [value]="d.bio" (input)="setProfile('bio', text($event))" [attr.maxlength]="limits.bio"></textarea></label>
                </div>
                <div class="pair">
                  <div class="original"><span class="field__label">Availability note</span><p>{{ c.portfolio.content.availabilityNote || '—' }}</p></div>
                  <label class="field"><span class="field__label">Availability note <em>{{ d.availabilityNote.length }} of {{ limits.availabilityNote }}</em></span>
                    <input class="input" [value]="d.availabilityNote" (input)="setProfile('availabilityNote', text($event))" [attr.maxlength]="limits.availabilityNote" /></label>
                </div>
                @for (s of c.portfolio.content.sections; track s.key) {
                  <div class="pair">
                    <div class="original"><span class="field__label">Section: {{ s.kind }}</span><p>{{ s.title || '—' }}</p></div>
                    <label class="field"><span class="field__label">Section title <em>empty keeps the original</em></span>
                      <input class="input" [value]="d.sectionTitles[s.key] ?? ''" (input)="setSectionTitle(s.key, text($event))" [attr.maxlength]="limits.sectionTitle" /></label>
                  </div>
                }
                <div class="item__foot">
                  <p class="note">{{ knownText('profile', c.portfolio.content.id) }}</p>
                  @if (metaOf('profile', c.portfolio.content.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                  <div class="actions">
                    <button class="button" type="button" (click)="saveProfile()" [disabled]="metaOf('profile', c.portfolio.content.id).busy">Save the translation</button>
                    @if (metaOf('profile', c.portfolio.content.id).confirming) {
                      <button class="button button--danger" type="button" (click)="removeProfile()">Yes, remove it</button>
                      <button class="button button--quiet" type="button" (click)="confirm('profile', c.portfolio.content.id, false)">Keep</button>
                    } @else {
                      <button class="button button--danger" type="button" (click)="confirm('profile', c.portfolio.content.id, true)" [disabled]="metaOf('profile', c.portfolio.content.id).busy">Remove the translation</button>
                    }
                  </div>
                </div>
              }
            </details>
          </section>

          <!-- Pages -->
          <section class="panel">
            <h2 class="panel__title">Pages <em class="note">{{ c.pages.length }}</em></h2>
            @for (p of c.pages; track p.id) {
              <details class="item" (toggle)="opened('page', p.id, $event)">
                <summary class="item__head">
                  <span>{{ p.title }} <small class="note">{{ p.state }}</small></span>
                  <span class="state" [class.state--published]="metaOf('page', p.id).known === 'exists'">{{ knownShort('page', p.id) }}</span>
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
                      <div class="actions"><button class="button button--quiet" type="button" (click)="startFromOriginal(p)">Start from the original</button></div>
                      <folio-block-editor [blocks]="d.blocks" (blocksChange)="setPage(p.id, 'blocks', $event)" [max]="limits.pageBlocks" emptyText="No content yet. A translated page needs at least one block." />
                    </div>
                  </div>
                  <div class="item__foot">
                    <p class="note">{{ knownText('page', p.id) }}</p>
                    @if (metaOf('page', p.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="savePage(p)" [disabled]="metaOf('page', p.id).busy">Save the translation</button>
                      @if (metaOf('page', p.id).confirming) {
                        <button class="button button--danger" type="button" (click)="removePage(p)">Yes, remove it</button>
                        <button class="button button--quiet" type="button" (click)="confirm('page', p.id, false)">Keep</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirm('page', p.id, true)" [disabled]="metaOf('page', p.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <p class="empty">No pages to translate.</p>
            }
          </section>

          <!-- Throughlines -->
          <section class="panel">
            <h2 class="panel__title">Throughlines <em class="note">{{ c.threads.length }}</em></h2>
            @for (t of c.threads; track t.id) {
              <details class="item" (toggle)="opened('thread', t.id, $event)">
                <summary class="item__head">
                  <span>{{ t.title }}</span>
                  <span class="state" [class.state--published]="metaOf('thread', t.id).known === 'exists'">{{ knownShort('thread', t.id) }}</span>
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
                      @if (metaOf('thread', t.id).confirming) {
                        <button class="button button--danger" type="button" (click)="removeThread(t)">Yes, remove it</button>
                        <button class="button button--quiet" type="button" (click)="confirm('thread', t.id, false)">Keep</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirm('thread', t.id, true)" [disabled]="metaOf('thread', t.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <p class="empty">No throughlines to translate.</p>
            }
          </section>

          <!-- Work -->
          <section class="panel">
            <h2 class="panel__title">Work <em class="note">{{ c.work.length }}</em></h2>
            @for (w of c.work; track w.id) {
              <details class="item" (toggle)="opened('work', w.id, $event)">
                <summary class="item__head">
                  <span>{{ w.title }} <small class="note">{{ w.state }}</small></span>
                  <span class="state" [class.state--published]="metaOf('work', w.id).known === 'exists'">{{ w.primaryLanguage === l ? 'Written in it' : knownShort('work', w.id) }}</span>
                </summary>
                @if (w.primaryLanguage === l) {
                  <p class="note">This piece is written in {{ languageName(l) }}; it has no translation into its own language.</p>
                } @else if (workDraft(w.id); as d) {
                  <div class="pair pair--head"><span class="note">Original ({{ w.primaryLanguage }})</span><span class="note">{{ languageName(l) }}</span></div>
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
                  <div class="item__foot">
                    <p class="note">{{ knownText('work', w.id) }}</p>
                    @if (metaOf('work', w.id).note; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                    <div class="actions">
                      <button class="button" type="button" (click)="saveWork(w)" [disabled]="metaOf('work', w.id).busy">Save the translation</button>
                      @if (metaOf('work', w.id).confirming) {
                        <button class="button button--danger" type="button" (click)="removeWork(w)">Yes, remove it</button>
                        <button class="button button--quiet" type="button" (click)="confirm('work', w.id, false)">Keep</button>
                      } @else {
                        <button class="button button--danger" type="button" (click)="confirm('work', w.id, true)" [disabled]="metaOf('work', w.id).busy">Remove the translation</button>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <p class="empty">No work to translate.</p>
            }
          </section>
        }
      } @else if (!problem()) {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .field--inline { min-inline-size: 14rem; }
    .item { border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .item[open] { display: grid; gap: var(--folio-space-3); padding-block-end: var(--folio-space-3); }
    .item > :not(summary) { margin-inline: var(--folio-space-3); }
    .item__head { display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-2); padding: var(--folio-space-2) var(--folio-space-3); cursor: pointer; font-size: var(--folio-step--1); font-weight: 500; }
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
  `
})
export class Translations {
  private readonly api = inject(PagesApi);
  private readonly session = inject(AdminSession);

  readonly limits = LIMITS;
  readonly content = signal<OwnerContent | null>(null);
  readonly problem = signal<string | null>(null);
  readonly lang = signal('');

  /** Every supported language but the one the portfolio is written in. */
  readonly languages = computed(() => {
    const own = this.content()?.portfolio.content.defaultLocale;
    return SUPPORTED_LANGUAGES.filter(l => l.code !== own);
  });
  /** One element while a language is chosen: re-renders the items, closed, when it changes. */
  readonly current = computed(() => (this.lang() ? [this.lang()] : []));

  private readonly meta = signal<Record<string, Meta>>({});
  private readonly profiles = signal<Record<string, ProfileDraft>>({});
  private readonly pages = signal<Record<string, PageDraft>>({});
  private readonly threads = signal<Record<string, ThreadDraft>>({});
  private readonly works = signal<Record<string, WorkDraft>>({});

  constructor() {
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (id) void this.load(id);
    });
    effect(() => {
      const options = this.languages();
      if (options.length && !options.some(l => l.code === this.lang())) this.lang.set(options[0].code);
    });
  }

  private async load(portfolioId: string): Promise<void> {
    try {
      const c = await firstValueFrom(this.api.content(portfolioId));
      this.content.set({
        ...c,
        pages: [...c.pages].sort((a, b) => a.order - b.order),
        threads: [...c.threads].sort((a, b) => a.order - b.order),
        work: [...c.work].sort((a, b) => a.title.localeCompare(b.title))
      });
      this.problem.set(null);
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The content could not be read.');
    }
  }

  // --- drafts, keyed by item and language ------------------------------------------------------

  private key(kind: Kind, id: string): string { return `${kind}|${id}|${this.lang()}`; }
  private draftKey(id: string): string { return `${id}|${this.lang()}`; }

  metaOf(kind: Kind, id: string): Meta { return this.meta()[this.key(kind, id)] ?? blankMeta(); }
  private patchMeta(kind: Kind, id: string, patch: Partial<Meta>, lang = this.lang()): void {
    const k = `${kind}|${id}|${lang}`;
    this.meta.update(m => ({ ...m, [k]: { ...(m[k] ?? blankMeta()), ...patch } }));
  }

  profileDraft(): ProfileDraft | null {
    const id = this.content()?.portfolio.content.id;
    return id ? this.profiles()[this.draftKey(id)] ?? null : null;
  }
  pageDraft(id: string): PageDraft | null { return this.pages()[this.draftKey(id)] ?? null; }
  threadDraft(id: string): ThreadDraft | null { return this.threads()[this.draftKey(id)] ?? null; }
  workDraft(id: string): WorkDraft | null { return this.works()[this.draftKey(id)] ?? null; }

  setProfile(key: 'headline' | 'bio' | 'availabilityNote', value: string): void {
    const id = this.content()?.portfolio.content.id;
    if (!id) return;
    const k = this.draftKey(id);
    this.profiles.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
  }
  setSectionTitle(sectionKey: string, value: string): void {
    const id = this.content()?.portfolio.content.id;
    if (!id) return;
    const k = this.draftKey(id);
    this.profiles.update(d => (d[k] ? { ...d, [k]: { ...d[k], sectionTitles: { ...d[k].sectionTitles, [sectionKey]: value } } } : d));
  }
  setPage<K extends keyof PageDraft>(id: string, key: K, value: PageDraft[K]): void {
    const k = this.draftKey(id);
    this.pages.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
  }
  setThread(id: string, key: keyof ThreadDraft, value: string): void {
    const k = this.draftKey(id);
    this.threads.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
  }
  setWork(id: string, key: keyof WorkDraft, value: string): void {
    const k = this.draftKey(id);
    this.works.update(d => (d[k] ? { ...d, [k]: { ...d[k], [key]: value } } : d));
  }

  /** The original body as a starting point, without its block ids: the translation's blocks are its own. */
  startFromOriginal(p: OwnerPage): void {
    const blocks = p.blocks.map(b => { const copy: Block = { ...b }; delete copy.id; return copy; });
    const k = this.draftKey(p.id);
    this.pages.update(d => ({ ...d, [k]: { title: d[k]?.title || p.title, blocks } }));
  }

  // --- opening an item: read what the public site shows in this language -----------------------

  async opened(kind: Kind, id: string, e: Event): Promise<void> {
    if (!(e.target as HTMLDetailsElement).open) return;
    const c = this.content();
    const slug = this.session.portfolio()?.slug;
    const lang = this.lang();
    if (!c || !slug || !lang) return;
    const k = `${id}|${lang}`;

    if (kind === 'profile') {
      if (this.profiles()[k]) return;
      const own = c.portfolio.content;
      const draft: ProfileDraft = { headline: '', bio: '', availabilityNote: '', sectionTitles: {} };
      this.profiles.update(d => ({ ...d, [k]: draft }));
      this.patchMeta('profile', id, { known: 'reading' }, lang);
      const exists = this.has(own.translations, lang);
      try {
        const shown = await firstValueFrom(this.api.publicPortfolio(slug, lang));
        if (shown.language === lang) {
          const titles: Record<string, string> = {};
          for (const s of shown.sections) {
            const original = own.sections.find(x => x.key === s.key)?.title ?? null;
            if (s.title && s.title !== original) titles[s.key] = s.title;
          }
          this.profiles.update(d => ({ ...d, [k]: {
            headline: differs(shown.headline, own.headline), bio: differs(shown.bio, own.bio),
            availabilityNote: differs(shown.availabilityNote, own.availabilityNote), sectionTitles: titles
          } }));
        }
        this.patchMeta('profile', id, { known: exists ? 'exists' : 'none' }, lang);
      } catch {
        this.patchMeta('profile', id, { known: exists ? 'unknown' : 'none' }, lang);
      }
      return;
    }

    if (kind === 'page') {
      if (this.pages()[k]) return;
      const page = c.pages.find(x => x.id === id);
      if (!page) return;
      this.pages.update(d => ({ ...d, [k]: { title: '', blocks: [] } }));
      this.patchMeta('page', id, { known: 'reading' }, lang);
      try {
        const shown = await firstValueFrom(this.api.publicPage(slug, page.slug, lang));
        if (shown.language === lang) {
          this.pages.update(d => ({ ...d, [k]: { title: shown.title, blocks: shown.blocks.map(b => ({ ...b })) } }));
          this.patchMeta('page', id, { known: 'exists' }, lang);
        } else {
          this.patchMeta('page', id, { known: 'none' }, lang);
        }
      } catch {
        this.patchMeta('page', id, { known: 'unknown' }, lang);
      }
      return;
    }

    if (kind === 'thread') {
      if (this.threads()[k]) return;
      const thread = c.threads.find(x => x.id === id);
      if (!thread) return;
      this.threads.update(d => ({ ...d, [k]: { title: '', claim: '' } }));
      this.patchMeta('thread', id, { known: 'reading' }, lang);
      try {
        const shown = await firstValueFrom(this.api.publicThread(slug, thread.slug, lang));
        if (shown.language === lang) {
          this.threads.update(d => ({ ...d, [k]: { title: shown.title, claim: shown.claim } }));
          this.patchMeta('thread', id, { known: 'exists' }, lang);
        } else {
          this.patchMeta('thread', id, { known: 'none' }, lang);
        }
      } catch {
        this.patchMeta('thread', id, { known: 'unknown' }, lang);
      }
      return;
    }

    if (this.works()[k]) return;
    const work = c.work.find(x => x.id === id);
    if (!work || work.primaryLanguage === lang) return;
    this.works.update(d => ({ ...d, [k]: { title: '', summary: '' } }));
    this.patchMeta('work', id, { known: 'reading' }, lang);
    try {
      const shown = await firstValueFrom(this.api.publicWork(slug, work.slug, lang));
      if (shown.title !== work.title || shown.summary !== work.summary) {
        this.works.update(d => ({ ...d, [k]: { title: shown.title, summary: shown.summary } }));
        this.patchMeta('work', id, { known: 'exists' }, lang);
      } else {
        this.patchMeta('work', id, { known: 'none' }, lang);
      }
    } catch {
      this.patchMeta('work', id, { known: 'unknown' }, lang);
    }
  }

  // --- saving and removing ---------------------------------------------------------------------

  async saveProfile(): Promise<void> {
    const c = this.content();
    const d = this.profileDraft();
    if (!c || !d) return;
    const id = c.portfolio.content.id;
    const sectionTitles: Record<string, string> = {};
    for (const [key, title] of Object.entries(d.sectionTitles)) if (title?.trim()) sectionTitles[key] = title.trim();
    const problem =
      !d.headline.trim() && !d.bio.trim() && !d.availabilityNote.trim() && !Object.keys(sectionTitles).length
        ? 'A translation has to say something: a headline, a bio, a note or a section title.'
        : d.headline.length > LIMITS.headline ? `The headline is at most ${LIMITS.headline} characters.`
        : d.bio.length > LIMITS.bio ? `The bio is at most ${LIMITS.bio} characters.`
        : d.availabilityNote.length > LIMITS.availabilityNote ? `The availability note is at most ${LIMITS.availabilityNote} characters.`
        : null;
    await this.write('profile', id, problem, async lang => {
      await firstValueFrom(this.api.setProfileTranslation(id, lang, {
        headline: d.headline.trim() || null, bio: d.bio.trim() || null,
        availabilityNote: d.availabilityNote.trim() || null, sectionTitles
      }));
      // The admin read lists which languages the profile has; reflect the save in it.
      this.content.update(x => x && ({ ...x, portfolio: { ...x.portfolio, content: { ...x.portfolio.content,
        translations: [...new Set([...(x.portfolio.content.translations ?? []), lang])] } } }));
    });
  }

  async removeProfile(): Promise<void> {
    const id = this.content()?.portfolio.content.id;
    if (!id) return;
    await this.erase('profile', id, async lang => {
      await firstValueFrom(this.api.removeProfileTranslation(id, lang));
      this.content.update(x => x && ({ ...x, portfolio: { ...x.portfolio, content: { ...x.portfolio.content,
        translations: (x.portfolio.content.translations ?? []).filter(l => l !== lang) } } }));
      this.profiles.update(d => ({ ...d, [`${id}|${lang}`]: { headline: '', bio: '', availabilityNote: '', sectionTitles: {} } }));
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
    await this.write('page', p.id, problem, lang =>
      firstValueFrom(this.api.setPageTranslation(p.id, lang, { title: d.title.trim(), blocks: d.blocks })));
  }

  async removePage(p: OwnerPage): Promise<void> {
    await this.erase('page', p.id, async lang => {
      await firstValueFrom(this.api.removePageTranslation(p.id, lang));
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
    await this.write('thread', t.id, problem, lang =>
      firstValueFrom(this.api.setThreadTranslation(t.id, lang, { title: d.title.trim(), claim: d.claim.trim() })));
  }

  async removeThread(t: Thread): Promise<void> {
    await this.erase('thread', t.id, async lang => {
      await firstValueFrom(this.api.removeThreadTranslation(t.id, lang));
      this.threads.update(d => ({ ...d, [`${t.id}|${lang}`]: { title: '', claim: '' } }));
    });
  }

  async saveWork(w: OwnerWork): Promise<void> {
    const d = this.workDraft(w.id);
    if (!d) return;
    const problem =
      !d.title.trim() || d.title.trim().length > LIMITS.workTitle ? `A translated title is required (at most ${LIMITS.workTitle} characters).`
        : !d.summary.trim() || d.summary.trim().length > LIMITS.workSummary ? `A translated summary is required (at most ${LIMITS.workSummary} characters).`
        : null;
    await this.write('work', w.id, problem, lang =>
      firstValueFrom(this.api.setWorkTranslation(w.id, lang, { title: d.title.trim(), summary: d.summary.trim() })));
  }

  async removeWork(w: OwnerWork): Promise<void> {
    await this.erase('work', w.id, async lang => {
      await firstValueFrom(this.api.removeWorkTranslation(w.id, lang));
      this.works.update(d => ({ ...d, [`${w.id}|${lang}`]: { title: '', summary: '' } }));
    });
  }

  confirm(kind: Kind, id: string, on: boolean): void { this.patchMeta(kind, id, { confirming: on, note: null }); }

  private async write(kind: Kind, id: string, problem: string | null, call: (lang: string) => Promise<void>): Promise<void> {
    const lang = this.lang();
    if (problem) { this.patchMeta(kind, id, { note: { text: problem, bad: true } }, lang); return; }
    this.patchMeta(kind, id, { busy: true, note: null, confirming: false }, lang);
    try {
      await call(lang);
      this.patchMeta(kind, id, { known: 'exists', note: { text: 'Saved.', bad: false } }, lang);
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
      this.patchMeta(kind, id, { known: 'none', note: { text: 'Removed. The original shows in its place.', bad: false } }, lang);
    } catch (e) {
      this.patchMeta(kind, id, { note: { text: problemText(e), bad: true } }, lang);
    } finally {
      this.patchMeta(kind, id, { busy: false, confirming: false }, lang);
    }
  }

  // --- words ------------------------------------------------------------------------------------

  knownShort(kind: Kind, id: string): string {
    switch (this.metaOf(kind, id).known) {
      case 'exists': return 'Translated';
      case 'none': return 'Not translated';
      case 'reading': return 'Reading…';
      default: return 'Open to see';
    }
  }

  knownText(kind: Kind, id: string): string {
    switch (this.metaOf(kind, id).known) {
      case 'exists': return 'A translation exists; the form shows it as the site does. Saving replaces it.';
      case 'none': return 'No translation yet; the site shows the original.';
      case 'reading': return 'Reading what the site shows in this language…';
      default: return 'Not readable while this is a draft or the portfolio is unpublished, so the form starts empty. Saving replaces any translation there is.';
    }
  }

  has(list: string[] | null | undefined, lang: string): boolean { return (list ?? []).includes(lang); }
  languageName(code: string): string { return SUPPORTED_LANGUAGES.find(l => l.code === code)?.name ?? code; }
  kindName(type: string): string { return kindName(type); }
  text(e: Event): string { return (e.target as HTMLInputElement).value; }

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

/** The translated value when it says something the original does not; empty otherwise. */
function differs(shown: string | null | undefined, original: string | null | undefined): string {
  return shown && shown !== original ? shown : '';
}

function problemText(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}
