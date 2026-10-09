import { AdminConfirm } from '../shared/confirm';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { AdminCrumb } from '../shared/crumb';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map, startWith } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { BlockEditor } from '../shared/content/block-editor';
import { AdminEnums, languageName } from '../shared/enums';
import { MediaPicker } from '../shared/media-picker';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { normaliseSlug } from '../site/site-api';
import { Block, OwnerPage, PAGE_KINDS, PagesApi } from './pages-api';

type Note = { text: string; bad: boolean };
type Panel = 'head' | 'basics' | 'body' | 'create';

const SLUG = [Validators.required, Validators.minLength(3), Validators.maxLength(80), Validators.pattern(/^[a-z0-9-]+$/)];

/**
 * One standing page, edited - or, at `pages/new`, created. Creating asks only what the create
 * request takes (kind, title, address, where it is linked); the page goes to the end of the list,
 * and the list's Up and Down move it. Everything else needs an id.
 *
 * Two panels, saved separately because the API keeps them separately: the page's own fields with
 * its search title and description (one conditional PUT), and the body (the whole block list,
 * re-sent in order). Saving one re-reads the page and leaves the other panel's unsaved edits as
 * they are. A save that lost a race to a newer one is refused and offers to read the page again,
 * the owner's edit kept in the form. Leaving with anything unsent asks first.
 */
@Component({
  selector: 'folio-admin-page-editor',
  imports: [ReactiveFormsModule, RouterLink, BlockEditor, MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ isNew() ? 'New page' : (page()?.title || 'Page') }}</h1>
          @if (page(); as p) {
            <p class="screen__lead">
              <span class="state" [class.state--published]="p.state === 'Published'">{{ p.state }}</span>
              {{ kindName(p.kind) }} · /{{ p.slug }}
            </p>
          }
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/pages">All pages</a>
          @if (page(); as p) {
            @if (p.state === 'Published') {
              <button class="button button--quiet" type="button" (click)="unpublish()" [disabled]="busy()">Take down</button>
            } @else {
              <button class="button" type="button" (click)="publish()" [disabled]="busy()">Publish</button>
            }
            <button class="button button--danger" type="button" (click)="askRemove()" [disabled]="busy()">Delete</button>
          }
        </div>
      </header>
      @if (notes()['head']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      @if (stale()) {
        <div class="actions"><button class="button button--quiet" type="button" (click)="reread()" [disabled]="busy()">Read it again</button>
          <span class="note">Somebody saved this page after you opened it. Your edit is still in the form; read again, then save it once more.</span></div>
      }

      @if (isNew()) {
        <form class="panel" [formGroup]="create" (ngSubmit)="createPage()" novalidate>
          <h2 class="panel__title">The page</h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Kind <em>fixed once created</em></span>
              <select class="input" formControlName="kind">
                @for (k of kinds; track k.value) { <option [value]="k.value" [selected]="k.value === create.controls.kind.value">{{ k.name }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Title <em>up to 120 characters</em></span>
              <input class="input" formControlName="title" maxlength="120" required (input)="followTitle()" /></label>
          </div>
          <label class="field"><span class="field__label">Address <em>/{{ create.controls.slug.value || '…' }}; lower-case letters, digits, hyphens</em></span>
            <input class="input input--mono" formControlName="slug" maxlength="80" required (input)="slugTouched = true" spellcheck="false" /></label>
          <div class="actions">
            <label class="check"><input type="checkbox" formControlName="showInHeader" /> Link it in the header</label>
            <label class="check"><input type="checkbox" formControlName="showInFooter" /> Link it in the footer</label>
          </div>
          @if (notes()['create']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions"><button class="button" type="submit" [disabled]="create.invalid || busy()">Create the page</button></div>
        </form>
      } @else if (page(); as p) {
        <form class="panel" [formGroup]="basics" (ngSubmit)="saveBasics()" novalidate>
          <h2 class="panel__title">The page</h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Title <em>up to 120 characters</em></span>
              <input class="input" formControlName="title" maxlength="120" required /></label>
            <label class="field"><span class="field__label">Address <em>lower-case letters, digits, hyphens; 3 to 80</em></span>
              <input class="input input--mono" formControlName="slug" maxlength="80" required spellcheck="false" /></label>
          </div>
          <div class="field"><span class="field__label">Linked from</span>
            <div class="actions">
              <label class="check"><input type="checkbox" formControlName="showInHeader" /> The header</label>
              <label class="check"><input type="checkbox" formControlName="showInFooter" /> The footer</label>
            </div>
          </div>
          <label class="field"><span class="field__label">Search title <em>{{ basics.controls.metaTitle.value.length }} of 70; empty uses the page title</em></span>
            <input class="input" formControlName="metaTitle" maxlength="70" /></label>
          <label class="field"><span class="field__label">Search description <em>{{ basics.controls.metaDescription.value.length }} of 160</em></span>
            <textarea class="input input--area" rows="2" formControlName="metaDescription" maxlength="160"></textarea></label>
          <div class="field"><span class="field__label">Social image <em>the picture a shared link shows; none uses the site default</em></span>
            <folio-media-picker [value]="ogImage()" label="Social image for this page" (picked)="ogImage.set($event?.id ?? null)" /></div>
          @if (notes()['basics']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="submit" [disabled]="basics.invalid || busy() || !basicsDirty()">Save</button>
            @if (basicsDirty()) { <span class="note">Unsaved changes.</span> }
          </div>
        </form>

        <section class="panel">
          <h2 class="panel__title">Content <em class="note">in this order</em></h2>
          <folio-block-editor [(blocks)]="blocks" [stored]="p.blocks" [disabled]="busy()" emptyText="No content yet. A page cannot be published without at least one block." />
          @if (notes()['body']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions">
            <button class="button" type="button" (click)="saveBlocks()" [disabled]="busy() || !blocksDirty()">Save the content</button>
            @if (blocksDirty()) { <span class="note">Unsaved changes to the content.</span> }
          </div>
        </section>

        <section class="panel">
          <h2 class="panel__title">Translations</h2>
          <p class="note">{{ translated().length ? 'Translated into ' + translated().join(', ') + '.' : 'Not translated. Where a translation is missing, visitors read the original.' }}</p>
          <div class="actions"><a class="button button--quiet" routerLink="/admin/translations" [queryParams]="{ page: p.id }">Translate this page</a></div>
        </section>
      } @else if (missing()) {
        <p class="empty">There is no page at this address. It may have been deleted.</p>
      } @else if (loadProblem(); as e) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ e }}</p>
          <button class="button button--quiet" type="button" (click)="reload()">Try again</button>
        </div>
      } @else {
        <p class="empty" role="status">Reading the page…</p>
      }
    </div>
  `
})
export class PageEditor {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly enums = inject(AdminEnums);
  private readonly api = inject(PagesApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly isNew = computed(() => this.id() === 'new');

  /** The domain's page kinds, named for the screen. */
  get kinds() {
    return this.enums.values('PageKind', PAGE_KINDS.map(k => k.value))
      .map(value => ({ value, name: PAGE_KINDS.find(k => k.value === value)?.name ?? value }));
  }
  readonly page = signal<OwnerPage | null>(null);
  readonly blocks = signal<Block[]>([]);
  readonly missing = signal(false);
  readonly loadProblem = signal<string | null>(null);
  readonly busy = signal(false);
  readonly stale = signal(false);
  readonly notes = signal<Partial<Record<Panel, Note>>>({});
  /** The page's social image, kept apart from the form because the picker is not a form control. */
  readonly ogImage = signal<string | null>(null);
  /** The owner typed an address of their own; the title stops writing it. */
  slugTouched = false;

  readonly create = this.fb.group({
    kind: ['Custom'],
    title: ['', [Validators.required, Validators.maxLength(120)]],
    slug: ['', SLUG],
    showInHeader: [false],
    showInFooter: [true]
  });

  readonly basics = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(120)]],
    slug: ['', SLUG],
    showInHeader: [false],
    showInFooter: [true],
    metaTitle: ['', Validators.maxLength(70)],
    metaDescription: ['', Validators.maxLength(160)]
  });
  private readonly basicsValue = toSignal(this.basics.valueChanges.pipe(startWith(null), map(() => this.basics.getRawValue())), { requireSync: true });
  private readonly createValue = toSignal(this.create.valueChanges.pipe(startWith(null), map(() => this.create.getRawValue())), { requireSync: true });

  readonly translated = computed(() => (this.page()?.translations ?? []).map(languageName));
  readonly blocksDirty = computed(() => !!this.page() && JSON.stringify(this.blocks()) !== JSON.stringify(this.page()?.blocks ?? []));
  readonly basicsDirty = computed(() => {
    const p = this.page();
    if (!p) return false;
    const v = this.basicsValue();
    return v.title !== p.title || v.slug !== p.slug || v.showInHeader !== p.showInHeader || v.showInFooter !== p.showInFooter
      || v.metaTitle !== (p.seo.metaTitle ?? '') || v.metaDescription !== (p.seo.metaDescription ?? '') || this.ogImage() !== (p.seo.ogImageId ?? null);
  });

  private done = false;
  private readonly guard = unsavedGuard(() => !this.done && (this.isNew() ? !!this.createValue().title.trim() : this.basicsDirty() || this.blocksDirty()),
    'your unsaved changes to this page');
  askLeave() { return this.guard.ask(); }

  /** The version the page was read at; a save names it, so a newer save elsewhere is not overwritten. */
  private etag: string | null = null;

  /** The top bar names this item, not the route's generic title. */
  private readonly crumbs = inject(AdminCrumb);

  constructor() {
    effect(() => this.crumbs.set(this.isNew() ? null : this.page()?.title));
    effect(() => {
      const id = this.id();
      const portfolio = this.session.portfolio()?.id;
      if (!id || !portfolio) return;
      untracked(() => {
        if (id === 'new') { this.page.set(null); this.create.reset(); this.slugTouched = false; return; }
        void this.load(id);
      });
    });
  }

  /** Reads the page; what `keep` names keeps its unsaved edits on screen. */
  private async load(id: string, keep: { basics?: boolean; blocks?: boolean } = {}): Promise<void> {
    this.loadProblem.set(null);
    try {
      let p: OwnerPage | null = null;
      try {
        const read = await firstValueFrom(this.api.page(id));
        p = read.value;
        this.etag = read.etag;
      } catch (e) {
        if ((e as ApiProblem).code !== 'page.not_found' && (e as ApiProblem).status !== 404) throw e;
      }
      const keepBasics = keep.basics && this.basicsDirty();
      const keepBlocks = keep.blocks && this.blocksDirty();
      this.missing.set(!p);
      this.page.set(p);
      if (!p) return;
      if (!keepBlocks) this.blocks.set(p.blocks.map(b => ({ ...b })));
      if (!keepBasics) {
        this.basics.reset({
          title: p.title, slug: p.slug, showInHeader: p.showInHeader, showInFooter: p.showInFooter,
          metaTitle: p.seo.metaTitle ?? '', metaDescription: p.seo.metaDescription ?? ''
        });
        this.ogImage.set(p.seo.ogImageId ?? null);
      }
    } catch (e) {
      if (this.page()) this.say('head', e);
      else this.loadProblem.set(`The page could not be read: ${text(e)}`);
    }
  }

  reload(): void {
    const id = this.id();
    if (id && id !== 'new') void this.load(id);
  }

  /** A new page's address follows its title until the owner writes one of their own. */
  followTitle(): void {
    if (this.slugTouched) return;
    this.create.controls.slug.setValue(normaliseSlug(this.create.controls.title.value).slice(0, 80));
  }

  async createPage(): Promise<void> {
    const portfolio = this.session.portfolio()?.id;
    if (!portfolio || this.create.invalid) return;
    const v = this.create.getRawValue();
    await this.run('create', async () => {
      // A new page goes to the end of the list; the list's Up and Down move it.
      const existing = await firstValueFrom(this.api.pages(portfolio));
      const order = existing.reduce((m, p) => Math.max(m, p.order + 1), 0);
      const id = await firstValueFrom(this.api.createPage(portfolio, { ...v, order }));
      this.done = true;
      await this.router.navigate(['/admin/pages', id]);
      this.done = false;
    });
  }

  async saveBasics(): Promise<void> {
    const p = this.page();
    if (!p || this.basics.invalid) return;
    const v = this.basics.getRawValue();
    this.stale.set(false);
    await this.run('basics', async () => {
      try {
        await firstValueFrom(this.api.updatePage(p.id, {
          title: v.title, slug: v.slug, order: p.order, showInHeader: v.showInHeader, showInFooter: v.showInFooter,
          metaTitle: v.metaTitle || null, metaDescription: v.metaDescription || null,
          ogImageId: this.ogImage()
        }, this.etag));
      } catch (e) {
        if ((e as ApiProblem).status === 412 || (e as ApiProblem).code === 'concurrency.version_mismatch') this.stale.set(true);
        throw e;
      }
      await this.load(p.id, { blocks: true });
      this.ok('basics', 'Saved.');
    });
  }

  /** After a lost race: the newer page, with the owner's unsaved fields left in the form. */
  async reread(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.load(p.id, { basics: true, blocks: true });
    this.stale.set(false);
    this.notes.set({});
  }

  async saveBlocks(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run('body', async () => {
      const n = await firstValueFrom(this.api.replacePageBlocks(p.id, this.blocks()));
      await this.load(p.id, { basics: true });
      this.ok('body', `Saved, ${count(n, 'block')}.`);
    });
  }

  async publish(): Promise<void> {
    const p = this.page();
    if (p) await this.run('head', async () => { await firstValueFrom(this.api.publishPage(p.id)); await this.load(p.id, { basics: true, blocks: true }); this.ok('head', 'Published. It is on the site now.'); });
  }

  async unpublish(): Promise<void> {
    const p = this.page();
    if (p) await this.run('head', async () => { await firstValueFrom(this.api.unpublishPage(p.id)); await this.load(p.id, { basics: true, blocks: true }); this.ok('head', 'Taken down. It is a draft again.'); });
  }

  async askRemove(): Promise<void> {
    const p = this.page();
    const yes = await this.dialog.ask({
      title: `Delete “${p?.title}”?`,
      text: `The page and its translations go for good, and /${p?.slug} answers “not found”. Taking it down instead keeps it to put back.`,
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove();
  }

  async remove(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run('head', async () => {
      await firstValueFrom(this.api.deletePage(p.id));
      this.done = true;
      await this.router.navigate(['/admin/pages']);
    });
  }

  kindName(kind: string): string { return PAGE_KINDS.find(k => k.value === kind)?.name ?? kind; }

  private async run(panel: Panel, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.notes.set({});
    try { await work(); } catch (e) { this.say(panel, e); } finally { this.busy.set(false); }
  }

  private ok(panel: Panel, t: string): void { this.notes.update(n => ({ ...n, [panel]: { text: t, bad: false } })); }
  private say(panel: Panel, e: unknown): void { this.notes.update(n => ({ ...n, [panel]: { text: text(e), bad: true } })); }
}

function text(e: unknown): string {
  const p = (e ?? {}) as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}
