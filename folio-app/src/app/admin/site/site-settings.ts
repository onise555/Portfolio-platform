import { DOCUMENT, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminApi, PortfolioAdmin } from '../admin-api';
import { AdminSession } from '../admin-session';
import { MediaApi } from '../media/media-api';
import { DeletePanel } from '../portfolio/delete-panel';
import { LocalePanel } from '../portfolio/locale-panel';
import { MediaPicker } from '../shared/media-picker';
import { unsavedGuard } from '../shared/unsaved';
import { LIMITS, SiteApi, SiteSettings, normaliseSlug, problemText } from './site-api';

type Note = { text: string; bad: boolean } | null;
type Key = 'pub' | 'general' | 'search' | 'slug';

const HOSTNAME = /^[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*(?::\d{1,5})?$/;

/** The part of the site settings the General panel edits. */
interface General { siteName: string; faviconId: string | null; assistantEnabled: boolean; timeZone: string; }

/** What a search engine and a shared link are told: the site's defaults and Home's own snippet. */
interface Search {
  visible: boolean;
  canonicalHost: string;
  defaultMetaTitle: string;
  defaultMetaDescription: string;
  defaultOgImageId: string | null;
  homeTitle: string;
  homeDescription: string;
  homeImageId: string | null;
}

/**
 * The site as one thing: whether it is on the web, what it is called, what search engines and
 * shared links are told, the language it is written in, and its address.
 *
 * The API keeps the site settings, Home's snippet and the address as three records; the screen
 * groups them by what the owner is deciding instead. General and Search & sharing both write the
 * site settings row, so each sends its own fields with the other's as last saved - saving one
 * panel never sends the other's unsaved edits. Every panel knows whether it has unsaved changes,
 * and leaving the screen with any asks first.
 *
 * Search visibility is one switch. The domain keeps a robots policy and an indexing kill switch
 * apart, and the public site closes itself when either says no; the switch sets both together
 * (Allow and on, or Deny and off), so there is no third state to explain.
 *
 * The address is behind "Advanced": changing it has consequences that differ between a published
 * site and a draft, spelled out before it is made, and it asks for the current address typed out.
 */
@Component({
  selector: 'folio-admin-site-settings',
  imports: [DatePipe, RouterLink, MediaPicker, LocalePanel, DeletePanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Site settings</h1>
          <p class="screen__lead">Whether the site is public, what it is called, how it looks in search results and shared links, and its address.</p>
        </div>
      </header>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (!admin()) {
        <p class="empty">Loading…</p>
      } @else {
        <!-- Publication ------------------------------------------------------------------- -->
        <section class="panel" aria-labelledby="pub-title">
          <h2 class="panel__title" id="pub-title">Publication</h2>
          <p class="note">
            <span class="state" [class.state--published]="published()">{{ published() ? 'Published' : 'Draft' }}</span>
            @if (published() && admin()!.publishedAt; as at) { &nbsp;since {{ at | date: 'd MMM yyyy, HH:mm' }} }
          </p>
          @if (published()) {
            <p class="field__help">Taking the site down makes every public address answer "not found" until it is published again.</p>
            @if (confirmUnpublish()) {
              <div class="actions">
                <button class="button button--danger" type="button" (click)="unpublish()" [disabled]="busy() === 'pub'">Yes, take the site down</button>
                <button class="button button--quiet" type="button" (click)="confirmUnpublish.set(false)">Keep it up</button>
              </div>
            } @else {
              <div class="actions"><button class="button button--quiet" type="button" (click)="confirmUnpublish.set(true)">Take the site down…</button></div>
            }
          } @else {
            <p class="field__help">Publishing needs a headline on the <a routerLink="/admin/profile">profile</a> and at least one visible section.</p>
            <div class="actions"><button class="button" type="button" (click)="publish()" [disabled]="busy() === 'pub'">Publish the site</button></div>
          }
          @if (notes()['pub']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>

        <!-- General ----------------------------------------------------------------------- -->
        <form class="panel" (submit)="$event.preventDefault(); saveGeneral()" novalidate aria-labelledby="gen-title">
          <h2 class="panel__title" id="gen-title">General</h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Site name <em>the browser tab and shared links · {{ g().siteName.length }}/{{ L.siteName }}</em></span>
              <input class="input" required [value]="g().siteName" (input)="patchG({ siteName: val($event) })" [attr.maxlength]="L.siteName" /></label>
            <div class="field">
              <span class="field__label">Favicon <em>the small mark in the browser tab</em></span>
              <folio-media-picker [value]="g().faviconId" label="Favicon" (picked)="patchG({ faviconId: $event?.id ?? null })" />
            </div>
          </div>
          @if (generalError(); as e) { <p class="note note--bad">{{ e }}</p> }
          <label class="field"><span class="field__label">Time zone of the site</span>
            <select class="input" (change)="patchG({ timeZone: val($event) })">
              @for (z of zones(); track z.id) { <option [value]="z.id" [selected]="z.id === g().timeZone">{{ z.label }}</option> }
            </select></label>
          <p class="field__help">Dates the site shows - when a piece was published, when feedback arrived - are written in this zone.
            Your notifications' quiet hours follow your own time zone, set under <a routerLink="/admin/account">Account &amp; security</a>.</p>
          <label class="check"><input type="checkbox" [checked]="g().assistantEnabled" (change)="patchG({ assistantEnabled: checked($event) })" /> Offer visitors the assistant ("Ask about my work")</label>
          <p class="field__help">Off removes it from every page and refuses new conversations; ones already open can still be read.</p>
          <div class="actions">
            <button class="button" type="submit" [disabled]="!generalDirty() || !!generalError() || busy() === 'general'">Save general settings</button>
            @if (generalDirty()) { <button class="button button--quiet" type="button" (click)="g.set(savedGeneral())" [disabled]="busy() === 'general'">Discard changes</button> }
            @if (notes()['general']; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </form>

        <folio-portfolio-locale [portfolioId]="admin()!.content.id" [current]="admin()!.content.defaultLocale"
                                [translations]="admin()!.content.translations ?? []" (saved)="refreshQuietly()" />

        <!-- Search & sharing -------------------------------------------------------------- -->
        <form class="panel" (submit)="$event.preventDefault(); saveSearch()" novalidate aria-labelledby="search-title">
          <h2 class="panel__title" id="search-title">Search &amp; sharing</h2>

          <label class="check"><input type="checkbox" [checked]="s().visible" (change)="patchS({ visible: checked($event) })" /> Visible to search engines</label>
          <p class="field__help">
            @if (s().visible) { Search engines may list the site. }
            @else { Every page asks search engines not to list it. Use this while the site is being rebuilt or before a launch. }
          </p>

          <h3 class="sub">Home</h3>
          <label class="field"><span class="field__label">Title <em>empty uses the default title, then your name · {{ s().homeTitle.length }}/{{ L.metaTitle }}</em></span>
            <input class="input" [value]="s().homeTitle" (input)="patchS({ homeTitle: val($event) })" [attr.maxlength]="L.metaTitle" /></label>
          <label class="field"><span class="field__label">Description <em>empty uses your headline · {{ s().homeDescription.length }}/{{ L.metaDescription }}</em></span>
            <textarea class="input input--area" rows="2" [value]="s().homeDescription" (input)="patchS({ homeDescription: val($event) })" [attr.maxlength]="L.metaDescription"></textarea></label>
          <div class="field">
            <span class="field__label">Image for shared links <em>none uses the default image</em></span>
            <folio-media-picker [value]="s().homeImageId" label="Image for Home in shared links" (picked)="pickedImage($event); patchS({ homeImageId: $event?.id ?? null })" />
          </div>

          <h3 class="sub">Every other page <em>when the page has none of its own</em></h3>
          <label class="field"><span class="field__label">Default title <em>{{ s().defaultMetaTitle.length }}/{{ L.metaTitle }}</em></span>
            <input class="input" [value]="s().defaultMetaTitle" (input)="patchS({ defaultMetaTitle: val($event) })" [attr.maxlength]="L.metaTitle" /></label>
          <label class="field"><span class="field__label">Default description <em>{{ s().defaultMetaDescription.length }}/{{ L.metaDescription }}</em></span>
            <textarea class="input input--area" rows="2" [value]="s().defaultMetaDescription" (input)="patchS({ defaultMetaDescription: val($event) })" [attr.maxlength]="L.metaDescription"></textarea></label>
          <div class="field">
            <span class="field__label">Default image for shared links</span>
            <folio-media-picker [value]="s().defaultOgImageId" label="Default image for shared links" (picked)="pickedImage($event); patchS({ defaultOgImageId: $event?.id ?? null })" />
          </div>

          <label class="field"><span class="field__label">Main web address <em>optional</em></span>
            <input class="input input--mono" [value]="s().canonicalHost" (input)="patchS({ canonicalHost: val($event) })" placeholder="example.com" autocomplete="off" spellcheck="false" /></label>
          @if (hostError(); as e) { <p class="note note--bad">{{ e }}</p> }
          <p class="field__help">Only needed when the site answers at more than one address - say both www.example.com and example.com.
            Name the one search engines should credit, without https:// or a path. Leave it empty otherwise.</p>

          <div class="field">
            <span class="field__label">How Home looks in a search result</span>
            <div class="snippet" aria-label="Search result preview">
              <span class="snippet__url">{{ origin() }}</span>
              <span class="snippet__title">{{ cut(previewTitle(), 60) }}</span>
              <span class="snippet__desc">{{ cut(previewDescription(), 160) || 'No description: search engines pick some text from the page.' }}</span>
            </div>
          </div>
          <div class="field">
            <span class="field__label">How a shared link to Home looks</span>
            <div class="card" aria-label="Shared link preview">
              @if (previewImage(); as src) { <img class="card__img" [src]="src" alt="" /> }
              @else { <span class="card__img card__img--none">No image: the link shows text only.</span> }
              <span class="card__body">
                <span class="card__site">{{ host() }}</span>
                <span class="card__title">{{ previewTitle() }}</span>
                <span class="card__desc">{{ previewDescription() }}</span>
              </span>
            </div>
          </div>

          <div class="actions">
            <button class="button" type="submit" [disabled]="!searchDirty() || !!hostError() || busy() === 'search'">Save search &amp; sharing</button>
            @if (searchDirty()) { <button class="button button--quiet" type="button" (click)="s.set(savedSearch())" [disabled]="busy() === 'search'">Discard changes</button> }
            @if (notes()['search']; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </form>

        <!-- Address ----------------------------------------------------------------------- -->
        <section class="panel" aria-labelledby="slug-title">
          <h2 class="panel__title" id="slug-title">Address</h2>
          <p class="note">The portfolio's address name is <code>{{ admin()!.content.slug }}</code>. Search results, the assistant's citations and
            older links name it (…/p/{{ admin()!.content.slug }}/…).</p>
          <details class="advanced" [open]="advancedOpen()" (toggle)="advancedOpen.set(isOpen($event))">
            <summary>Advanced: change the address name</summary>
            <div class="advanced__body">
              <label class="field"><span class="field__label">New address name</span>
                <input class="input input--mono" [value]="slug()" (input)="slug.set(val($event))" autocomplete="off" spellcheck="false" /></label>
              @if (slug() && normalised() !== slug()) { <p class="field__help">Stored as <code>{{ normalised() || '—' }}</code>.</p> }
              @if (slugError(); as e) { <p class="note note--bad">{{ e }}</p> }
              @if (slugChanged() && !slugError()) {
                @if (published()) {
                  <p class="note">The site is published, so the old name keeps working as a permanent redirect to <code>{{ normalised() }}</code>,
                    and the redirects left by renamed pieces move with it. Only the portfolio itself follows that redirect: its work list, pages,
                    feedback and sitemap under the old name stop answering.</p>
                } @else {
                  <p class="note">The site is a draft, so no redirect is kept: the old name simply stops answering.</p>
                }
                <p class="note">The public site is set up with its address name, so whoever hosts it must update that setting and redeploy it.</p>
                <label class="field"><span class="field__label">Type <strong>{{ admin()!.content.slug }}</strong> to confirm</span>
                  <input class="input input--mono" [value]="typed()" (input)="typed.set(val($event))" autocomplete="off" spellcheck="false" /></label>
              }
              <div class="actions">
                <button class="button button--danger" type="button" (click)="saveSlug()"
                        [disabled]="!slugChanged() || !!slugError() || typed().trim() !== admin()!.content.slug || busy() === 'slug'">Change the address name</button>
                @if (notes()['slug']; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
              </div>
            </div>
          </details>
        </section>

        <folio-portfolio-delete [portfolioId]="admin()!.content.id" [slug]="admin()!.content.slug" />
      }
    </div>
  `,
  styles: `
    code { font-family: var(--folio-font-mono); font-size: 0.95em; }
    .sub { font-size: var(--folio-step-0); font-weight: 500; margin: var(--folio-space-2) 0 0; }
    .sub em { font-style: normal; font-weight: 400; color: var(--folio-text-muted); font-size: var(--folio-step--1); margin-inline-start: 0.35em; }
    .snippet { display: grid; gap: 2px; padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); max-inline-size: 38rem; font-family: Arial, sans-serif; }
    .snippet__url { font-size: 0.8rem; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .snippet__title { font-size: 1.15rem; color: #1a0dab; line-height: 1.3; }
    .snippet__desc { font-size: 0.85rem; color: var(--folio-text-muted); line-height: 1.45; }
    @media (prefers-color-scheme: dark) { .snippet__title { color: #8ab4f8; } }
    .card { display: grid; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; max-inline-size: 26rem; background: var(--folio-bg); }
    .card__img { inline-size: 100%; aspect-ratio: 1.91 / 1; object-fit: cover; display: block; }
    .card__img--none { display: grid; place-items: center; font-size: var(--folio-step--1); color: var(--folio-text-muted); background: var(--folio-surface); padding: var(--folio-space-3); text-align: center; }
    .card__body { display: grid; gap: 2px; padding: var(--folio-space-2) var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .card__site { font-size: 0.75rem; color: var(--folio-text-muted); text-transform: uppercase; letter-spacing: 0.03em; }
    .card__title { font-weight: 600; font-size: var(--folio-step-0); }
    .card__desc { font-size: var(--folio-step--1); color: var(--folio-text-muted); display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .advanced summary { cursor: pointer; font-size: var(--folio-step--1); font-weight: 500; min-block-size: 32px; display: flex; align-items: center; }
    .advanced__body { display: grid; gap: var(--folio-space-3); padding-block-start: var(--folio-space-2); }
  `
})
export class SiteSettingsScreen {
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly media = inject(MediaApi);
  private readonly session = inject(AdminSession);
  private readonly document = inject(DOCUMENT);

  readonly L = LIMITS;

  readonly admin = signal<PortfolioAdmin | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<Key | null>(null);
  readonly notes = signal<Record<string, Note>>({});
  readonly confirmUnpublish = signal(false);

  /** The settings row as last read or saved: what each panel's save fills the other panel's fields from. */
  private readonly savedRow = signal<SiteSettings | null>(null);

  readonly savedGeneral = signal<General>({ siteName: '', faviconId: null, assistantEnabled: true, timeZone: 'UTC' });
  readonly g = signal<General>(this.savedGeneral());
  readonly savedSearch = signal<Search>(emptySearch());
  readonly s = signal<Search>(this.savedSearch());

  readonly generalDirty = computed(() => !same(this.g(), this.savedGeneral()));
  readonly searchDirty = computed(() => !same(this.s(), this.savedSearch()));

  readonly generalError = computed(() => {
    const v = this.g();
    if (!v.siteName.trim()) return 'The site needs a name.';
    if (!validZone(v.timeZone)) return 'Choose a time zone from the list.';
    return null;
  });
  readonly hostError = computed(() => {
    const h = this.s().canonicalHost.trim();
    if (!h) return null;
    if (/^https?:\/\//i.test(h) || h.includes('/')) return 'Just the address - no https:// and no path after it.';
    return h.length <= 253 && HOSTNAME.test(h) ? null : 'That is not a web address: letters, digits, hyphens and dots, like example.com.';
  });

  readonly zones = computed(() => zoneOptions(this.g().timeZone));

  // --- the previews ---------------------------------------------------------------------------

  /** Image addresses by media id: from the picker when one is chosen, read once otherwise. */
  private readonly imageUrls = signal<Record<string, string>>({});
  readonly host = computed(() => this.s().canonicalHost.trim() || this.document.location?.host || 'your-site');
  readonly origin = computed(() => `https://${this.host()}`);
  readonly previewTitle = computed(() => {
    const v = this.s();
    return v.homeTitle.trim() || v.defaultMetaTitle.trim() || this.admin()?.content.fullName || this.g().siteName;
  });
  readonly previewDescription = computed(() => {
    const v = this.s();
    return v.homeDescription.trim() || this.admin()?.content.headline || v.defaultMetaDescription.trim() || '';
  });
  readonly previewImage = computed(() => {
    const id = this.s().homeImageId ?? this.s().defaultOgImageId;
    return id ? this.imageUrls()[id] || null : null;
  });

  // --- the address ----------------------------------------------------------------------------

  readonly advancedOpen = signal(false);
  readonly slug = signal('');
  readonly typed = signal('');
  readonly normalised = computed(() => normaliseSlug(this.slug()));
  readonly slugChanged = computed(() => !!this.admin() && !!this.slug().trim() && this.normalised() !== this.admin()!.content.slug);
  readonly slugError = computed(() => {
    const s = this.normalised();
    if (!this.slugChanged()) return null;
    if (s.length < LIMITS.slugMin) return `An address name is at least ${LIMITS.slugMin} latin letters, digits or hyphens.`;
    if (s.length > LIMITS.slugMax) return `An address name is at most ${LIMITS.slugMax} characters.`;
    return null;
  });

  readonly published = computed(() => this.admin()?.state === 'Published');

  private readonly guard = unsavedGuard(
    () => this.generalDirty() || this.searchDirty() || this.slugChanged(), 'the unsaved site settings');
  askLeave() { return this.guard.ask(); }

  /** Tracked by id alone: this screen writes the session's summary back, and must not re-read on that. */
  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
    // The preview's picture, for an image chosen before this visit.
    effect(() => {
      const v = this.s();
      const known = this.imageUrls();
      for (const id of [v.homeImageId, v.defaultOgImageId]) if (id && !(id in known)) void this.resolveImage(id);
    });
  }

  reload(): void {
    const id = this.portfolioId();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const [admin, settings] = await Promise.all([
        firstValueFrom(this.adminApi.portfolio(id)),
        firstValueFrom(this.api.settings(id))
      ]);
      this.takeSettings(settings);
      this.applyAdmin(admin);
      this.slug.set('');
      this.typed.set('');
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  private takeSettings(row: SiteSettings): void {
    this.savedRow.set(row);
    const general: General = { siteName: row.siteName, faviconId: row.faviconId ?? null, assistantEnabled: row.assistantEnabled, timeZone: row.timeZone };
    this.savedGeneral.set(general);
    this.g.set(general);
  }

  /** Takes the portfolio record; Home's snippet half of the search panel lives on it. */
  private applyAdmin(admin: PortfolioAdmin): void {
    this.admin.set(admin);
    const row = this.savedRow();
    const seo = admin.content.seo;
    const search: Search = {
      visible: row ? row.indexingEnabled && row.robots !== 'Deny' : true,
      canonicalHost: row?.canonicalHost ?? '',
      defaultMetaTitle: row?.defaultMetaTitle ?? '',
      defaultMetaDescription: row?.defaultMetaDescription ?? '',
      defaultOgImageId: row?.defaultOgImageId ?? null,
      homeTitle: seo.metaTitle ?? '',
      homeDescription: seo.metaDescription ?? '',
      homeImageId: seo.ogImageId ?? null
    };
    this.savedSearch.set(search);
    this.s.set(search);
    // The session's summary is what the shell and other screens read; keep it in step.
    const summary = this.session.portfolio();
    if (summary) this.session.portfolio.set({ ...summary, slug: admin.content.slug, state: admin.state });
  }

  /** After the language panel saved: the record again, without touching this screen's unsaved edits. */
  async refreshQuietly(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    try { this.admin.set(await firstValueFrom(this.adminApi.portfolio(id))); } catch { /* the panel already said it saved */ }
  }

  patchG(p: Partial<General>): void { this.g.update(v => ({ ...v, ...p })); this.clearNote('general'); }
  patchS(p: Partial<Search>): void { this.s.update(v => ({ ...v, ...p })); this.clearNote('search'); }

  pickedImage(m: { id: string; storageKey: string } | null): void {
    if (m) this.imageUrls.update(u => ({ ...u, [m.id]: this.adminApi.mediaUrl(m.storageKey) }));
  }

  private async resolveImage(id: string): Promise<void> {
    this.imageUrls.update(u => ({ ...u, [id]: '' }));
    try {
      const m = await firstValueFrom(this.media.get(id));
      this.imageUrls.update(u => ({ ...u, [id]: this.adminApi.mediaUrl(m.storageKey) }));
    } catch { /* the preview shows no picture; the picker says what is wrong */ }
  }

  async publish(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    await this.run('pub', async () => {
      await firstValueFrom(this.api.publish(id));
      this.applyAdminKeepingEdits(await firstValueFrom(this.adminApi.portfolio(id)));
      return 'The site is published.';
    });
  }

  async unpublish(): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    await this.run('pub', async () => {
      await firstValueFrom(this.api.unpublish(id));
      this.confirmUnpublish.set(false);
      this.applyAdminKeepingEdits(await firstValueFrom(this.adminApi.portfolio(id)));
      return 'The site is taken down. It is a draft again.';
    });
  }

  async saveGeneral(): Promise<void> {
    const id = this.portfolioId();
    if (!id || this.generalError() || !this.generalDirty()) return;
    const v = { ...this.g(), siteName: this.g().siteName.trim() };
    await this.run('general', async () => {
      const body = this.settingsBody({ general: v });
      await firstValueFrom(this.api.saveSettings(id, body));
      this.savedRow.update(r => (r ? { ...r, ...body } : r));
      this.savedGeneral.set(v);
      this.g.set(v);
      return 'Saved.';
    });
  }

  async saveSearch(): Promise<void> {
    const id = this.portfolioId();
    if (!id || this.hostError() || !this.searchDirty()) return;
    const v = this.s();
    const was = this.savedSearch();
    const settingsChanged = v.visible !== was.visible || v.canonicalHost !== was.canonicalHost || v.defaultMetaTitle !== was.defaultMetaTitle
      || v.defaultMetaDescription !== was.defaultMetaDescription || v.defaultOgImageId !== was.defaultOgImageId;
    const homeChanged = v.homeTitle !== was.homeTitle || v.homeDescription !== was.homeDescription || v.homeImageId !== was.homeImageId;
    await this.run('search', async () => {
      if (settingsChanged) {
        const body = this.settingsBody({ search: v });
        await firstValueFrom(this.api.saveSettings(id, body));
        this.savedRow.update(r => (r ? { ...r, ...body } : r));
        this.savedSearch.update(s => ({ ...s, visible: v.visible, canonicalHost: v.canonicalHost.trim(), defaultMetaTitle: v.defaultMetaTitle.trim(),
          defaultMetaDescription: v.defaultMetaDescription.trim(), defaultOgImageId: v.defaultOgImageId }));
      }
      if (homeChanged) {
        try {
          await firstValueFrom(this.api.saveSeo(id, {
            metaTitle: v.homeTitle.trim() || null, metaDescription: v.homeDescription.trim() || null, ogImageId: v.homeImageId
          }));
        } catch (e) {
          // The defaults may have gone through; keep Home's edits on screen and say which half did not.
          this.s.set({ ...this.savedSearch(), homeTitle: v.homeTitle, homeDescription: v.homeDescription, homeImageId: v.homeImageId });
          throw settingsChanged ? { detail: `The defaults are saved; Home's snippet is not: ${problemText(e)}` } : e;
        }
        this.savedSearch.update(s => ({ ...s, homeTitle: v.homeTitle.trim(), homeDescription: v.homeDescription.trim(), homeImageId: v.homeImageId }));
      }
      this.s.set(this.savedSearch());
      return 'Saved.';
    });
  }

  async saveSlug(): Promise<void> {
    const id = this.portfolioId();
    const current = this.admin()?.content.slug;
    if (!id || !this.slugChanged() || this.slugError() || this.typed().trim() !== current) return;
    const next = this.normalised();
    await this.run('slug', async () => {
      await firstValueFrom(this.api.changeSlug(id, next));
      this.applyAdminKeepingEdits(await firstValueFrom(this.adminApi.portfolio(id)));
      this.slug.set('');
      this.typed.set('');
      return `The address name is now ${next}.`;
    });
  }

  /** A fresh portfolio record after publishing or a rename, without dropping unsaved snippet edits. */
  private applyAdminKeepingEdits(admin: PortfolioAdmin): void {
    const edits = this.s();
    const dirty = this.searchDirty();
    this.applyAdmin(admin);
    if (dirty) this.s.set(edits);
  }

  /**
   * The whole settings row the API replaces, from one panel's edits and the other's saved values.
   * The robots policy and the indexing switch move together: Allow and on, or Deny and off.
   */
  private settingsBody(edit: { general?: General; search?: Search }) {
    const row = this.savedRow();
    const g = edit.general ?? this.savedGeneral();
    const s = edit.search ?? this.savedSearch();
    return {
      siteName: g.siteName.trim(),
      faviconId: g.faviconId,
      assistantEnabled: g.assistantEnabled,
      timeZone: g.timeZone,
      defaultMetaTitle: s.defaultMetaTitle.trim() || null,
      defaultMetaDescription: s.defaultMetaDescription.trim() || null,
      defaultOgImageId: s.defaultOgImageId,
      canonicalHost: s.canonicalHost.trim() || null,
      robots: edit.search ? (s.visible ? 'Allow' : 'Deny') : (row?.robots ?? 'Allow'),
      indexingEnabled: edit.search ? s.visible : (row?.indexingEnabled ?? true)
    };
  }

  cut(text: string, max: number): string { return text.length > max ? text.slice(0, max - 1).trimEnd() + '…' : text; }
  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }
  isOpen(e: Event): boolean { return (e.target as HTMLDetailsElement).open; }

  private clearNote(key: Key): void {
    if (this.notes()[key]) this.notes.update(n => ({ ...n, [key]: null }));
  }

  private async run(key: Key, work: () => Promise<string>): Promise<void> {
    this.busy.set(key);
    this.notes.update(n => ({ ...n, [key]: null }));
    try {
      const text = await work();
      this.notes.update(n => ({ ...n, [key]: { text, bad: false } }));
    } catch (e) {
      this.notes.update(n => ({ ...n, [key]: { text: problemText(e), bad: true } }));
    } finally {
      this.busy.set(null);
    }
  }
}

function emptySearch(): Search {
  return { visible: true, canonicalHost: '', defaultMetaTitle: '', defaultMetaDescription: '', defaultOgImageId: null, homeTitle: '', homeDescription: '', homeImageId: null };
}

function same<T extends object>(a: T, b: T): boolean {
  return (Object.keys(a) as (keyof T)[]).every(k => a[k] === b[k]);
}

function validZone(zone: string): boolean {
  try { new Intl.DateTimeFormat('en', { timeZone: zone }); return true; } catch { return false; }
}

/** Every IANA zone the browser knows, each with its offset now: "Europe/Tbilisi (GMT+4)". Built once. */
let ZONES: { id: string; label: string }[] | null = null;
function zoneOptions(current: string): { id: string; label: string }[] {
  if (!ZONES) {
    const intl = Intl as unknown as { supportedValuesOf?: (key: string) => string[] };
    let ids: string[] = [];
    try { ids = intl.supportedValuesOf?.('timeZone') ?? []; } catch { ids = []; }
    if (!ids.includes('UTC')) ids = ['UTC', ...ids];
    ZONES = ids.map(id => ({ id, label: zoneLabel(id) }));
  }
  return ZONES.some(z => z.id === current) || !current ? ZONES : [{ id: current, label: zoneLabel(current) }, ...ZONES];
}

function zoneLabel(id: string): string {
  try {
    const part = new Intl.DateTimeFormat('en-GB', { timeZone: id, timeZoneName: 'shortOffset' })
      .formatToParts(new Date()).find(p => p.type === 'timeZoneName')?.value;
    const name = id.replace(/_/g, ' ');
    return part && part !== 'GMT' ? `${name} (${part})` : name;
  } catch {
    return id;
  }
}
