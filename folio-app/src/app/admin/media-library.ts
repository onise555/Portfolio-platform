import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { AdminApi, MediaAsset } from './admin-api';
import { AdminEnums } from './shared/enums';

/** One file waiting to go up, with the alt text it must carry. */
interface Pending { file: File; alt: string; preview: string; status: 'waiting' | 'sending' | 'done' | 'failed'; note: string }

/**
 * The media library: every picture and film the owner has uploaded, and the way to add more.
 *
 * Upload takes several files at once, but each needs its alt text before it goes - the API
 * refuses an image without one, and this is the right place to be refused: at the desk, not
 * on the page. Choose an asset to read its facts, correct the alt text (or ask the model for a
 * sentence to correct), click on the picture to say where the subject is so every crop keeps
 * it, or delete it - which the API refuses with a count while a page still shows it, and which
 * asks twice. The whole record - renditions, usage, filing, licence - is one click further, on
 * the asset's own page; collections and registering a file already in storage are beside it.
 */
@Component({
  selector: 'folio-admin-media',
  imports: [DecimalPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Media</h1>
          <p class="screen__lead">{{ total() }} {{ words() || kind() ? 'matching' : '' }} assets. Covers, block pictures, posters, films: everything a page can show starts here.</p>
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/media/collections">Collections</a>
          <a class="button button--quiet" routerLink="/admin/media/register">Register a stored file</a>
          <label class="button">
            Choose files
            <input type="file" accept="image/*,video/*" multiple hidden (change)="pick($event)" />
          </label>
        </div>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      <div class="actions" role="search">
        <input class="input" type="search" placeholder="Words in the alt text, title or file name" aria-label="Search the library"
               [value]="words()" (input)="search(asInput($event).value)" maxlength="100" style="inline-size: min(24rem, 100%)" />
        <select class="input" style="inline-size:auto" aria-label="Kind" (change)="kind.set(asInput($event).value); load()">
          <option value="" [selected]="!kind()">Every kind</option>
          @for (k of kinds; track k) { <option [value]="k" [selected]="k === kind()">{{ k }}</option> }
        </select>
      </div>

      @if (pending().length) {
        <section class="panel">
          <h2 class="panel__title">Ready to upload</h2>
          <p class="note">Every picture needs a sentence of alt text - what is in it, for whoever cannot see it. Nothing goes up without one.</p>
          @for (p of pending(); track p.file.name; let i = $index) {
            <div class="pending">
              <img class="pending__thumb" [src]="p.preview" alt="" />
              <label class="field">
                <span class="field__label">{{ p.file.name }} <em>{{ p.file.size / 1024 | number: '1.0-0' }} KB</em></span>
                <input class="input" [value]="p.alt" (input)="setAlt(i, asInput($event).value)" placeholder="What is in the picture" [disabled]="p.status !== 'waiting' && p.status !== 'failed'" />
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
            <button class="button" type="button" (click)="uploadAll()" [disabled]="!canUpload() || busy()">Upload {{ waiting().length }} {{ waiting().length === 1 ? 'file' : 'files' }}</button>
          </div>
        </section>
      }

      <div class="library">
        <div class="grid">
          @for (m of items(); track m.id) {
            <button type="button" class="tile" [class.tile--on]="chosen()?.id === m.id" [class.tile--failed]="m.status === 'Failed'" (click)="choose(m)" [attr.aria-label]="m.altText || m.storageKey">
              @if (m.kind === 'Video') {
                <video [src]="url(m.storageKey)" muted preload="metadata"></video>
              } @else {
                <img [src]="url(m.storageKey)" [alt]="m.altText ?? ''" loading="lazy" />
              }
            </button>
          } @empty {
            @if (loaded()) { <p class="empty">Nothing uploaded yet.</p> } @else { <p class="empty">Loading…</p> }
          }
        </div>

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
              <div><dt>State</dt><dd>{{ m.status }}@if (m.statusReason) { - {{ m.statusReason }} }</dd></div>
              <div><dt>Kind</dt><dd>{{ m.kind }}@if (m.contentType) {, {{ m.contentType }}}</dd></div>
              @if (m.width && m.height) { <div><dt>Size</dt><dd>{{ m.width }} × {{ m.height }}</dd></div> }
              @if (m.bytes) { <div><dt>Bytes</dt><dd>{{ m.bytes / 1024 | number: '1.0-0' }} KB</dd></div> }
              @if (m.variants.length) { <div><dt>Renditions</dt><dd>{{ m.variants.length }}</dd></div> }
              <div><dt>Address</dt><dd class="detail__key">{{ url(m.storageKey) }}</dd></div>
            </dl>
            <label class="field">
              <span class="field__label">Alt text</span>
              <textarea class="input input--area" rows="3" [value]="alt()" (input)="alt.set(asInput($event).value)"></textarea>
            </label>
            <div class="actions">
              <button class="button" type="button" (click)="saveAlt(m)" [disabled]="busy() || alt() === (m.altText ?? '')">Save alt text</button>
              <button class="button button--quiet" type="button" (click)="suggest(m)" [disabled]="busy()">Suggest a sentence</button>
              <a class="button button--quiet" [routerLink]="['/admin/media', m.id]">Everything about it</a>
            </div>
            <div class="actions">
              @if (confirmDelete()) {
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
    .pending { display: grid; grid-template-columns: 4rem minmax(0, 1fr) auto auto; gap: var(--folio-space-3); align-items: center; }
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
  private searching: ReturnType<typeof setTimeout> | null = null;
  get kinds() { return this.enums.values('MediaKind', ['Image', 'Video', 'Model']); }

  /** Words are typed a letter at a time; the library is asked once the typing pauses. */
  search(value: string): void {
    this.words.set(value);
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
  readonly canUpload = computed(() => this.waiting().length > 0 && this.waiting().every(p => p.alt.trim().length > 0));

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    try {
      const page = await firstValueFrom(this.api.media(1, 200, { kind: this.kind() || null, q: this.words() }));
      this.items.set(page.items);
      this.total.set(page.totalCount);
    } catch (e) {
      this.fail(e);
    } finally {
      this.loaded.set(true);
    }
  }

  // --- uploading ------------------------------------------------------------------------------

  pick(e: Event): void {
    const input = e.target as HTMLInputElement;
    const files = [...(input.files ?? [])];
    this.pending.update(p => [
      ...p,
      ...files.map(file => ({ file, alt: '', preview: URL.createObjectURL(file), status: 'waiting' as const, note: '' }))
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
    if (up) this.ok(up === 1 ? 'One file is up.' : `${up} files are up.`);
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
      await firstValueFrom(this.api.updateMedia(m.id, this.alt().trim()));
      this.patch(m.id, { altText: this.alt().trim() });
      this.ok('Alt text saved.');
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
      await firstValueFrom(this.api.setFraming(m.id, x, y));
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
