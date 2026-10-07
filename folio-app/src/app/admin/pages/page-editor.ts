import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { MediaPicker } from '../shared/media-picker';
import { BlockEditor } from './block-editor';
import { Block, OwnerPage, PAGE_KINDS, PagesApi } from './pages-api';
import { AdminEnums } from '../shared/enums';

type Note = { text: string; bad: boolean };
type Panel = 'head' | 'basics' | 'body' | 'create';

const SLUG = [Validators.required, Validators.minLength(3), Validators.maxLength(80), Validators.pattern(/^[a-z0-9-]+$/)];

/**
 * One standing page, edited - or, at `pages/new`, created. Creating asks only what the create
 * request takes (kind, title, address, order, where it is linked); everything else needs an id.
 *
 * Two panels, saved separately because the API keeps them separately: the page's own fields
 * with its search-engine title and description (one PUT), and the body (the whole block list,
 * re-sent in order). Publishing is refused while the body is empty, and the refusal is shown
 * under the button that caused it.
 *
 * The page is read from the portfolio export, because no owner route reads one page; after any
 * save the export is read again so what is shown is what the API holds.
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
              {{ kindName(p.kind) }} · address {{ p.slug }}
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
            @if (confirmDelete()) {
              <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Yes, delete this page</button>
              <button class="button button--quiet" type="button" (click)="confirmDelete.set(false)">Keep</button>
            } @else {
              <button class="button button--danger" type="button" (click)="confirmDelete.set(true)" [disabled]="busy()">Delete</button>
            }
          }
        </div>
      </header>
      @if (notes()['head']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @if (isNew()) {
        <form class="panel" [formGroup]="create" (ngSubmit)="createPage()" novalidate>
          <h2 class="panel__title">The page</h2>
          <div class="row row--2">
            <label class="field"><span class="field__label">Kind <em>fixed once created</em></span>
              <select class="input" formControlName="kind">
                @for (k of kinds; track k.value) { <option [value]="k.value">{{ k.name }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Title <em>up to 120 characters</em></span>
              <input class="input" formControlName="title" maxlength="120" required /></label>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Address <em>lower-case letters, digits, hyphens; 3 to 80</em></span>
              <input class="input" formControlName="slug" maxlength="80" required /></label>
            <label class="field"><span class="field__label">Order <em>lower comes first</em></span>
              <input class="input" type="number" min="0" formControlName="order" /></label>
          </div>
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
              <input class="input" formControlName="slug" maxlength="80" required /></label>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Order <em>lower comes first</em></span>
              <input class="input" type="number" min="0" formControlName="order" /></label>
            <div class="field"><span class="field__label">Linked from</span>
              <div class="actions">
                <label class="check"><input type="checkbox" formControlName="showInHeader" /> Header</label>
                <label class="check"><input type="checkbox" formControlName="showInFooter" /> Footer</label>
              </div>
            </div>
          </div>
          <label class="field"><span class="field__label">Search title <em>{{ basics.controls.metaTitle.value.length }} of 70; empty uses the page title</em></span>
            <input class="input" formControlName="metaTitle" maxlength="70" /></label>
          <label class="field"><span class="field__label">Search description <em>{{ basics.controls.metaDescription.value.length }} of 160</em></span>
            <textarea class="input input--area" rows="2" formControlName="metaDescription" maxlength="160"></textarea></label>
          <div class="field"><span class="field__label">Social image <em>the picture a shared link shows; none uses the site default</em></span>
            <folio-media-picker [value]="ogImage()" label="Social image for this page" (picked)="ogImage.set($event?.id ?? null)" /></div>
          @if (notes()['basics']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions"><button class="button" type="submit" [disabled]="basics.invalid || busy()">Save</button></div>
        </form>

        <section class="panel">
          <h2 class="panel__title">Content <em class="note">in this order</em></h2>
          <folio-block-editor [(blocks)]="blocks" [disabled]="busy()" emptyText="No content yet. A page cannot be published without at least one block." />
          @if (notes()['body']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <div class="actions"><button class="button" type="button" (click)="saveBlocks()" [disabled]="busy()">Save the content</button></div>
        </section>
      } @else if (missing()) {
        <p class="empty">There is no page with this id in the portfolio. It may have been deleted.</p>
      } @else if (!notes()['head']) {
        <p class="empty">Loading…</p>
      }
    </div>
  `
})
export class PageEditor {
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
  readonly busy = signal(false);
  readonly confirmDelete = signal(false);
  readonly notes = signal<Partial<Record<Panel, Note>>>({});

  readonly create = this.fb.group({
    kind: ['Custom'],
    title: ['', [Validators.required, Validators.maxLength(120)]],
    slug: ['', SLUG],
    order: [0, [Validators.required, Validators.min(0)]],
    showInHeader: [false],
    showInFooter: [true]
  });

  readonly basics = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(120)]],
    slug: ['', SLUG],
    order: [0, [Validators.required, Validators.min(0)]],
    showInHeader: [false],
    showInFooter: [true],
    metaTitle: ['', Validators.maxLength(70)],
    metaDescription: ['', Validators.maxLength(160)]
  });

  constructor() {
    effect(() => {
      const id = this.id();
      const portfolio = this.session.portfolio()?.id;
      if (!id || !portfolio) return;
      if (id === 'new') { this.page.set(null); this.create.reset(); return; }
      void this.load(portfolio, id);
    });
  }

  /** The version the page was read at; a save names it, so a newer save elsewhere is not overwritten. */
  private etag: string | null = null;

  private async load(_portfolioId: string, id: string): Promise<void> {
    try {
      let p: OwnerPage | null = null;
      try {
        const read = await firstValueFrom(this.api.page(id));
        p = read.value;
        this.etag = read.etag;
      } catch (e) {
        if ((e as ApiProblem).code !== 'page.not_found') throw e;
      }
      this.missing.set(!p);
      this.page.set(p);
      if (!p) return;
      this.blocks.set(p.blocks.map(b => ({ ...b })));
      this.basics.reset({
        title: p.title, slug: p.slug, order: p.order, showInHeader: p.showInHeader, showInFooter: p.showInFooter,
        metaTitle: p.seo.metaTitle ?? '', metaDescription: p.seo.metaDescription ?? ''
      });
      this.ogImage.set(p.seo.ogImageId ?? null);
    } catch (e) {
      this.say('head', e);
    }
  }

  async createPage(): Promise<void> {
    const portfolio = this.session.portfolio()?.id;
    if (!portfolio || this.create.invalid) return;
    const v = this.create.getRawValue();
    await this.run('create', async () => {
      const id = await firstValueFrom(this.api.createPage(portfolio, { ...v, order: Number(v.order) }));
      await this.router.navigate(['/admin/pages', id]);
    });
  }

  /** The page's social image, kept apart from the form because the picker is not a form control. */
  readonly ogImage = signal<string | null>(null);

  async saveBasics(): Promise<void> {
    const p = this.page();
    if (!p || this.basics.invalid) return;
    const v = this.basics.getRawValue();
    await this.run('basics', async () => {
      await firstValueFrom(this.api.updatePage(p.id, {
        title: v.title, slug: v.slug, order: Number(v.order), showInHeader: v.showInHeader, showInFooter: v.showInFooter,
        metaTitle: v.metaTitle || null, metaDescription: v.metaDescription || null,
        ogImageId: this.ogImage()
      }, this.etag));
      await this.reload();
      this.ok('basics', 'Saved.');
    });
  }

  async saveBlocks(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run('body', async () => {
      const count = await firstValueFrom(this.api.replacePageBlocks(p.id, this.blocks()));
      await this.reload();
      this.ok('body', `Saved, ${count} blocks.`);
    });
  }

  async publish(): Promise<void> {
    const p = this.page();
    if (p) await this.run('head', async () => { await firstValueFrom(this.api.publishPage(p.id)); await this.reload(); this.ok('head', 'Published.'); });
  }

  async unpublish(): Promise<void> {
    const p = this.page();
    if (p) await this.run('head', async () => { await firstValueFrom(this.api.unpublishPage(p.id)); await this.reload(); this.ok('head', 'Taken down.'); });
  }

  async remove(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run('head', async () => {
      await firstValueFrom(this.api.deletePage(p.id));
      await this.router.navigate(['/admin/pages']);
    });
  }

  kindName(kind: string): string { return PAGE_KINDS.find(k => k.value === kind)?.name ?? kind; }

  private async reload(): Promise<void> {
    const portfolio = this.session.portfolio()?.id;
    const id = this.id();
    if (portfolio && id && id !== 'new') await this.load(portfolio, id);
  }

  private async run(panel: Panel, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.notes.set({});
    try { await work(); } catch (e) { this.say(panel, e); } finally { this.busy.set(false); this.confirmDelete.set(false); }
  }

  private ok(panel: Panel, text: string): void { this.notes.update(n => ({ ...n, [panel]: { text, bad: false } })); }
  private say(panel: Panel, e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.notes.update(n => ({ ...n, [panel]: { text: p.detail || p.title || 'That did not go through.', bad: true } }));
  }
}
