import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { AdminApi, PortfolioAdmin } from '../admin-api';
import { AdminSession } from '../admin-session';
import { MediaPicker } from '../shared/media-picker';
import { LIMITS, SiteApi, normaliseSlug, problemText } from './site-api';
import { AdminEnums } from '../shared/enums';

type Note = { text: string; bad: boolean } | null;

const HOSTNAME = /^[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*(?::\d{1,5})?$/;

/**
 * The site as one thing: whether it is on the web, what it is called, what a search engine and
 * a shared link are told, and the address it lives at.
 *
 * Four panels because the API keeps four things. Publication is the portfolio's own state; the
 * site settings are a separate row that answers with defaults until first saved; the SEO is the
 * snippet Home carries, distinct from the site-wide default every other page falls back to; and
 * the slug is the portfolio's address, whose change has consequences the panel spells out before
 * it is made, because what happens differs between a published site and a draft. Each panel
 * saves on its own and reports beside itself. Taking the site down asks twice.
 */
@Component({
  selector: 'folio-admin-site-settings',
  imports: [ReactiveFormsModule, DatePipe, MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Site &amp; SEO</h1>
          <p class="screen__lead">Whether the site is public, what it is called, what search engines are told, and its address.</p>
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
            <span class="state" [class.state--published]="published()">{{ admin()!.state }}</span>
            @if (admin()!.publishedAt; as at) { &nbsp;since {{ at | date: 'd MMM yyyy, HH:mm' }} }
          </p>
          @if (published()) {
            <p class="field__help">Taking the site down makes every public address answer not found until it is published again.</p>
            @if (confirmUnpublish()) {
              <div class="actions">
                <button class="button button--danger" type="button" (click)="unpublish()" [disabled]="busy() === 'pub'">Yes, take the site down</button>
                <button class="button button--quiet" type="button" (click)="confirmUnpublish.set(false)">Keep it up</button>
              </div>
            } @else {
              <div class="actions"><button class="button button--quiet" type="button" (click)="confirmUnpublish.set(true)">Unpublish</button></div>
            }
          } @else {
            <p class="field__help">Publishing needs a headline on the profile and at least one visible section.</p>
            <div class="actions"><button class="button" type="button" (click)="publish()" [disabled]="busy() === 'pub'">Publish the site</button></div>
          }
          @if (notes()['pub']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>

        <!-- Site settings ----------------------------------------------------------------- -->
        <form class="panel" [formGroup]="site" (ngSubmit)="saveSite()" novalidate aria-labelledby="site-title">
          <h2 class="panel__title" id="site-title">The site</h2>
          <label class="field"><span class="field__label">Site name <em>{{ site.controls.siteName.value.length }}/{{ L.siteName }}</em></span>
            <input class="input" formControlName="siteName" required [maxlength]="L.siteName" /></label>
          <label class="field"><span class="field__label">Default meta title <em>used by a page that states none · {{ site.controls.defaultMetaTitle.value.length }}/{{ L.metaTitle }}</em></span>
            <input class="input" formControlName="defaultMetaTitle" [maxlength]="L.metaTitle" /></label>
          <label class="field"><span class="field__label">Default meta description <em>{{ site.controls.defaultMetaDescription.value.length }}/{{ L.metaDescription }}</em></span>
            <textarea class="input input--area" rows="3" formControlName="defaultMetaDescription" [maxlength]="L.metaDescription"></textarea></label>
          <div class="row row--2">
            <div class="field">
              <span class="field__label">Default social image <em>when a page has none of its own</em></span>
              <folio-media-picker [value]="defaultOgImageId()" label="Default social image" (picked)="defaultOgImageId.set($event?.id ?? null)" />
            </div>
            <div class="field">
              <span class="field__label">Favicon</span>
              <folio-media-picker [value]="faviconId()" label="Favicon" (picked)="faviconId.set($event?.id ?? null)" />
            </div>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Robots policy</span>
              <select class="input" formControlName="robots">
                @for (r of robotsPolicies; track r) { <option [value]="r">{{ r }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Canonical host <em>a hostname, no scheme or path</em></span>
              <input class="input input--mono" formControlName="canonicalHost" placeholder="example.com" /></label>
          </div>
          @if (site.controls.canonicalHost.invalid) { <p class="note note--bad">A hostname is dotted labels of letters, digits and hyphens, optionally with a port.</p> }
          <label class="check"><input type="checkbox" formControlName="indexingEnabled" /> Let search engines index the site</label>
          <p class="field__help">Off is a kill switch: nothing is indexed, whatever the robots policy says.</p>
          <label class="check"><input type="checkbox" formControlName="assistantEnabled" /> Offer visitors the assistant <em>"Ask about my work"</em></label>
          <p class="field__help">Off removes the launcher from every page and refuses new conversations; the ones already open can still be read.</p>
          <label class="field"><span class="field__label">Time zone <em>an IANA zone; the site's dates are yours</em></span>
            <input class="input" formControlName="timeZone" list="site-zones" required [maxlength]="L.timeZone" /></label>
          <datalist id="site-zones">@for (z of zones; track z) { <option [value]="z"></option> }</datalist>
          <div class="actions"><button class="button" type="submit" [disabled]="site.invalid || busy() === 'site'">Save the site settings</button></div>
          @if (notes()['site']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </form>

        <!-- Portfolio SEO ----------------------------------------------------------------- -->
        <form class="panel" [formGroup]="seo" (ngSubmit)="saveSeo()" novalidate aria-labelledby="seo-title">
          <h2 class="panel__title" id="seo-title">Home in search and in shared links</h2>
          <label class="field"><span class="field__label">Meta title <em>{{ seo.controls.metaTitle.value.length }}/{{ L.metaTitle }}</em></span>
            <input class="input" formControlName="metaTitle" [maxlength]="L.metaTitle" /></label>
          <label class="field"><span class="field__label">Meta description <em>{{ seo.controls.metaDescription.value.length }}/{{ L.metaDescription }}</em></span>
            <textarea class="input input--area" rows="3" formControlName="metaDescription" [maxlength]="L.metaDescription"></textarea></label>
          <div class="field">
            <span class="field__label">Social image <em>none means the site default</em></span>
            <folio-media-picker [value]="ogImageId()" label="Social image for Home" (picked)="ogImageId.set($event?.id ?? null)" />
          </div>
          <div class="actions"><button class="button" type="submit" [disabled]="seo.invalid || busy() === 'seo'">Save the SEO</button></div>
          @if (notes()['seo']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </form>

        <!-- Slug -------------------------------------------------------------------------- -->
        <section class="panel" aria-labelledby="slug-title">
          <h2 class="panel__title" id="slug-title">Address</h2>
          <label class="field"><span class="field__label">Slug <em>now: {{ admin()!.content.slug }}</em></span>
            <input class="input input--mono" [value]="slug()" (input)="slug.set(asInput($event).value)" /></label>
          @if (slug() && normalised() !== slug()) { <p class="field__help">Stored as <code>{{ normalised() || '—' }}</code>.</p> }
          @if (slugError(); as e) { <p class="note note--bad">{{ e }}</p> }
          @if (slugChanged()) {
            @if (published()) {
              <p class="note">The site is published, so the old slug is kept as a permanent (301) redirect: a request for the portfolio
                under <code>{{ admin()!.content.slug }}</code> is sent to <code>{{ normalised() }}</code>, and the redirects left by renamed pieces
                move with it. Only the portfolio itself follows that redirect: its work list, pages, feedback and sitemap under the old slug
                answer not found. The public site has its slug set in its configuration, so it must be redeployed with the new one.</p>
            } @else {
              <p class="note">The site is a draft, so no redirect is kept: the old slug simply stops answering. The public site has its slug
                set in its configuration, so it must be redeployed with the new one.</p>
            }
          }
          <div class="actions"><button class="button" type="button" (click)="saveSlug()" [disabled]="!slugChanged() || !!slugError() || busy() === 'slug'">Change the address</button></div>
          @if (notes()['slug']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>
      }
    </div>
  `,
  styles: `
    code { font-family: var(--folio-font-mono); font-size: 0.95em; }
  `
})
export class SiteSettingsScreen {
  private readonly enums = inject(AdminEnums);
  /** The domain's robots policies, from `/public/enums`; the build's copy until it answers. */
  get robotsPolicies() { return this.enums.values('RobotsPolicy', ['Allow', 'Deny', 'Custom']); }
  private readonly adminApi = inject(AdminApi);
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly L = LIMITS;
  readonly zones = timeZones();

  readonly admin = signal<PortfolioAdmin | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<'pub' | 'site' | 'seo' | 'slug' | null>(null);
  readonly notes = signal<Record<string, Note>>({});
  readonly confirmUnpublish = signal(false);

  readonly site = this.fb.group({
    siteName: ['', [Validators.required, Validators.maxLength(LIMITS.siteName)]],
    defaultMetaTitle: ['', Validators.maxLength(LIMITS.metaTitle)],
    defaultMetaDescription: ['', Validators.maxLength(LIMITS.metaDescription)],
    robots: ['Allow'],
    indexingEnabled: [true],
    canonicalHost: ['', [Validators.maxLength(253), Validators.pattern(HOSTNAME)]],
    timeZone: ['UTC', [Validators.required, Validators.maxLength(LIMITS.timeZone)]],
    assistantEnabled: [true]
  });
  readonly defaultOgImageId = signal<string | null>(null);
  readonly faviconId = signal<string | null>(null);

  readonly seo = this.fb.group({
    metaTitle: ['', Validators.maxLength(LIMITS.metaTitle)],
    metaDescription: ['', Validators.maxLength(LIMITS.metaDescription)]
  });
  readonly ogImageId = signal<string | null>(null);

  readonly slug = signal('');
  readonly normalised = computed(() => normaliseSlug(this.slug()));
  readonly slugChanged = computed(() => !!this.admin() && this.normalised() !== this.admin()!.content.slug);
  readonly slugError = computed(() => {
    const s = this.normalised();
    if (!this.slugChanged()) return null;
    if (s.length < LIMITS.slugMin) return `A slug is at least ${LIMITS.slugMin} latin letters, digits or hyphens.`;
    if (s.length > LIMITS.slugMax) return `A slug is at most ${LIMITS.slugMax} characters.`;
    return null;
  });

  readonly published = computed(() => this.admin()?.state === 'Published');

  /** Tracked by id alone: this screen writes the session's summary back, and must not re-read on that. */
  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  reload(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const [admin, settings] = await Promise.all([
        firstValueFrom(this.adminApi.portfolio(id)),
        firstValueFrom(this.api.settings(id))
      ]);
      this.site.reset({
        siteName: settings.siteName,
        defaultMetaTitle: settings.defaultMetaTitle ?? '',
        defaultMetaDescription: settings.defaultMetaDescription ?? '',
        robots: settings.robots,
        indexingEnabled: settings.indexingEnabled,
        canonicalHost: settings.canonicalHost ?? '',
        timeZone: settings.timeZone,
        assistantEnabled: settings.assistantEnabled
      });
      this.defaultOgImageId.set(settings.defaultOgImageId ?? null);
      this.faviconId.set(settings.faviconId ?? null);
      this.applyAdmin(admin);
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  private applyAdmin(admin: PortfolioAdmin): void {
    this.admin.set(admin);
    const seo = admin.content.seo;
    this.seo.reset({ metaTitle: seo.metaTitle ?? '', metaDescription: seo.metaDescription ?? '' });
    this.ogImageId.set(seo.ogImageId ?? null);
    this.slug.set(admin.content.slug);
    // The session's summary is what the shell and other screens read; keep it in step.
    const summary = this.session.portfolio();
    if (summary) this.session.portfolio.set({ ...summary, slug: admin.content.slug, state: admin.state });
  }

  private async refreshAdmin(id: string): Promise<void> {
    this.applyAdmin(await firstValueFrom(this.adminApi.portfolio(id)));
  }

  async publish(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    await this.run('pub', async () => {
      await firstValueFrom(this.api.publish(id));
      await this.refreshAdmin(id);
      return 'The site is published.';
    });
  }

  async unpublish(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    await this.run('pub', async () => {
      await firstValueFrom(this.api.unpublish(id));
      this.confirmUnpublish.set(false);
      await this.refreshAdmin(id);
      return 'The site is taken down. It is a draft again.';
    });
  }

  async saveSite(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || this.site.invalid) return;
    const v = this.site.getRawValue();
    await this.run('site', async () => {
      await firstValueFrom(this.api.saveSettings(id, {
        siteName: v.siteName.trim(),
        defaultMetaTitle: v.defaultMetaTitle.trim() || null,
        defaultMetaDescription: v.defaultMetaDescription.trim() || null,
        defaultOgImageId: this.defaultOgImageId(),
        faviconId: this.faviconId(),
        robots: v.robots,
        indexingEnabled: v.indexingEnabled,
        canonicalHost: v.canonicalHost.trim() || null,
        timeZone: v.timeZone.trim(),
        assistantEnabled: v.assistantEnabled
      }));
      return 'The site settings are saved.';
    });
  }

  async saveSeo(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || this.seo.invalid) return;
    const v = this.seo.getRawValue();
    await this.run('seo', async () => {
      await firstValueFrom(this.api.saveSeo(id, {
        metaTitle: v.metaTitle.trim() || null,
        metaDescription: v.metaDescription.trim() || null,
        ogImageId: this.ogImageId()
      }));
      return 'The SEO is saved.';
    });
  }

  async saveSlug(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || !this.slugChanged() || this.slugError()) return;
    const next = this.normalised();
    await this.run('slug', async () => {
      await firstValueFrom(this.api.changeSlug(id, next));
      await this.refreshAdmin(id);
      return `The address is now ${next}.`;
    });
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(key: 'pub' | 'site' | 'seo' | 'slug', work: () => Promise<string>): Promise<void> {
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

/** The browser's own list of IANA zones, offered as suggestions; any zone may still be typed. */
function timeZones(): string[] {
  const intl = Intl as unknown as { supportedValuesOf?: (key: string) => string[] };
  try { return intl.supportedValuesOf?.('timeZone') ?? ['UTC']; } catch { return ['UTC']; }
}
