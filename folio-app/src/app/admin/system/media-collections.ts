import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { COLLECTION_KINDS, MediaAsset, MediaCollection, SystemApi, WorkSummary } from './system-api';

/**
 * The filing the owner does with media: a board for a piece, a gallery, a set of references,
 * a loose folder. A collection names images in order; it is not what a page renders, which is
 * what facets are for, so deleting the folder does not delete the images. Choose a collection
 * to rename it, or pick its images from the library in the order they should
 * sit; the order is the order of picking, and a re-send is a reorder.
 */
@Component({
  selector: 'folio-admin-media-collections',
  imports: [RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Media collections</h1>
          <p class="screen__lead">Boards, galleries, references and loose folders. Filing only: deleting a collection does not delete its images.</p>
        </div>
      </header>

      <div class="split">
        <div class="stack">
          <folio-remote-note [remote]="collections()" what="the collections" (retry)="reload()" />
          @if (ready(collections()); as list) {
            @if (list.length) {
              <table class="table">
                <thead><tr><th>Name</th><th>Kind</th><th>Images</th></tr></thead>
                <tbody>
                  @for (c of list; track c.id) {
                    <tr [class.row--on]="chosen()?.id === c.id">
                      <td><button type="button" class="pick" (click)="choose(c)" [attr.aria-current]="chosen()?.id === c.id ? 'true' : null">{{ c.name }}</button></td>
                      <td>{{ c.kind }}@if (c.workItemId) {<br /><small class="note">{{ workTitle(c.workItemId) }}</small>}</td>
                      <td>{{ c.mediaIds.length }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="empty">No collection yet.</p>
            }
          }

          <section class="panel">
            <h2 class="panel__title">New collection</h2>
            <form class="stack" (submit)="create($event)">
              <label class="field"><span class="field__label">Name</span><input class="input" [value]="newName()" (input)="newName.set(val($event))" required /></label>
              <label class="field"><span class="field__label">Kind</span>
                <select class="input" (change)="newKind.set(val($event))">
                  @for (k of kinds; track k) { <option [value]="k" [selected]="k === newKind()">{{ k }}</option> }
                </select>
              </label>
              @if (newKind() === 'Board') {
                <label class="field"><span class="field__label">The piece this board belongs to</span>
                  <select class="input" (change)="newWork.set(val($event))">
                    <option value="" [selected]="!newWork()">Choose…</option>
                    @for (w of ready(work()) ?? []; track w.id) { <option [value]="w.id" [selected]="w.id === newWork()">{{ w.title }}</option> }
                  </select>
                </label>
              }
              <div class="actions">
                <button class="button" type="submit" [disabled]="busy() || !newName().trim() || (newKind() === 'Board' && !newWork())">Create</button>
                @if (notes()['new']; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
              </div>
            </form>
          </section>
        </div>

        @if (chosen(); as c) {
          <section class="panel detail">
            <h2 class="panel__title">{{ c.name }}</h2>
            <p class="note">{{ c.kind }}@if (c.workItemId) { for {{ workTitle(c.workItemId) }}}. The kind is set when a collection is made; the API renames, it does not re-kind.</p>
            <label class="field"><span class="field__label">Name</span><input class="input" [value]="editName()" (input)="editName.set(val($event))" /></label>
            <div class="actions">
              <button class="button" type="button" (click)="rename(c)" [disabled]="busy() || !editName().trim()">Save</button>
              <button class="button button--danger" type="button" (click)="remove(c)" [disabled]="busy()">Delete the collection</button>
              @if (notes()[c.id]; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'" role="status">{{ n }}</span> }
            </div>

            <h3 class="sub">Images <em>{{ picked().length }} picked, in this order</em></h3>
            <folio-remote-note [remote]="media()" what="the library" (retry)="loadMedia()" />
            @if (ready(media()); as library) {
              @if (picked().length) {
                <ol class="picked">
                  @for (id of picked(); track id; let i = $index) {
                    <li>
                      <img [src]="thumb(id, library)" [alt]="altOf(id, library)" />
                      <span class="picked__n">{{ i + 1 }}</span>
                      <button type="button" class="button button--quiet picked__up" (click)="moveUp(i)" [disabled]="i === 0" aria-label="Move earlier">↑</button>
                      <button type="button" class="button button--quiet" (click)="unpick(id)" aria-label="Remove from the collection">Remove</button>
                    </li>
                  }
                </ol>
              }
              <div class="grid" role="group" aria-label="The library">
                @for (m of library; track m.id) {
                  <button type="button" class="tile" [class.tile--on]="picked().includes(m.id)" (click)="toggle(m.id)" [attr.aria-pressed]="picked().includes(m.id)" [attr.aria-label]="m.altText || m.storageKey">
                    <img [src]="api.mediaUrl(m.storageKey)" [alt]="m.altText ?? ''" loading="lazy" />
                  </button>
                } @empty { <p class="empty">No images in the library yet.</p> }
              </div>
              <div class="actions">
                <button class="button" type="button" (click)="saveItems(c)" [disabled]="busy() || !itemsChanged()">Save the images</button>
                @if (notes()['items:' + c.id]; as n) { <span class="note" [class.note--bad]="!n.startsWith('Kept')" [class.note--ok]="n.startsWith('Kept')" role="status">{{ n }}</span> }
              </div>
            }
          </section>
        }
      </div>
    </div>
  `,
  styles: `
    .split { display: grid; gap: var(--folio-space-4); align-items: start; }
    @media (min-width: 1100px) { .split { grid-template-columns: minmax(0, 1fr) minmax(0, 1.4fr); } }
    .stack { display: grid; gap: var(--folio-space-3); }
    .pick { font: inherit; font-weight: 500; color: var(--folio-text); background: none; border: 0; padding: 0; min-block-size: 44px; cursor: pointer; text-decoration: underline; text-decoration-color: color-mix(in oklab, var(--folio-text) 30%, transparent); text-underline-offset: 0.18em; }
    .pick:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .row--on td { background: color-mix(in oklab, var(--folio-text) 5%, transparent); }
    .sub { font-size: var(--folio-step-0); margin: 0; }
    .sub em { font-style: normal; font-weight: 400; color: var(--folio-text-muted); margin-inline-start: 0.35em; }
    .picked { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-2); }
    .picked li { display: grid; grid-template-columns: 3rem auto auto 1fr; align-items: center; gap: var(--folio-space-2); }
    .picked img { inline-size: 3rem; block-size: 3rem; object-fit: cover; border-radius: var(--folio-radius-1); background: var(--folio-bg); }
    .picked__n { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .picked__up { min-inline-size: 44px; justify-content: center; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(6rem, 1fr)); gap: var(--folio-space-2); }
    .tile { padding: 0; border: 2px solid transparent; border-radius: var(--folio-radius-2); background: var(--folio-bg); cursor: pointer; aspect-ratio: 1; overflow: hidden; min-inline-size: 44px; min-block-size: 44px; }
    .tile img { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .tile--on { border-color: var(--folio-text); }
    .tile:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class MediaCollections {
  readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);
  private readonly portfolioId = this.session.portfolio()?.id ?? '';

  readonly ready = ready;
  readonly kinds = COLLECTION_KINDS;
  readonly collections = signal<Remote<MediaCollection[]>>(loading);
  readonly media = signal<Remote<MediaAsset[]>>(loading);
  readonly work = signal<Remote<WorkSummary[]>>(loading);
  readonly busy = signal(false);
  readonly notes = signal<Record<string, string>>({});

  readonly newName = signal('');
  readonly newKind = signal<string>('Gallery');
  readonly newWork = signal('');

  readonly chosen = signal<MediaCollection | null>(null);
  readonly editName = signal('');
  readonly picked = signal<string[]>([]);
  readonly itemsChanged = computed(() => {
    const c = this.chosen();
    return c !== null && JSON.stringify(c.mediaIds) !== JSON.stringify(this.picked());
  });

  constructor() {
    this.reload();
    this.loadMedia();
    void load(this.work, this.api.work(this.portfolioId).pipe(map(p => p.items)));
  }

  reload(): void { void load(this.collections, this.api.collections()); }
  loadMedia(): void { void load(this.media, this.api.media().pipe(map(p => p.items.filter(m => m.kind === 'Image')))); }
  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  workTitle(id: string): string { return ready(this.work())?.find(w => w.id === id)?.title ?? id.slice(0, 8) + '…'; }
  thumb(id: string, library: MediaAsset[]): string {
    const m = library.find(x => x.id === id);
    return m ? this.api.mediaUrl(m.storageKey) : '';
  }
  altOf(id: string, library: MediaAsset[]): string { return library.find(x => x.id === id)?.altText ?? ''; }

  choose(c: MediaCollection): void {
    this.chosen.set(c);
    this.editName.set(c.name);
    this.picked.set([...c.mediaIds]);
  }

  async create(e: Event): Promise<void> {
    e.preventDefault();
    const done = await this.act('new', async () => {
      const id = await firstValueFrom(this.api.createCollection({ name: this.newName().trim(), kind: this.newKind(), workItemId: this.newKind() === 'Board' ? this.newWork() || null : null }));
      this.newName.set('');
      await load(this.collections, this.api.collections());
      const made = ready(this.collections())?.find(c => c.id === id);
      if (made) this.choose(made);
    });
    if (done) this.note('new', '');
  }

  async rename(c: MediaCollection): Promise<void> {
    const done = await this.act(c.id, async () => {
      await firstValueFrom(this.api.updateCollection(c.id, { name: this.editName().trim(), kind: c.kind, workItemId: c.workItemId ?? null }));
      await this.refreshChosen(c.id);
    });
    if (done) this.note(c.id, 'Saved.');
  }

  async remove(c: MediaCollection): Promise<void> {
    if (!confirm(`Delete “${c.name}”? The images stay in the library.`)) return;
    const done = await this.act(c.id, async () => {
      await firstValueFrom(this.api.deleteCollection(c.id));
      this.chosen.set(null);
      await load(this.collections, this.api.collections());
    });
    if (done) this.note(c.id, '');
  }

  toggle(id: string): void {
    this.picked.update(p => (p.includes(id) ? p.filter(x => x !== id) : [...p, id]));
  }
  unpick(id: string): void { this.picked.update(p => p.filter(x => x !== id)); }
  moveUp(i: number): void {
    this.picked.update(p => {
      const next = [...p];
      [next[i - 1], next[i]] = [next[i], next[i - 1]];
      return next;
    });
  }
  async saveItems(c: MediaCollection): Promise<void> {
    const done = await this.act('items:' + c.id, async () => {
      const kept = await firstValueFrom(this.api.setCollectionItems(c.id, this.picked()));
      await this.refreshChosen(c.id);
      this.note('items:' + c.id, `Kept ${kept} image${kept === 1 ? '' : 's'}.`);
    });
    if (!done) return;
  }

  private async refreshChosen(id: string): Promise<void> {
    await load(this.collections, this.api.collections());
    const fresh = ready(this.collections())?.find(c => c.id === id);
    if (fresh) this.choose(fresh);
  }

  private async act(key: string, work: () => Promise<void>): Promise<boolean> {
    this.busy.set(true);
    this.note(key, '');
    try { await work(); return true; }
    catch (e) { this.note(key, say(e)); return false; }
    finally { this.busy.set(false); }
  }
  private note(key: string, text: string): void {
    this.notes.update(n => ({ ...n, [key]: text }));
  }
}
