import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, MediaAsset } from '../admin-api';
import { MediaApi } from '../media/media-api';

/** A file chosen for upload, waiting for the sentence it must carry. */
interface Pending { file: File; preview: string; video: boolean; alt: string }

const PAGE = 48;

/**
 * Pick one picture from the owner's library, or put a new one in it - the one control every
 * admin screen uses when a field holds a media id: a company's logo, a certificate's image, a
 * page's social card, a film facet's video.
 *
 * Collapsed it is the current choice as a small square and two buttons; opened it is the
 * library as a grid with a search on top, a switch between pictures and films when the field
 * takes both, and "Show more" while the library has more than one page - a grid that stopped at
 * the first hundred would lie about what the library holds. Choosing emits the asset; "None"
 * emits null, so the field can be cleared.
 *
 * Uploading asks for the alt text before the file goes - what is in the picture, for whoever
 * cannot see it - instead of guessing it from the file name. The upload joins the library and is
 * chosen at once: the owner who uploads a logo means that logo.
 *
 * The current choice is read by its id, once per page for every picker that shows it, so a list
 * of twenty jobs with twenty logos is not twenty reads of the library.
 */
@Component({
  selector: 'folio-media-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="picker">
      <div class="picker__current">
        @if (chosen(); as m) {
          @if (m.kind === 'Video') {
            <video class="picker__thumb" [src]="url(m)" muted preload="metadata" [attr.aria-label]="m.altText || 'Film'"></video>
          } @else {
            <img class="picker__thumb" [src]="url(m)" [alt]="m.altText || ''" />
          }
        } @else if (value()) {
          <span class="picker__thumb picker__thumb--blank" aria-hidden="true">…</span>
        } @else {
          <span class="picker__thumb picker__thumb--blank" aria-hidden="true">—</span>
        }
        <div class="actions">
          <button type="button" class="button button--quiet" (click)="toggle()" [attr.aria-expanded]="open()">{{ open() ? 'Close' : (value() ? 'Change' : 'Choose') }}</button>
          @if (value()) { <button type="button" class="button button--quiet" (click)="choose(null)">None</button> }
        </div>
      </div>

      @if (open()) {
        <div class="picker__panel">
          @if (pending(); as p) {
            <div class="picker__pending">
              @if (p.video) { <video class="picker__thumb" [src]="p.preview" muted></video> } @else { <img class="picker__thumb" [src]="p.preview" alt="" /> }
              <label class="field">
                <span class="field__label">{{ p.video ? 'What the film shows' : 'Alt text' }} <em>{{ p.video ? 'a sentence; optional' : 'what is in the picture, for whoever cannot see it; required' }}</em></span>
                <input class="input" [value]="p.alt" (input)="setAlt(asInput($event).value)" [attr.maxlength]="300" />
              </label>
              <div class="actions">
                <button type="button" class="button" (click)="upload()" [disabled]="busy() || (!p.video && !p.alt.trim())">{{ busy() ? 'Uploading…' : 'Upload and choose it' }}</button>
                <button type="button" class="button button--quiet" (click)="cancelUpload()" [disabled]="busy()">Cancel</button>
              </div>
            </div>
          } @else {
            <div class="actions">
              <label class="button button--quiet picker__upload">
                {{ uploadLabel() }}
                <input type="file" [attr.accept]="accept()" (change)="pickFile($event)" />
              </label>
              @if (kinds().length > 1) {
                <span class="actions" role="group" aria-label="Kind">
                  @for (k of kinds(); track k) {
                    <button type="button" class="button button--quiet" [attr.aria-pressed]="k === kind()" [class.picker__tab--on]="k === kind()" (click)="setKind(k)">{{ kindName(k) }}</button>
                  }
                </span>
              }
              <input class="input picker__search" type="search" placeholder="Search alt text, title or file name" [value]="query()" (input)="search(asInput($event).value)" [attr.aria-label]="'Search the library for ' + label()" maxlength="100" />
            </div>
          }
          @if (problem(); as p) {
            <p class="note note--bad" role="alert">{{ p.detail || p.title }}</p>
            @if (!items()) { <div class="actions"><button type="button" class="button button--quiet" (click)="reload()">Try again</button></div> }
          }
          @if (items(); as list) {
            <ul class="picker__grid" role="listbox" [attr.aria-label]="label()">
              @for (m of list; track m.id) {
                <li>
                  <button type="button" class="picker__item" role="option" [attr.aria-selected]="m.id === value()" [class.picker__item--on]="m.id === value()" (click)="choose(m)" [title]="m.title || m.altText || ''">
                    @if (m.kind === 'Video') {
                      <video [src]="url(m)" muted preload="metadata" [attr.aria-label]="m.altText || 'Film'"></video>
                    } @else {
                      <img [src]="url(m)" [alt]="m.altText || ''" loading="lazy" />
                    }
                  </button>
                </li>
              } @empty {
                <li class="empty">{{ query().trim() ? 'Nothing in the library matches.' : 'Nothing of this kind in the library yet. Upload the first one above.' }}</li>
              }
            </ul>
            @if (hasMore()) {
              <div class="actions"><button type="button" class="button button--quiet" (click)="more()" [disabled]="reading()">{{ reading() ? 'Reading…' : 'Show more' }}</button></div>
            }
          } @else if (!problem()) {
            <p class="note">Reading the library…</p>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .picker { display: grid; gap: var(--folio-space-2); }
    .picker__current { display: flex; align-items: center; gap: var(--folio-space-3); }
    .picker__thumb { inline-size: 48px; block-size: 48px; object-fit: cover; border-radius: var(--folio-radius-2); border: 1px solid var(--folio-border); background: var(--folio-bg); flex-shrink: 0; }
    .picker__thumb--blank { display: grid; place-items: center; color: var(--folio-text-muted); }
    .picker__panel { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .picker__pending { display: grid; gap: var(--folio-space-2); }
    .picker__upload input { display: none; }
    .picker__search { inline-size: min(18rem, 100%); }
    .picker__tab--on { border-color: var(--folio-text); }
    .picker__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(72px, 1fr)); gap: var(--folio-space-2); max-block-size: 320px; overflow: auto; }
    .picker__item { display: block; inline-size: 100%; aspect-ratio: 1; padding: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); overflow: hidden; cursor: pointer; }
    .picker__item img, .picker__item video { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .picker__item:hover { border-color: var(--folio-text); }
    .picker__item--on { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
  `
})
export class MediaPicker {
  private readonly api = inject(AdminApi);
  private readonly media = inject(MediaApi);

  /** The media id the field holds now, or null. */
  readonly value = input<string | null | undefined>(null);
  /** What the grid is for, for assistive technology: "Logo for Google". */
  readonly label = input('Choose an image');
  /** Which kinds of media the field takes: `Image`, `Video`, `Model`. Images unless named. */
  readonly kinds = input<readonly string[]>(['Image']);

  /** The asset chosen, or null when the field is cleared. */
  readonly picked = output<MediaAsset | null>();

  readonly open = signal(false);
  readonly busy = signal(false);
  readonly reading = signal(false);
  readonly problem = signal<ApiProblem | null>(null);
  readonly items = signal<MediaAsset[] | null>(null);
  readonly hasMore = signal(false);
  readonly query = signal('');
  readonly pending = signal<Pending | null>(null);
  private readonly kindChoice = signal<string | null>(null);
  private readonly current = signal<MediaAsset | null>(null);
  private page = 1;
  private searching: ReturnType<typeof setTimeout> | null = null;
  private generation = 0;

  /** The kind the grid shows: the one switched to, or the field's first. */
  readonly kind = computed(() => {
    const k = this.kindChoice();
    return k && this.kinds().includes(k) ? k : this.kinds()[0] ?? 'Image';
  });
  readonly accept = computed(() => this.kinds().map(k => k === 'Video' ? 'video/*' : k === 'Model' ? '.glb,.gltf,model/*' : 'image/*').join(','));
  readonly uploadLabel = computed(() => {
    const k = this.kinds();
    return k.length === 1 && k[0] === 'Video' ? 'Upload a new film' : k.length > 1 ? 'Upload a new file' : 'Upload a new picture';
  });
  readonly chosen = computed(() => {
    const id = this.value();
    const c = this.current();
    return id && c?.id === id ? c : null;
  });

  constructor() {
    // The current choice needs its picture even before the grid is opened, whatever page of the
    // library it is on.
    effect(() => {
      const id = this.value();
      untracked(() => { if (id && this.current()?.id !== id) void this.readOne(id); });
    });
  }

  toggle(): void {
    this.open.set(!this.open());
    if (this.open() && this.items() === null) void this.reload();
  }

  choose(m: MediaAsset | null): void {
    if (m) this.current.set(m);
    this.picked.emit(m);
    this.open.set(false);
  }

  setKind(k: string): void {
    this.kindChoice.set(k);
    void this.reload();
  }

  /** Words are typed a letter at a time; the library is asked once the typing pauses. */
  search(q: string): void {
    this.query.set(q);
    if (this.searching) clearTimeout(this.searching);
    this.searching = setTimeout(() => void this.reload(), 250);
  }

  async reload(): Promise<void> {
    this.page = 1;
    this.items.set(null);
    await this.read(false);
  }

  async more(): Promise<void> {
    this.page++;
    await this.read(true);
  }

  private async read(append: boolean): Promise<void> {
    const gen = ++this.generation;
    this.reading.set(true);
    this.problem.set(null);
    try {
      const p = await firstValueFrom(this.api.media(this.page, PAGE, { kind: this.kind(), q: this.query() }));
      if (gen !== this.generation) return;
      this.items.set(append ? [...(this.items() ?? []), ...p.items] : p.items);
      this.hasMore.set(p.hasNext);
    } catch (e) {
      if (gen === this.generation) this.problem.set(e as ApiProblem);
    } finally {
      if (gen === this.generation) this.reading.set(false);
    }
  }

  // --- uploading ------------------------------------------------------------------------------

  pickFile(e: Event): void {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.problem.set(null);
    this.pending.set({ file, preview: URL.createObjectURL(file), video: file.type.startsWith('video/'), alt: '' });
  }

  setAlt(alt: string): void { this.pending.update(p => (p ? { ...p, alt } : p)); }

  cancelUpload(): void {
    const p = this.pending();
    if (p) URL.revokeObjectURL(p.preview);
    this.pending.set(null);
  }

  async upload(): Promise<void> {
    const p = this.pending();
    if (!p) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      const asset = await firstValueFrom(this.api.upload(p.file, p.alt.trim()));
      MediaPicker.byId.set(asset.id, Promise.resolve(asset));
      this.items.update(list => [asset, ...(list ?? [])]);
      this.cancelUpload();
      this.choose(asset);
    } catch (e) {
      this.problem.set(e as ApiProblem);
    } finally {
      this.busy.set(false);
    }
  }

  url(m: MediaAsset): string {
    if (m.kind === 'Video') return this.api.mediaUrl(m.storageKey);
    const small = [...(m.variants ?? [])].sort((a, b) => (a.width ?? 0) - (b.width ?? 0))[0];
    return this.api.mediaUrl(small?.storageKey ?? m.storageKey);
  }

  kindName(k: string): string { return k === 'Video' ? 'Films' : k === 'Model' ? '3D models' : 'Pictures'; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  /** One read per asset for every picker on the page, kept for the page's life. */
  private static readonly byId = new Map<string, Promise<MediaAsset>>();

  private async readOne(id: string): Promise<void> {
    let read = MediaPicker.byId.get(id);
    if (!read) {
      read = firstValueFrom(this.media.get(id));
      MediaPicker.byId.set(id, read);
    }
    try {
      const m = await read;
      if (this.value() === id) this.current.set(m);
    } catch {
      MediaPicker.byId.delete(id);
    }
  }
}
