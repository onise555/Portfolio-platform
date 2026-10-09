import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { allWork } from '../site/site-api';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, MediaAsset } from '../admin-api';
import { AdminSession } from '../admin-session';
import { COLLECTION_ABOUT, COLLECTION_KINDS, MEDIA_LIMITS, MediaApi, MediaCollection, WorkSummary } from './media-api';
import { AdminEnums } from '../shared/enums';

import { SectionTabs } from '../shared/section-tabs';
type Note = { text: string; bad: boolean };

/** What each kind is called here; the domain's names suggest pages the site does not have. */
const KIND_NAMES: Record<string, string> = { Board: 'Board for a piece', Gallery: 'Set of pictures', References: 'References', Loose: 'Folder' };

/**
 * Collections: the library sorted into boards, galleries, reference sets and plain folders.
 *
 * A collection is a name, a kind fixed when it is made, and an ordered list of pictures picked
 * from the library by thumbnail - never by id. A board belongs to one piece of work, chosen by
 * its title; the other kinds belong to none, and the form only asks for a piece when the kind
 * needs one. The order is the order shown, so arranging a board is arranging these thumbnails
 * and saving the list. Deleting a collection deletes the folder, not the pictures in it.
 *
 * Collections are the owner's own filing: the public site does not show them, and the screen
 * says so rather than letting "Gallery" suggest a page. The whole library is offered, page after
 * page, not its first hundred. Opening another collection, or leaving, with an unsaved name or
 * arrangement asks first.
 */
@Component({
  selector: 'folio-admin-media-collections',
  imports: [SectionTabs, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Collections</h1>
          <p class="screen__lead">Boards, sets, references and folders, made from the library to keep it in order. They are for you: the site does not show them.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      <form class="panel" (submit)="$event.preventDefault(); create()">
        <h2 class="panel__title">A new collection</h2>
        <div class="row row--3">
          <label class="field"><span class="field__label">Name <em>up to {{ limits.collectionName }}</em></span>
            <input class="input" required [attr.maxlength]="limits.collectionName" [value]="draftName()" (input)="draftName.set(asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Kind</span>
            <select class="input" (change)="draftKind.set(asSelect($event).value)">
              @for (k of kinds; track k) { <option [value]="k" [selected]="k === draftKind()">{{ kindName(k) }}</option> }
            </select></label>
          @if (draftKind() === 'Board') {
            <label class="field"><span class="field__label">For the piece <em>required for a board</em></span>
              <select class="input" (change)="draftWork.set(asSelect($event).value)">
                <option value="" [selected]="!draftWork()">Choose a piece…</option>
                @for (w of work(); track w.id) { <option [value]="w.id" [selected]="w.id === draftWork()">{{ w.title }}</option> }
              </select></label>
          }
        </div>
        <p class="field__help">{{ about[draftKind()] }}</p>
        <div class="actions"><button class="button" type="submit" [disabled]="busy() || !draftName().trim() || (draftKind() === 'Board' && !draftWork())">Make it</button></div>
      </form>

      @if (collections(); as list) {
        <div class="layout">
          <ul class="list">
            @for (c of list; track c.id) {
              <li>
                <button type="button" class="item" [class.item--on]="c.id === openId()" (click)="open(c)">
                  <span class="item__name">{{ c.name }}</span>
                  <span class="note">{{ kindName(c.kind) }}@if (c.workItemId) { · {{ titleOf(c.workItemId) }} } · {{ countOf(c.mediaIds.length) }}</span>
                  <span class="strip">
                    @for (id of c.mediaIds.slice(0, 5); track id) {
                      @if (asset(id); as m) { <img [src]="thumb(m)" [alt]="m.altText ?? ''" loading="lazy" /> }
                    }
                  </span>
                </button>
              </li>
            } @empty {
              <li class="empty">No collections yet. Make the first with the form above.</li>
            }
          </ul>

          @if (opened(); as c) {
            <section class="panel">
              <div class="row row--2">
                <label class="field"><span class="field__label">Name</span>
                  <input class="input" [attr.maxlength]="limits.collectionName" [value]="name()" (input)="name.set(asInput($event).value)" /></label>
                <div class="field"><span class="field__label">Kind</span>
                  <p class="note">{{ kindName(c.kind) }}@if (c.workItemId) { for <a [routerLink]="['/admin/work', c.workItemId]">{{ titleOf(c.workItemId) }}</a> } - fixed when it was made.</p></div>
              </div>
              <div class="actions"><button class="button button--quiet" type="button" (click)="rename(c)" [disabled]="busy() || !name().trim() || name().trim() === c.name">Rename</button></div>

              <h3 class="sub">In it, in order <span class="note">{{ countOf(items().length) }}, at most {{ limits.collectionItems }}</span></h3>
              <ol class="items">
                @for (id of items(); track id; let i = $index, first = $first, last = $last) {
                  <li class="tile">
                    @if (asset(id); as m) { <img [src]="thumb(m)" [alt]="m.altText ?? ''" /> } @else { <span class="tile__gone">not in the library</span> }
                    <span class="tile__tools">
                      <button type="button" class="mini" (click)="move(i, -1)" [disabled]="first" [attr.aria-label]="'Move ' + (i + 1) + ' earlier'">‹</button>
                      <button type="button" class="mini" (click)="toggle(id)" [attr.aria-label]="'Take ' + (i + 1) + ' out'">×</button>
                      <button type="button" class="mini" (click)="move(i, 1)" [disabled]="last" [attr.aria-label]="'Move ' + (i + 1) + ' later'">›</button>
                    </span>
                  </li>
                } @empty {
                  <li class="empty">Empty. Pick from the library below.</li>
                }
              </ol>

              <details class="picker" [open]="!items().length">
                <summary class="field__label">Add from the library <em>click to put in or take out</em></summary>
                <ul class="grid" role="listbox" aria-multiselectable="true" aria-label="The library">
                  @for (m of library(); track m.id) {
                    <li><button type="button" class="pick" role="option" [attr.aria-selected]="items().includes(m.id)" [class.pick--on]="items().includes(m.id)"
                      [disabled]="!items().includes(m.id) && items().length >= limits.collectionItems" (click)="toggle(m.id)" [title]="m.altText ?? ''">
                      @if (m.kind === 'Video') { <video [src]="url(m.storageKey)" muted preload="metadata"></video> } @else { <img [src]="thumb(m)" [alt]="m.altText ?? ''" loading="lazy" /> }
                    </button></li>
                  } @empty { <li class="empty">The library is empty.</li> }
                </ul>
              </details>

              <div class="actions">
                <button class="button" type="button" (click)="saveItems(c)" [disabled]="busy() || !itemsChanged()">Save the contents</button>
                @if (itemsChanged()) { <span class="note">Unsaved changes.</span> }
              </div>

              <div class="actions">
                @if (confirming()) {
                  <button class="button button--danger" type="button" (click)="remove(c)" [disabled]="busy()">Yes, delete {{ c.name }}</button>
                  <button class="button button--quiet" type="button" (click)="confirming.set(false)">Keep it</button>
                  <span class="note">The pictures stay in the library.</span>
                } @else {
                  <button class="button button--danger" type="button" (click)="confirming.set(true)" [disabled]="busy()">Delete the collection</button>
                }
              </div>
            </section>
          }
        </div>
      } @else if (loadError(); as e) {
        <div class="actions" role="alert">
          <p class="note note--bad">{{ e }}</p>
          <button class="button button--quiet" type="button" (click)="retry()">Try again</button>
        </div>
      } @else {
        <p class="empty" role="status">Reading the collections…</p>
      }
    </div>
  `,
  styles: `
    .layout { display: grid; gap: var(--folio-space-4); align-items: start; }
    @media (min-width: 1000px) { .layout { grid-template-columns: 18rem minmax(0, 1fr); } }
    .list { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-2); }
    .item { display: grid; gap: var(--folio-space-1); inline-size: 100%; padding: var(--folio-space-2) var(--folio-space-3); text-align: start; font: inherit; color: var(--folio-text); background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); cursor: pointer; }
    .item--on { border-color: var(--folio-text); }
    .item__name { font-weight: 500; }
    .strip { display: flex; gap: 4px; }
    .strip img { inline-size: 32px; block-size: 32px; object-fit: cover; border-radius: var(--folio-radius-1); }
    .sub { margin: 0; font-size: var(--folio-step-0); font-weight: 500; }
    .items { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(7rem, 1fr)); gap: var(--folio-space-2); }
    .tile { position: relative; aspect-ratio: 1; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; background: var(--folio-bg); }
    .tile img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .tile__gone { display: grid; place-items: center; block-size: 100%; font-size: 12px; color: var(--folio-accent); text-align: center; padding: var(--folio-space-1); }
    .tile__tools { position: absolute; inset-inline: 0; inset-block-end: 0; display: flex; justify-content: space-between; padding: 4px; background: color-mix(in oklab, var(--folio-bg) 80%, transparent); }
    .mini { font: inherit; min-inline-size: 28px; min-block-size: 28px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-1); background: var(--folio-surface); color: var(--folio-text); cursor: pointer; }
    .mini:disabled { opacity: 0.4; cursor: not-allowed; }
    .picker summary { cursor: pointer; }
    .picker[open] { display: grid; gap: var(--folio-space-2); }
    .grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(5rem, 1fr)); gap: var(--folio-space-2); max-block-size: 360px; overflow: auto; }
    .pick { display: block; inline-size: 100%; aspect-ratio: 1; padding: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); overflow: hidden; background: var(--folio-surface); cursor: pointer; }
    .pick img, .pick video { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .pick--on { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
    .pick:disabled { opacity: 0.4; cursor: not-allowed; }
  `
})
export class MediaCollections {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(MediaApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('MediaCollectionKind', COLLECTION_KINDS); }
  readonly about = COLLECTION_ABOUT;
  readonly limits = MEDIA_LIMITS;

  readonly collections = signal<MediaCollection[] | null>(null);
  readonly library = signal<MediaAsset[]>([]);
  readonly work = signal<WorkSummary[]>([]);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<Note | null>(null);

  readonly draftName = signal('');
  readonly draftKind = signal<string>('Loose');
  readonly draftWork = signal('');

  readonly openId = signal<string | null>(null);
  readonly name = signal('');
  readonly items = signal<string[]>([]);
  readonly confirming = signal(false);

  readonly opened = computed(() => this.collections()?.find(c => c.id === this.openId()) ?? null);
  readonly itemsChanged = computed(() => (this.opened()?.mediaIds ?? []).join() !== this.items().join());
  private readonly byId = computed(() => new Map(this.library().map(m => [m.id, m])));

  readonly nameChanged = computed(() => { const c = this.opened(); return !!c && this.name().trim() !== c.name; });
  private readonly guard = unsavedGuard(() => this.itemsChanged() || this.nameChanged(), 'the unsaved changes to this collection');
  askLeave() { return this.guard.ask(); }

  constructor() { void this.load(); }

  retry(): void { void this.load(); }

  private async load(): Promise<void> {
    this.loadError.set(null);
    try {
      const [collections, library] = await Promise.all([firstValueFrom(this.api.collections()), this.wholeLibrary()]);
      this.library.set(library);
      this.collections.set(collections);
      const keep = this.opened();
      if (keep) this.show(keep);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.loadError.set(`The collections could not be read: ${p.detail || p.title || 'the server did not answer'}`);
    }
    const portfolio = this.session.portfolio()?.id;
    if (portfolio) {
      try { this.work.set(await allWork(this.admin, portfolio)); } catch { /* boards cannot name a piece; the form says so */ }
    }
  }

  /** Every file in the library, page after page: a picker that stopped at the first hundred would lie. */
  private async wholeLibrary(): Promise<MediaAsset[]> {
    const all: MediaAsset[] = [];
    for (let page = 1; ; page++) {
      const p = await firstValueFrom(this.admin.media(page, 100));
      all.push(...p.items);
      if (!p.hasNext || !p.items.length) return all;
    }
  }

  /** Opens another collection, asking first when this one holds unsaved changes. */
  async open(c: MediaCollection): Promise<void> {
    if (c.id === this.openId()) return;
    if (!(await this.guard.confirmDiscard())) return;
    this.show(c);
  }

  private show(c: MediaCollection): void {
    this.openId.set(c.id);
    this.name.set(c.name);
    this.items.set([...c.mediaIds]);
    this.confirming.set(false);
  }

  async create(): Promise<void> {
    await this.run(async () => {
      const id = await firstValueFrom(this.api.createCollection({
        name: this.draftName().trim(), kind: this.draftKind(),
        workItemId: this.draftKind() === 'Board' ? this.draftWork() || null : null
      }));
      this.draftName.set('');
      await this.load();
      const made = this.collections()?.find(c => c.id === id);
      if (made) this.show(made);
      this.ok('Made. Pick its pictures from the library.');
    });
  }

  async rename(c: MediaCollection): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.renameCollection(c.id, { name: this.name().trim(), kind: c.kind, workItemId: c.workItemId ?? null }));
      await this.load();
      this.ok('Renamed.');
    });
  }

  toggle(id: string): void {
    this.items.update(l => (l.includes(id) ? l.filter(x => x !== id) : [...l, id]));
  }

  move(i: number, by: number): void {
    this.items.update(l => {
      const j = i + by;
      if (j < 0 || j >= l.length) return l;
      const n = [...l];
      [n[i], n[j]] = [n[j], n[i]];
      return n;
    });
  }

  async saveItems(c: MediaCollection): Promise<void> {
    await this.run(async () => {
      const count = await firstValueFrom(this.api.setCollectionItems(c.id, this.items()));
      await this.load();
      this.ok(`Saved, ${count} in it.`);
    });
  }

  async remove(c: MediaCollection): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.deleteCollection(c.id));
      this.openId.set(null);
      await this.load();
      this.ok(`${c.name} is deleted; its pictures are still in the library.`);
    });
  }

  asset(id: string): MediaAsset | undefined { return this.byId().get(id); }
  countOf(n: number): string { return count(n, 'file'); }
  kindName(k: string): string { return KIND_NAMES[k] ?? k; }
  titleOf(workId: string): string { return this.work().find(w => w.id === workId)?.title ?? 'a piece of work'; }
  url(key: string): string { return this.admin.mediaUrl(key); }
  thumb(m: MediaAsset): string {
    const small = [...(m.variants ?? [])].sort((a, b) => a.width - b.width)[0];
    return this.admin.mediaUrl(small?.storageKey ?? m.storageKey);
  }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
}
