import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { AdminApi, MediaAsset } from './admin-api';
import { AdminEnums } from './shared/enums';
import { count } from './shared/plural';
import { unsavedGuard } from './shared/unsaved';

import { SectionTabs } from './shared/section-tabs';
/** One file waiting to go up, with the alt text it must carry. */
interface Pending { key: number; file: File; alt: string; preview: string; video: boolean; status: 'waiting' | 'sending' | 'done' | 'failed'; note: string }

const PAGE = 60;
let nextKey = 1;

/**
 * The media library: every picture and film the owner has uploaded, and the way to add more.
 *
 * Upload takes several files at once, but each needs its alt text before it goes - the API
 * refuses an image without one, and this is the right place to be refused: at the desk, not
 * on the page. Choose an asset to read its facts, correct the alt text (or ask the model for a
 * sentence to correct), click on the picture to say where the subject is so every crop keeps
 * it, or delete it - which the API refuses with a count while a page still shows it, and which
 * asks twice. The whole record - sizes made, usage, filing, licence - is one click further, on
 * the asset's own page.
 *
 * The library is read a page at a time, with the pages to move between, so the hundred-and-first
 * file is as reachable as the first. Leaving with files chosen but not uploaded, or an alt text
 * typed but not saved, asks first.
 */
@Component({
  selector: 'folio-admin-media',
  imports: [SectionTabs, DecimalPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Media</h1>
          <p class="screen__lead">{{ lead() }} Covers, block pictures, posters, films: everything a page can show starts here.</p>
        </div>
        <div class="actions">
          <label class="button">
            Choose files
            <input type="file" accept="image/*,video/*" multiple hidden (change)="pick($event)" />
          </label>
        </div>
      </header>
      <folio-admin-tabs />

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      <div class="actions" role="search">
        <input class="input" type="search" placeholder="Words in the alt text, title or file name" aria-label="Search the library"
               [value]="words()" (input)="search(asInput($event).value)" maxlength="100" style="inline-size: min(24rem, 100%)" />
        <select class="input" style="inline-size:auto" aria-label="Kind" (change)="kind.set(asInput($event).value); page.set(1); load()">
          <option value="" [selected]="!kind()">Pictures, films and models</option>
          @for (k of kinds; track k) { <option [value]="k" [selected]="k === kind()">{{ kindName(k) }}</option> }
        </select>
      </div>

      @if (pending().length) {
        <section class="panel">
          <h2 class="panel__title">Ready to upload</h2>
          <p class="note">Every picture needs a sentence of alt text - what is in it, for whoever cannot see it. Nothing goes up without one.</p>
          @for (p of pending(); track p.key; let i = $index) {
            <div class="pending">
              @if (p.video) { <video class="pending__thumb" [src]="p.preview" muted preload="metadata"></video> } @else { <img class="pending__thumb" [src]="p.preview" alt="" /> }
              <label class="field">
                <span class="field__label">{{ p.file.name }} <em>{{ p.file.size / 1024 | number: '1.0-0' }} KB</em></span>
                <input class="input" [value]="p.alt" (input)="setAlt(i, asInput($event).value)" [placeholder]="p.video ? 'What the film shows (optional)' : 'What is in the picture'" [disabled]="p.status !== 'waiting' && p.status !== 'failed'" />
              </label>
              <span class="pending__state">
                @switch (p.status) {
                  @case ('waiting') { <span class="state">waiting</span> }
                  @case ('sending') { <span class="state">sending…</span> }
                  @case ('done') { <span class="state state--published">up</span> }
                  @case ('failed') { <span class="note note--bad">{{ p.note }}</span> }
                }
              </span>
              <button class="button button--quiet" type="button" (click)="drop(i)">Remove</button>
            </div>
          }
          <div class="actions">
            <button class="button" type="button" (click)="uploadAll()" [disabled]="!canUpload() || busy()">Upload {{ countOf(waiting().length) }}</button>
          </div>
        </section>
      }

      <div class="library">
        <div class="grid">
          @for (m of items(); track m.id) {
            <button type="button" class="tile" [class.tile--on]="chosen()?.id === m.id" [class.tile--failed]="m.status === 'Failed'" (click)="choose(m)" [attr.aria-label]="m.title || m.altText || 'A file without alt text'" [title]="m.title || m.altText || ''">
              @if (m.kind === 'Video') {
                <video [src]="url(m.storageKey)" muted preload="metadata"></video>
              } @else {
                <img [src]="url(m.storageKey)" [alt]="m.altText ?? ''" loading="lazy" />
              }
            </button>
          } @empty {
            @if (loadError(); as e) {
              <div class="actions" role="alert"><p class="note note--bad">The library could not be read: {{ e }}</p>
                <button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
            } @else if (!loaded()) { <p class="empty" role="status">Reading the library…</p> }
            @else if (words() || kind()) { <p class="empty">Nothing matches.</p> }
            @else { <p class="empty">Nothing uploaded yet. Choose files to add the first.</p> }
          }
        </div>
        @if (pages() > 1) {
          <div class="actions">
            <button class="button button--quiet" type="button" [disabled]="page() <= 1" (click)="go(page() - 1)">Previous</button>
            <span class="note">Page {{ page() }} of {{ pages() }}</span>
            <button class="button button--quiet" type="button" [disabled]="page() >= pages()" (click)="go(page() + 1)">Next</button>
          </div>
        }

        @if (chosen(); as m) {
          <aside class="panel detail">
            @if (m.kind === 'Video') {
              <video class="detail__media" [src]="url(m.storageKey)" controls preload="metadata"></video>
            } @else {
              <div class="detail__frame" (click)="frame(m, $event)" title="Click where the subject is">
                <img class="detail__media" [src]="url(m.storageKey)" [alt]="m.altText ?? ''" />
                @if (m.focalX != null && m.focalY != null) {
                  <span class="detail__focus" [style.left.%]="m.focalX * 100" [style.top.%]="m.focalY * 100" aria-hidden="true"></span>
                }
              </div>
              <p class="note">Click on the picture where the subject is; every crop will keep that point.</p>
            }
            <dl class="detail__facts">
              @if (m.title) { <div><dt>Title</dt><dd>{{ m.title }}</dd></div> }
              <div><dt>State</dt><dd>{{ statusText(m.status) }}</dd></div>
              <div><dt>Kind</dt><dd>{{ kindName(m.kind) }}</dd></div>
              @if (m.width && m.height) { <div><dt>Size</dt><dd>{{ m.width }} × {{ m.height }}</dd></div> }
              @if (m.bytes) { <div><dt>Weight</dt><dd>{{ m.bytes / 1024 | number: '1.0-0' }} KB</dd></div> }
              @if (m.variants.length) { <div><dt>Sizes made</dt><dd>{{ m.variants.length }}</dd></div> }
            </dl>
            <label class="field">
              <span class="field__label">Alt text</span>
              <textarea class="input input--area" rows="3" [value]="alt()" (input)="alt.set(asInput($event).value)"></textarea>
            </label>
            <div class="actions">
              <button class="button" type="button" (click)="saveAlt(m)" [disabled]="busy() || alt() === (m.altText ?? '')">Save alt text</button>
              <button class="button button--quiet" type="button" (click)="suggest(m)" [disabled]="busy()">Suggest a sentence</button>
              <a class="button button--quiet" [routerLink]="['/admin/media', m.id]">More about it</a>
            </div>
            <div class="actions">
              @if (confirmDelete()) {
                <span class="note note--bad">Deleted for good, with every size made from it.</span>
                <button class="button button--danger" type="button" (click)="remove(m)" [disabled]="busy()">Yes, delete it</button>
                <button class="button button--quiet" type="button" (click)="confirmDelete.set(false)">Keep it</button>
              } @else {
                <button class="button button--danger" type="button" (click)="confirmDelete.set(true)" [disabled]="busy()">Delete</button>
              }
            </div>
          </aside>
        }
      </div>
    </div>
  `,
  styles: `
    .library { display: grid; gap: var(--folio-space-4); align-items: start; }
    @media (min-width: 1100px) { .library { grid-template-columns: minmax(0, 1fr) 22rem; } }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(9rem, 1fr)); gap: var(--folio-space-2); }
    .tile { padding: 0; border: 2px solid transparent; border-radius: var(--folio-radius-2); background: var(--folio-surface); cursor: pointer; aspect-ratio: 1; overflow: hidden; }
    .tile img, .tile video { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .tile--failed { border-color: var(--folio-accent); }
    .tile--on { border-color: var(--folio-text); }
    .detail { position: sticky; inset-block-start: var(--folio-space-4); }
    .detail__frame { position: relative; cursor: crosshair; border-radius: var(--folio-radius-2); overflow: hidden; }
    .detail__media { inline-size: 100%; display: block; }
    .detail__focus { position: absolute; inline-size: 14px; block-size: 14px; border-radius: 50%; border: 2px solid var(--folio-bg); background: var(--folio-accent); translate: -50% -50%; pointer-events: none; }
    .detail__facts { display: grid; gap: var(--folio-space-1); margin: 0; font-size: var(--folio-step--1); }
    .detail__facts div { display: grid; grid-template-columns: 6rem minmax(0, 1fr); gap: var(--folio-space-2); }
    .detail__facts dt { color: var(--folio-text-muted); }
    .detail__facts dd { margin: 0; }
    .detail__key { font-family: var(--folio-font-mono); overflow-wrap: anywhere; }
    .pending { display: grid; grid-template-columns: 4rem minmax(0, 1fr); gap: var(--folio-space-3); align-items: center; }
    @media (min-width: 720px) { .pending { grid-template-columns: 4rem minmax(0, 1fr) auto auto; } }
    .pending__thumb { inline-size: 4rem; block-size: 4rem; object-fit: cover; border-radius: var(--folio-radius-1); background: var(--folio-bg); }
    .pending__state { min-inline-size: 5rem; }
    label.button input { display: none; }
  `
})
export class MediaLibrary {
  private readonly api = inject(AdminApi);
  private readonly enums = inject(AdminEnums);

  readonly words = signal('');
  readonly kind = signal('');
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / PAGE)));
  readonly loadError = signal<string | null>(null);
  readonly lead = computed(() => !this.loaded() ? '' : `${count(this.total(), 'file')}${this.words() || this.kind() ? ' match.' : '.'}`);
  private searching: ReturnType<typeof setTimeout> | null = null;
  get kinds() { return this.enums.values('MediaKind', ['Image', 'Video', 'Model']); }

  /** Words are typed a letter at a time; the library is asked once the typing pauses. */
  search(value: string): void {
    this.words.set(value);
    this.page.set(1);
    if (this.searching) clearTimeout(this.searching);
    this.searching = setTimeout(() => void this.load(), 250);
  }

  readonly items = signal<MediaAsset[]>([]);
  readonly loaded = signal(false);
  readonly chosen = signal<MediaAsset | null>(null);
  readonly alt = signal('');
  readonly pending = signal<Pending[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly confirmDelete = signal(false);

  readonly waiting = computed(() => this.pending().filter(p => p.status === 'waiting' || p.status === 'failed'));
  readonly canUpload = computed(() => this.waiting().length > 0 && this.waiting().every(p => p.video || p.alt.trim().length > 0));

  private readonly guard = unsavedGuard(
    () => this.waiting().length > 0 || (!!this.chosen() && this.alt().trim() !== (this.chosen()?.altText ?? '')),
    'the files not uploaded yet and the alt text not saved');
  askLeave() { return this.guard.ask(); }

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loadError.set(null);
    try {
      const page = await firstValueFrom(this.api.media(this.page(), PAGE, { kind: this.kind() || null, q: this.words() }));
      this.items.set(page.items);
      this.total.set(page.totalCount);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.items.set([]);
      this.loadError.set(p.detail || p.title || 'the server did not answer');
    } finally {
      this.loaded.set(true);
    }
  }

  go(n: number): void {
    this.page.set(n);
    void this.load();
  }

  // --- uploading ------------------------------------------------------------------------------

  pick(e: Event): void {
    const input = e.target as HTMLInputElement;
    const files = [...(input.files ?? [])];
    this.pending.update(p => [
      ...p,
      ...files.map(file => ({ key: nextKey++, file, alt: '', preview: URL.createObjectURL(file), video: file.type.startsWith('video/'), status: 'waiting' as const, note: '' }))
    ]);
    input.value = '';
  }

  setAlt(i: number, alt: string): void {
    this.pending.update(p => p.map((x, j) => (j === i ? { ...x, alt } : x)));
  }

  drop(i: number): void {
    this.pending.update(p => p.filter((_, j) => j !== i));
  }

  async uploadAll(): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    let up = 0;
    for (let i = 0; i < this.pending().length; i++) {
      const p = this.pending()[i];
      if (p.status !== 'waiting' && p.status !== 'failed') continue;
      this.mark(i, 'sending', '');
      try {
        const asset = await firstValueFrom(this.api.upload(p.file, p.alt.trim()));
        this.items.update(l => [asset, ...l]);
        this.mark(i, 'done', '');
        up++;
      } catch (e) {
        const problem = e as Partial<ApiProblem>;
        this.mark(i, 'failed', problem.detail || problem.title || 'refused');
      }
    }
    this.pending.update(p => p.filter(x => x.status !== 'done'));
    this.busy.set(false);
    if (up) this.ok(`${count(up, 'file')} uploaded.`);
  }

  private mark(i: number, status: Pending['status'], note: string): void {
    this.pending.update(p => p.map((x, j) => (j === i ? { ...x, status, note } : x)));
  }

  // --- one asset ------------------------------------------------------------------------------

  choose(m: MediaAsset): void {
    this.chosen.set(m);
    this.confirmDelete.set(false);
    this.alt.set(m.altText ?? '');
    this.note.set(null);
  }

  async saveAlt(m: MediaAsset): Promise<void> {
    await this.run(async () => {
      await firstValueFrom(this.api.updateMedia(m, this.alt().trim()));
      this.patch(m.id, { altText: this.alt().trim() });
      this.ok('The alt text is saved.');
    });
  }

  async suggest(m: MediaAsset): Promise<void> {
    await this.run(async () => {
      const s = await firstValueFrom(this.api.suggestAlt(m.id));
      if (s.text) { this.alt.set(s.text); this.ok('A suggestion, for you to correct.'); }
      else this.ok('No model is configured to suggest one.');
    });
  }

  /** The click's position on the picture, as a fraction each way, is the focal point. */
  async frame(m: MediaAsset, e: MouseEvent): Promise<void> {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const x = Math.min(1, Math.max(0, (e.clientX - box.left) / box.width));
    const y = Math.min(1, Math.max(0, (e.clientY - box.top) / box.height));
    await this.run(async () => {
      await firstValueFrom(this.api.setFraming(m, x, y));
      this.patch(m.id, { focalX: x, focalY: y });
      this.ok('The subject is marked.');
    });
  }

  async remove(m: MediaAsset): Promise<void> {
    this.confirmDelete.set(false);
    await this.run(async () => {
      await firstValueFrom(this.api.deleteMedia(m.id));
      this.items.update(l => l.filter(x => x.id !== m.id));
      this.chosen.set(null);
      this.ok('Deleted.');
    });
  }

  private patch(id: string, change: Partial<MediaAsset>): void {
    this.items.update(l => l.map(x => (x.id === id ? { ...x, ...change } : x)));
    this.chosen.update(c => (c && c.id === id ? { ...c, ...change } : c));
  }

  url(key: string): string { return this.api.mediaUrl(key); }
  countOf(n: number): string { return count(n, 'file'); }
  kindName(k: string): string { return k === 'Video' ? 'Films' : k === 'Model' ? '3D models' : k === 'Image' ? 'Pictures' : k; }
  statusText(s: string): string {
    return s === 'Processing' ? 'Still being prepared' : s === 'Failed' ? 'Preparing it failed; visitors get the original' : s;
  }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
  }
}
