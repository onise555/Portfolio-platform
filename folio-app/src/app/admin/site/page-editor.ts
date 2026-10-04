import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { SiteBlockEditor } from './block-editor';
import { Block, LANGUAGES, MediaAsset, OwnerPage, SiteApi, reason } from './site-api';

/**
 * One of the owner's pages, edited. Three panels saved separately, because the API keeps them
 * separately: the page (title, address, kind, where it is shown, order, its meta), the blocks
 * (the whole list re-sent in order, like a piece of work), and a translation - the title and
 * blocks in the other language, which the API stores whole and replaces whole. A new page is
 * made from its facts first; the rest needs an id.
 *
 * The page is read from the export, the one owner read that shows a draft. A translation cannot
 * be read back by the owner at all, so the panel starts from what the public side answers in
 * that language when the page is published, and empty otherwise.
 */
@Component({
  selector: 'folio-site-page-editor',
  imports: [ReactiveFormsModule, RouterLink, SiteBlockEditor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ page()?.title || 'New page' }}</h1>
          @if (page(); as p) {
            <p class="screen__lead">
              <span class="state" [class.state--published]="p.state === 'Published'">{{ p.state }}</span>
              · <a [href]="'/' + p.slug" target="_blank" rel="noopener">/{{ p.slug }}</a>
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
            <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Delete</button>
          }
        </div>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      @if (missing()) { <p class="note note--bad">There is no page with this id. It may have been deleted; the list has what is left.</p> }

      <form class="panel" [formGroup]="facts" (ngSubmit)="saveFacts()" novalidate>
        <h2 class="panel__title">The page</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Title</span><input class="input" formControlName="title" required maxlength="120" /></label>
          <label class="field"><span class="field__label">Address <em>/…</em></span><input class="input" formControlName="slug" pattern="[a-z0-9-]+" required /></label>
        </div>
        <div class="row row--2">
          <label class="field"><span class="field__label">Kind <em>what the page is for; fixed once made</em></span>
            <select class="input" formControlName="kind">
              <option value="Now">Now</option>
              <option value="Uses">Uses</option>
              <option value="Privacy">Privacy</option>
              <option value="Imprint">Imprint</option>
              <option value="Custom">Custom</option>
            </select></label>
          <label class="field"><span class="field__label">Order <em>among the pages, lowest first</em></span><input class="input" type="number" min="0" formControlName="order" /></label>
        </div>
        <div class="actions">
          <label class="check"><input type="checkbox" formControlName="showInHeader" /> Shown in the header</label>
          <label class="check"><input type="checkbox" formControlName="showInFooter" /> Shown in the footer</label>
        </div>
        @if (page()) {
          <div class="row row--2">
            <label class="field"><span class="field__label">Meta title <em>the browser tab and the search result; empty uses the title</em></span><input class="input" formControlName="metaTitle" /></label>
            <label class="field"><span class="field__label">Meta description</span><input class="input" formControlName="metaDescription" /></label>
          </div>
        }
        <div class="actions">
          <button class="button" type="submit" [disabled]="facts.invalid || busy()">{{ page() ? 'Save' : 'Create the page' }}</button>
        </div>
      </form>

      @if (page(); as p) {
        <section class="panel">
          <h2 class="panel__title">Content</h2>
          <folio-site-blocks [(blocks)]="blocks" [library]="library()" />
          <div class="actions">
            <button class="button" type="button" (click)="saveBlocks()" [disabled]="busy()">Save the content</button>
          </div>
        </section>

        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">In {{ languageName(other()) }}</h2>
            <p class="note">The site's own language is {{ languageName(locale()) }}. A translation is the whole page again: its title and its blocks, replaced together.</p>
          </div>
          @if (translationNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          <label class="field"><span class="field__label">Title</span><input class="input" [value]="tTitle()" (input)="tTitle.set(asInput($event).value)" maxlength="120" /></label>
          <folio-site-blocks [(blocks)]="tBlocks" [library]="library()" />
          <div class="actions">
            <button class="button" type="button" (click)="saveTranslation()" [disabled]="!tTitle() || busy()">Save the {{ languageName(other()) }} page</button>
            <button class="button button--danger" type="button" (click)="removeTranslation()" [disabled]="busy()">Remove the {{ languageName(other()) }} page</button>
          </div>
        </section>
      }
    </div>
  `
})
export class PageEditor {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });

  readonly page = signal<OwnerPage | null>(null);
  readonly missing = signal(false);
  readonly locale = signal('en');
  readonly other = computed(() => LANGUAGES.find(l => l !== this.locale()) ?? 'ka');
  readonly blocks = signal<Block[]>([]);
  readonly library = signal<MediaAsset[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly translationNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly tTitle = signal('');
  readonly tBlocks = signal<Block[]>([]);

  readonly facts = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(120)]],
    slug: ['', [Validators.required, Validators.pattern(/^[a-z0-9-]+$/)]],
    kind: ['Custom'],
    order: [0, Validators.min(0)],
    showInHeader: [false],
    showInFooter: [true],
    metaTitle: [''],
    metaDescription: ['']
  });

  constructor() {
    effect(() => {
      const id = this.id();
      const portfolio = this.session.portfolio();
      if (!portfolio) return;
      if (id) void this.load(portfolio.id, id);
      else { this.page.set(null); this.blocks.set([]); this.facts.reset(); this.facts.controls.kind.enable(); }
    });
    void this.loadLibrary();
  }

  private async load(portfolioId: string, id: string): Promise<void> {
    try {
      const all = await firstValueFrom(this.api.export(portfolioId));
      this.locale.set(all.portfolio.content.defaultLocale);
      const p = all.pages.find(x => x.id === id) ?? null;
      this.page.set(p);
      this.missing.set(p === null);
      if (!p) return;
      this.blocks.set(p.blocks.map(b => ({ ...b })));
      this.facts.reset({
        title: p.title, slug: p.slug, kind: p.kind, order: p.order, showInHeader: p.showInHeader, showInFooter: p.showInFooter,
        metaTitle: p.seo.metaTitle ?? '', metaDescription: p.seo.metaDescription ?? ''
      });
      this.facts.controls.kind.disable();
      await this.loadTranslation(p);
    } catch (e) {
      this.fail(e);
    }
  }

  /** What the public side says in the other language - only a published page answers. */
  private async loadTranslation(p: OwnerPage): Promise<void> {
    const slug = this.session.portfolio()?.slug;
    if (!slug || p.state !== 'Published') { this.tTitle.set(''); this.tBlocks.set([]); return; }
    const t = await firstValueFrom(this.api.publicPage(slug, p.slug, this.other()));
    if (t && t.language === this.other()) {
      this.tTitle.set(t.title);
      this.tBlocks.set(t.blocks.map(b => ({ ...b })));
    } else {
      this.tTitle.set('');
      this.tBlocks.set([]);
    }
  }

  private async loadLibrary(): Promise<void> {
    try { this.library.set(await firstValueFrom(this.api.media())); } catch { /* no library, no picker */ }
  }

  async saveFacts(): Promise<void> {
    if (this.facts.invalid) return;
    const v = this.facts.getRawValue();
    const portfolio = this.session.portfolio();
    const p = this.page();
    await this.run(async () => {
      if (p) {
        await firstValueFrom(this.api.updatePage(p.id, {
          title: v.title, slug: v.slug, order: v.order, showInHeader: v.showInHeader, showInFooter: v.showInFooter,
          metaTitle: v.metaTitle || null, metaDescription: v.metaDescription || null
        }));
        await this.load(portfolio!.id, p.id);
        this.ok('Saved.');
      } else {
        if (!portfolio) throw { title: 'No portfolio to add to.' };
        const id = await firstValueFrom(this.api.createPage(portfolio.id, {
          title: v.title, slug: v.slug, kind: v.kind, order: v.order, showInHeader: v.showInHeader, showInFooter: v.showInFooter
        }));
        await this.router.navigate(['/admin/pages', id]);
      }
    });
  }

  async saveBlocks(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run(async () => {
      const count = await firstValueFrom(this.api.replacePageBlocks(p.id, this.blocks()));
      await this.load(this.session.portfolio()!.id, p.id);
      this.ok(`Saved, ${count} blocks.`);
    });
  }

  async publish(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run(async () => { await firstValueFrom(this.api.publishPage(p.id)); await this.load(this.session.portfolio()!.id, p.id); this.ok('Published.'); });
  }

  async unpublish(): Promise<void> {
    const p = this.page();
    if (!p) return;
    await this.run(async () => { await firstValueFrom(this.api.unpublishPage(p.id)); await this.load(this.session.portfolio()!.id, p.id); this.ok('Taken down.'); });
  }

  async remove(): Promise<void> {
    const p = this.page();
    if (!p || !confirm(`Delete "${p.title}"? The address /${p.slug} stops answering.`)) return;
    await this.run(async () => { await firstValueFrom(this.api.deletePage(p.id)); await this.router.navigate(['/admin/pages']); });
  }

  async saveTranslation(): Promise<void> {
    const p = this.page();
    if (!p) return;
    this.translationNote.set(null);
    await this.run(async () => {
      try {
        await firstValueFrom(this.api.setPageTranslation(p.id, this.other(), { title: this.tTitle(), blocks: this.tBlocks() }));
        this.translationNote.set({ text: `The ${this.languageName(this.other())} page is saved.`, bad: false });
      } catch (e) {
        this.translationNote.set({ text: reason(e), bad: true });
      }
    });
  }

  async removeTranslation(): Promise<void> {
    const p = this.page();
    if (!p) return;
    this.translationNote.set(null);
    await this.run(async () => {
      try {
        await firstValueFrom(this.api.deletePageTranslation(p.id, this.other()));
        this.tTitle.set('');
        this.tBlocks.set([]);
        this.translationNote.set({ text: `The ${this.languageName(this.other())} page is removed; the site shows the ${this.languageName(this.locale())} one in its place.`, bad: false });
      } catch (e) {
        this.translationNote.set({ text: reason(e), bad: true });
      }
    });
  }

  languageName(code: string): string { return code === 'ka' ? 'Georgian' : code === 'en' ? 'English' : code; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void { this.note.set({ text: reason(e), bad: true }); }
}
