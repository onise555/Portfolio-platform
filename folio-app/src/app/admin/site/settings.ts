import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable, firstValueFrom, forkJoin } from 'rxjs';
import { AdminSession } from '../admin-session';
import { FeedbackPolicy, LANGUAGES, MediaAsset, PortfolioAdmin, Section, SiteApi, SiteSettings, SocialLink, WorkItemSummary, reason, remote } from './site-api';

const SECTION_KINDS = ['About', 'Skills', 'Work', 'Experience', 'Education', 'Testimonials', 'Contact', 'Languages', 'Certificates', 'Awards'];
const PRIMITIVES = ['Stack', 'Grid', 'Masonry', 'Split', 'Carousel', 'Scene3D', 'Marquee', 'Orbit', 'Sticky'];
const SOCIAL_KINDS = ['GitHub', 'LinkedIn', 'Upwork', 'Behance', 'YouTube', 'Telegram', 'X', 'Website', 'Other'];

/**
 * The portfolio's own settings - what is not the profile and not the work. One read of the
 * portfolio, then one panel per thing the API keeps apart, each saved on its own: the sections
 * of Home (order, shown or not, which layout primitive draws it), the showcase (up to four
 * pieces), the feedback policy, the site's language and the profile in the other one, the
 * contact, the address, the search defaults, and the site's name and indexing.
 *
 * A refusal lands beside the panel it belongs to. The slug panel says what a slug change does
 * before it is done: the old address goes on redirecting, the API writes that redirect itself.
 */
@Component({
  selector: 'folio-site-settings',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Settings</h1>
          <p class="screen__lead">What the site is and how Home is put together. The CV - experience, education, skills - is <a routerLink="/admin/settings/cv">its own screen</a>.</p>
        </div>
      </header>

      @switch (data().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          <!-- Sections -->
          <section class="panel">
            <div class="screen__head">
              <h2 class="panel__title">Home's sections</h2>
              <div class="actions">
                <select class="input" style="inline-size:auto" [value]="newSection()" (change)="newSection.set(asInput($event).value)" aria-label="Section kind">
                  @for (k of sectionKinds; track k) { <option [value]="k" [selected]="k === (newSection())">{{ k === 'Testimonials' ? 'References' : k }}</option> }
                </select>
                <button class="button button--quiet" type="button" (click)="addSection()">Add a section</button>
              </div>
            </div>
            <table class="table">
              <thead><tr><th>Section</th><th>Title</th><th>Drawn as</th><th>Shown</th><th></th></tr></thead>
              <tbody>
                @for (s of sections(); track s.key; let i = $index) {
                  <tr>
                    <td>{{ s.kind === 'Testimonials' ? 'References' : s.kind }}<br /><small class="note">#{{ s.key }}</small></td>
                    <td><input class="input" [value]="s.title ?? ''" (input)="setSection(i, 'title', asInput($event).value || null)" placeholder="its own name" aria-label="Title" /></td>
                    <td><select class="input" [value]="s.layout?.primitive ?? ''" (change)="setLayout(i, asInput($event).value)" aria-label="Layout">
                      <option value="" [selected]="'' === (s.layout?.primitive ?? '')">As the renderer decides</option>
                      @for (p of primitives; track p) { <option [value]="p" [selected]="p === (s.layout?.primitive ?? '')">{{ p }}</option> }
                    </select></td>
                    <td><label class="check"><input type="checkbox" [checked]="s.isVisible" (change)="setSection(i, 'isVisible', !s.isVisible)" /> on the page</label></td>
                    <td class="actions">
                      <button class="button button--quiet" type="button" (click)="moveSection(i, -1)" [disabled]="i === 0">Up</button>
                      <button class="button button--quiet" type="button" (click)="moveSection(i, 1)" [disabled]="i === sections().length - 1">Down</button>
                      <button class="button button--danger" type="button" (click)="removeSection(i)">Remove</button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            <div class="actions">
              <button class="button" type="button" (click)="saveSections()" [disabled]="busy() === 'sections'">Save the sections</button>
              @if (notes()['sections']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Showcase -->
          <section class="panel">
            <h2 class="panel__title">Showcase <em class="note">{{ showcase().size }} of 4</em></h2>
            <p class="note">The pieces Home leads with. Up to four; the rest of the work follows in its own order.</p>
            <div class="actions">
              @for (w of work(); track w.id) {
                <label class="check"><input type="checkbox" [checked]="showcase().has(w.id)" [disabled]="!showcase().has(w.id) && showcase().size >= 4" (change)="toggleShowcase(w.id)" /> {{ w.title }}{{ w.state === 'Published' ? '' : ' (draft)' }}</label>
              }
              @if (!work().length) { <span class="note">No work to feature yet.</span> }
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="saveShowcase()" [disabled]="busy() === 'showcase'">Save the showcase</button>
              @if (notes()['showcase']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Feedback -->
          <section class="panel">
            <h2 class="panel__title">References</h2>
            <div class="actions">
              <label class="check"><input type="checkbox" [checked]="policy().acceptsFeedback" (change)="setPolicy('acceptsFeedback')" /> Visitors can leave a reference</label>
              <label class="check"><input type="checkbox" [checked]="policy().requiresApproval" (change)="setPolicy('requiresApproval')" /> Shown only once approved</label>
              <label class="check"><input type="checkbox" [checked]="policy().allowsAnonymous" (change)="setPolicy('allowsAnonymous')" /> A name is optional</label>
              <label class="check"><input type="checkbox" [checked]="policy().requiresRating" (change)="setPolicy('requiresRating')" /> A rating is required</label>
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="savePolicy()" [disabled]="busy() === 'policy'">Save the policy</button>
              @if (notes()['policy']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Language -->
          <section class="panel">
            <h2 class="panel__title">Language</h2>
            <div class="row row--2">
              <label class="field"><span class="field__label">The site's own language <em>the profile is written in it</em></span>
                <select class="input" [value]="locale()" (change)="locale.set(asInput($event).value)">
                  @for (l of languages; track l) { <option [value]="l" [selected]="l === (locale())">{{ languageName(l) }}</option> }
                </select></label>
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="saveLocale()" [disabled]="busy() === 'locale'">Save the language</button>
              @if (notes()['locale']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>

            <h3 class="panel__title">The profile in {{ languageName(other()) }}</h3>
            <p class="note">The headline, bio and availability note in the other language; the name stays. Section titles can be given their own words too.</p>
            <label class="field"><span class="field__label">Headline</span><input class="input" [value]="tr().headline" (input)="setTr('headline', asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Bio</span><textarea class="input input--area" rows="5" [value]="tr().bio" (input)="setTr('bio', asInput($event).value)"></textarea></label>
            <label class="field"><span class="field__label">Availability note</span><input class="input" [value]="tr().availabilityNote" (input)="setTr('availabilityNote', asInput($event).value)" /></label>
            <div class="row row--2">
              @for (s of sections(); track s.key) {
                <label class="field"><span class="field__label">{{ s.kind === 'Testimonials' ? 'References' : s.kind }} section title</span><input class="input" [value]="tr().sectionTitles[s.key] || ''" (input)="setTrSection(s.key, asInput($event).value)" /></label>
              }
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="saveTranslation()" [disabled]="busy() === 'translation'">Save the {{ languageName(other()) }} profile</button>
              <button class="button button--danger" type="button" (click)="removeTranslation()" [disabled]="busy() === 'translation'">Remove it</button>
              @if (notes()['translation']; as n) { <span class="note" [class.note--bad]="!n.startsWith('Saved') && !n.startsWith('Removed')" [class.note--ok]="n.startsWith('Saved') || n.startsWith('Removed')">{{ n }}</span> }
            </div>
          </section>

          <!-- Contact -->
          <section class="panel">
            <h2 class="panel__title">Contact</h2>
            <div class="row row--3">
              <label class="field"><span class="field__label">Email <em>the footer, at display size</em></span><input class="input" type="email" [value]="contact().email" (input)="setContact('email', asInput($event).value)" required /></label>
              <label class="field"><span class="field__label">Phone</span><input class="input" type="tel" [value]="contact().phone" (input)="setContact('phone', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Booking address</span><input class="input" type="url" [value]="contact().bookingUrl" (input)="setContact('bookingUrl', asInput($event).value)" /></label>
            </div>
            <div class="field"><span class="field__label">Links</span></div>
            @for (l of contact().socials; track $index; let i = $index) {
              <div class="row row--3">
                <label class="field"><span class="field__label">Address</span><input class="input" type="url" [value]="l.url" (input)="setSocial(i, 'url', asInput($event).value)" required /></label>
                <label class="field"><span class="field__label">Kind</span>
                  <select class="input" [value]="l.kind" (change)="setSocial(i, 'kind', asInput($event).value)">
                    @for (k of socialKinds; track k) { <option [value]="k" [selected]="k === (l.kind)">{{ k }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Label <em>optional</em></span>
                  <span class="actions"><input class="input" [value]="l.label ?? ''" (input)="setSocial(i, 'label', asInput($event).value || null)" />
                  <button class="button button--danger" type="button" (click)="removeSocial(i)">Remove</button></span></label>
              </div>
            }
            <div class="actions">
              <button class="button button--quiet" type="button" (click)="addSocial()">Add a link</button>
              <button class="button" type="button" (click)="saveContact()" [disabled]="!contact().email || busy() === 'contact'">Save the contact</button>
              @if (notes()['contact']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Slug -->
          <section class="panel">
            <h2 class="panel__title">Address</h2>
            <p class="note">The portfolio is at /{{ currentSlug() }}. Changing it moves every address on the site; the old one goes on redirecting to the new one, which the site writes down under Redirects by itself.</p>
            <div class="row row--2">
              <label class="field"><span class="field__label">New address</span><input class="input" [value]="slug()" (input)="slug.set(asInput($event).value)" pattern="[a-z0-9-]+" /></label>
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="saveSlug()" [disabled]="!slug() || slug() === currentSlug() || busy() === 'slug'">Change the address</button>
              @if (notes()['slug']; as n) { <span class="note" [class.note--bad]="!n.startsWith('Changed')" [class.note--ok]="n.startsWith('Changed')">{{ n }}</span> }
            </div>
          </section>

          <!-- SEO -->
          <section class="panel">
            <h2 class="panel__title">Search and sharing</h2>
            <div class="row row--2">
              <label class="field"><span class="field__label">Meta title <em>the tab and the result; empty uses the name</em></span><input class="input" [value]="seo().metaTitle" (input)="setSeo('metaTitle', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Picture when shared</span>
                <select class="input" [value]="seo().ogImageId" (change)="setSeo('ogImageId', asInput($event).value)">
                  <option value="" [selected]="'' === (seo().ogImageId)">None</option>
                  @for (m of images(); track m.id) { <option [value]="m.id" [selected]="m.id === (seo().ogImageId)">{{ m.altText || m.storageKey }}</option> }
                </select></label>
            </div>
            <label class="field"><span class="field__label">Meta description</span><textarea class="input input--area" rows="2" [value]="seo().metaDescription" (input)="setSeo('metaDescription', asInput($event).value)"></textarea></label>
            <div class="actions">
              <button class="button" type="button" (click)="saveSeo()" [disabled]="busy() === 'seo'">Save</button>
              @if (notes()['seo']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>

          <!-- Site -->
          <section class="panel">
            <h2 class="panel__title">The site</h2>
            <div class="row row--2">
              <label class="field"><span class="field__label">Site name</span><input class="input" [value]="site().siteName" (input)="setSite('siteName', asInput($event).value)" required /></label>
              <label class="field"><span class="field__label">Canonical host <em>folio.example, when behind more than one</em></span><input class="input" [value]="site().canonicalHost ?? ''" (input)="setSite('canonicalHost', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Default meta title</span><input class="input" [value]="site().defaultMetaTitle ?? ''" (input)="setSite('defaultMetaTitle', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Default meta description</span><input class="input" [value]="site().defaultMetaDescription ?? ''" (input)="setSite('defaultMetaDescription', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Default picture when shared</span>
                <select class="input" [value]="site().defaultOgImageId ?? ''" (change)="setSite('defaultOgImageId', asInput($event).value)">
                  <option value="" [selected]="'' === (site().defaultOgImageId ?? '')">None</option>
                  @for (m of images(); track m.id) { <option [value]="m.id" [selected]="m.id === (site().defaultOgImageId ?? '')">{{ m.altText || m.storageKey }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Favicon</span>
                <select class="input" [value]="site().faviconId ?? ''" (change)="setSite('faviconId', asInput($event).value)">
                  <option value="" [selected]="'' === (site().faviconId ?? '')">The built-in one</option>
                  @for (m of images(); track m.id) { <option [value]="m.id" [selected]="m.id === (site().faviconId ?? '')">{{ m.altText || m.storageKey }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Robots</span><input class="input" [value]="site().robots" (input)="setSite('robots', asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Time zone</span><input class="input" [value]="site().timeZone" (input)="setSite('timeZone', asInput($event).value)" placeholder="Asia/Tbilisi" /></label>
            </div>
            <label class="check"><input type="checkbox" [checked]="site().indexingEnabled" (change)="setSite('indexingEnabled', !site().indexingEnabled)" /> Search engines may index the site</label>
            <div class="actions">
              <button class="button" type="button" (click)="saveSite()" [disabled]="!site().siteName || busy() === 'site'">Save the site</button>
              @if (notes()['site']; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
            </div>
          </section>
        }
      }
    </div>
  `,
  styles: `.table .input { min-block-size: 36px; padding-block: 0; }`
})
export class Settings {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  readonly sectionKinds = SECTION_KINDS;
  readonly primitives = PRIMITIVES;
  readonly socialKinds = SOCIAL_KINDS;
  readonly languages = LANGUAGES;

  private readonly source = remote(() => {
    const p = this.session.portfolio();
    return p ? forkJoin({ admin: this.api.portfolio(p.id), work: this.api.work(p.id), media: this.api.media(), site: this.api.site(p.id) }) : null;
  });
  readonly data = this.source.value;
  readonly problem = computed(() => { const r = this.data(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly work = computed<WorkItemSummary[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.work : []; });
  readonly images = computed<MediaAsset[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.media.filter(m => m.kind !== 'Video') : []; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  // Each panel's own copy, filled when the read lands and re-filled after a save.
  readonly sections = signal<Section[]>([]);
  readonly newSection = signal('About');
  readonly showcase = signal(new Set<string>());
  readonly policy = signal<FeedbackPolicy>({ acceptsFeedback: true, requiresApproval: true, allowsAnonymous: false, requiresRating: false });
  readonly locale = signal('en');
  readonly other = computed(() => LANGUAGES.find(l => l !== this.locale()) ?? 'ka');
  readonly tr = signal({ headline: '', bio: '', availabilityNote: '', sectionTitles: {} as Record<string, string> });
  readonly contact = signal({ email: '', phone: '', bookingUrl: '', socials: [] as SocialLink[] });
  readonly currentSlug = signal('');
  readonly slug = signal('');
  readonly seo = signal({ metaTitle: '', metaDescription: '', ogImageId: '' });
  readonly site = signal<SiteSettings>({ siteName: '', robots: 'Allow', indexingEnabled: true, timeZone: 'UTC' });

  constructor() {
    // Fill the panels from each fresh read; a save reloads, and the reload refills.
    effect(() => {
      const r = this.data();
      if (r.state === 'ready') untracked(() => this.fillFrom(r.data.admin, r.data.site));
    });
  }

  private fillFrom(admin: PortfolioAdmin, site: SiteSettings): void {
    const c = admin.content;
    this.sections.set(c.sections.map(s => ({ ...s })).sort((a, b) => a.order - b.order));
    this.showcase.set(new Set(c.showcase));
    this.policy.set({ ...admin.feedbackPolicy });
    this.locale.set(c.defaultLocale);
    this.contact.set({ email: c.contact.email, phone: c.contact.phone ?? '', bookingUrl: c.contact.bookingUrl ?? '', socials: c.contact.socials.map(s => ({ ...s })) });
    this.currentSlug.set(c.slug);
    this.slug.set(c.slug);
    this.seo.set({ metaTitle: c.seo.metaTitle ?? '', metaDescription: c.seo.metaDescription ?? '', ogImageId: c.seo.ogImageId ?? '' });
    this.site.set({ ...site });
    void this.loadTranslation(c.slug, c.translations ?? []);
  }

  /** The other language's profile, as the public side says it - only a published portfolio answers. */
  private async loadTranslation(slug: string, present: string[]): Promise<void> {
    const lang = this.other();
    const empty = { headline: '', bio: '', availabilityNote: '', sectionTitles: {} as Record<string, string> };
    if (!present.includes(lang) || this.session.portfolio()?.state !== 'Published') { this.tr.set(empty); return; }
    const p = await firstValueFrom(this.api.publicPortfolio(slug, lang));
    if (!p || p.language !== lang) { this.tr.set(empty); return; }
    const titles: Record<string, string> = {};
    for (const s of p.sections) if (s.title) titles[s.key] = s.title;
    this.tr.set({ headline: p.headline ?? '', bio: p.bio ?? '', availabilityNote: p.availabilityNote ?? '', sectionTitles: titles });
  }

  reload(): void { this.source.reload(); }

  // --- sections ---
  setSection(i: number, key: 'title' | 'isVisible', value: string | boolean | null): void {
    this.sections.update(s => s.map((x, j) => (j === i ? { ...x, [key]: value } : x)));
  }
  setLayout(i: number, primitive: string): void {
    this.sections.update(s => s.map((x, j) => (j === i ? { ...x, layout: primitive ? { ...(x.layout ?? {}), primitive } : null } : x)));
  }
  moveSection(i: number, by: number): void {
    this.sections.update(s => {
      const next = [...s];
      const j = i + by;
      if (j < 0 || j >= next.length) return s;
      [next[i], next[j]] = [next[j], next[i]];
      return next;
    });
  }
  removeSection(i: number): void { this.sections.update(s => s.filter((_, j) => j !== i)); }
  addSection(): void {
    const kind = this.newSection();
    const base = kind.toLowerCase();
    const taken = new Set(this.sections().map(s => s.key));
    let key = base;
    for (let n = 2; taken.has(key); n++) key = `${base}-${n}`;
    this.sections.update(s => [...s, { kind, key, order: s.length, isVisible: true, title: null, filter: { facets: [], disciplineIds: [], tagIds: [] } }]);
  }
  async saveSections(): Promise<void> {
    const id = this.portfolioId();
    const ordered = this.sections().map((s, i) => ({ ...s, order: i }));
    await this.act('sections', () => this.api.setSections(id, ordered));
  }

  // --- showcase ---
  toggleShowcase(id: string): void { this.showcase.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; }); }
  async saveShowcase(): Promise<void> { await this.act('showcase', () => this.api.setShowcase(this.portfolioId(), [...this.showcase()])); }

  // --- feedback policy ---
  setPolicy(key: keyof FeedbackPolicy): void { this.policy.update(p => ({ ...p, [key]: !p[key] })); }
  async savePolicy(): Promise<void> { await this.act('policy', () => this.api.setFeedbackPolicy(this.portfolioId(), this.policy())); }

  // --- language ---
  async saveLocale(): Promise<void> { await this.act('locale', () => this.api.setLocale(this.portfolioId(), this.locale())); }
  setTr(key: 'headline' | 'bio' | 'availabilityNote', value: string): void { this.tr.update(t => ({ ...t, [key]: value })); }
  setTrSection(key: string, value: string): void { this.tr.update(t => ({ ...t, sectionTitles: { ...t.sectionTitles, [key]: value } })); }
  async saveTranslation(): Promise<void> {
    const t = this.tr();
    const sectionTitles: Record<string, string> = {};
    for (const [k, v] of Object.entries(t.sectionTitles)) if (v.trim()) sectionTitles[k] = v;
    await this.act('translation', () => this.api.setProfileTranslation(this.portfolioId(), this.other(), {
      headline: t.headline || null, bio: t.bio || null, availabilityNote: t.availabilityNote || null, sectionTitles
    }), `Saved the ${this.languageName(this.other())} profile.`);
  }
  async removeTranslation(): Promise<void> {
    await this.act('translation', () => this.api.deleteProfileTranslation(this.portfolioId(), this.other()), `Removed the ${this.languageName(this.other())} profile.`);
  }

  // --- contact ---
  setContact(key: 'email' | 'phone' | 'bookingUrl', value: string): void { this.contact.update(c => ({ ...c, [key]: value })); }
  setSocial(i: number, key: keyof SocialLink, value: string | null): void {
    this.contact.update(c => ({ ...c, socials: c.socials.map((s, j) => (j === i ? { ...s, [key]: value } : s)) }));
  }
  addSocial(): void { this.contact.update(c => ({ ...c, socials: [...c.socials, { kind: 'Website', label: null, url: '' }] })); }
  removeSocial(i: number): void { this.contact.update(c => ({ ...c, socials: c.socials.filter((_, j) => j !== i) })); }
  async saveContact(): Promise<void> {
    const c = this.contact();
    await this.act('contact', () => this.api.setContact(this.portfolioId(), { email: c.email, phone: c.phone || null, bookingUrl: c.bookingUrl || null, socials: c.socials }));
  }

  // --- slug ---
  async saveSlug(): Promise<void> {
    const slug = this.slug().trim();
    if (!confirm(`Move the portfolio from /${this.currentSlug()} to /${slug}? The old address goes on redirecting.`)) return;
    await this.act('slug', () => this.api.changeSlug(this.portfolioId(), slug), `Changed. The site is at /${slug}; /${this.currentSlug()} redirects there.`, () => {
      const p = this.session.portfolio();
      if (p) this.session.portfolio.set({ ...p, slug });
    });
  }

  // --- seo ---
  setSeo(key: 'metaTitle' | 'metaDescription' | 'ogImageId', value: string): void { this.seo.update(s => ({ ...s, [key]: value })); }
  async saveSeo(): Promise<void> {
    const s = this.seo();
    await this.act('seo', () => this.api.setSeo(this.portfolioId(), { metaTitle: s.metaTitle || null, metaDescription: s.metaDescription || null, ogImageId: s.ogImageId || null }));
  }

  // --- site ---
  setSite(key: keyof SiteSettings, value: string | boolean): void { this.site.update(s => ({ ...s, [key]: value })); }
  async saveSite(): Promise<void> {
    const s = this.site();
    await this.act('site', () => this.api.updateSite(this.portfolioId(), {
      siteName: s.siteName, defaultMetaTitle: s.defaultMetaTitle || null, defaultMetaDescription: s.defaultMetaDescription || null,
      defaultOgImageId: s.defaultOgImageId || null, faviconId: s.faviconId || null, robots: s.robots || null,
      indexingEnabled: s.indexingEnabled, canonicalHost: s.canonicalHost || null, timeZone: s.timeZone || null
    }));
  }

  languageName(code: string): string { return code === 'ka' ? 'Georgian' : code === 'en' ? 'English' : code; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  private portfolioId(): string { return this.session.portfolio()?.id ?? ''; }

  private async act(key: string, call: () => Observable<unknown>, done = 'Saved.', then?: () => void): Promise<void> {
    this.busy.set(key);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try {
      await firstValueFrom(call());
      then?.();
      this.reload();
      this.notes.update(n => ({ ...n, [key]: done }));
    } catch (e) {
      this.notes.update(n => ({ ...n, [key]: reason(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
