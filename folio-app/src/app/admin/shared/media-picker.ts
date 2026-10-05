import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, MediaAsset } from '../admin-api';

/**
 * Pick one picture from the owner's library, or put a new one in it - the one control every
 * admin screen uses when a field holds a media id: a company's logo, a certificate's image, a
 * page's social card, a theme's mark.
 *
 * Collapsed it is the current choice as a small square and two buttons; opened it is the
 * library as a grid of squares with an upload at the front. Choosing emits the asset; "None"
 * emits null, so the field can be cleared. The library is read once, when first opened, and
 * an upload joins it at the front and is chosen at once - the owner who uploads a logo means
 * that logo. Only images are offered unless the field says otherwise: a logo is never a film,
 * but a film facet's video is, and a generation step's output can be either; `kinds` names
 * which, and a film is shown by its first frame.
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
          <span class="picker__thumb picker__thumb--blank" aria-hidden="true">?</span>
        } @else {
          <span class="picker__thumb picker__thumb--blank" aria-hidden="true">—</span>
        }
        <div class="actions">
          <button type="button" class="button button--quiet" (click)="toggle()">{{ open() ? 'Close' : (value() ? 'Change' : 'Choose') }}</button>
          @if (value()) { <button type="button" class="button button--quiet" (click)="choose(null)">None</button> }
        </div>
      </div>

      @if (open()) {
        <div class="picker__panel">
          <label class="picker__upload">
            <input type="file" [attr.accept]="accept()" (change)="upload($event)" [disabled]="busy()" />
            <span>{{ busy() ? 'Uploading…' : uploadLabel() }}</span>
          </label>
          @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p.detail || p.title }}</p> }
          @if (library() === null) {
            <p class="note">Reading the library…</p>
          } @else {
            <ul class="picker__grid" role="listbox" [attr.aria-label]="label()">
              @for (m of images(); track m.id) {
                <li>
                  <button type="button" class="picker__item" role="option" [attr.aria-selected]="m.id === value()" [class.picker__item--on]="m.id === value()" (click)="choose(m)" [title]="m.altText || ''">
                    @if (m.kind === 'Video') {
                      <video [src]="url(m)" muted preload="metadata" [attr.aria-label]="m.altText || 'Film'"></video>
                    } @else {
                      <img [src]="url(m)" [alt]="m.altText || ''" loading="lazy" />
                    }
                  </button>
                </li>
              } @empty {
                <li class="empty">Nothing of this kind in the library yet. Upload the first one above.</li>
              }
            </ul>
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
    .picker__upload { display: inline-flex; align-items: center; gap: var(--folio-space-2); font-size: var(--folio-step--1); cursor: pointer; }
    .picker__upload input { font: inherit; }
    .picker__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(72px, 1fr)); gap: var(--folio-space-2); max-block-size: 320px; overflow: auto; }
    .picker__item { display: block; inline-size: 100%; aspect-ratio: 1; padding: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); overflow: hidden; cursor: pointer; }
    .picker__item img, .picker__item video { inline-size: 100%; block-size: 100%; object-fit: cover; display: block; }
    .picker__item:hover { border-color: var(--folio-text); }
    .picker__item--on { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
  `
})
export class MediaPicker {
  private readonly api = inject(AdminApi);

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
  readonly problem = signal<ApiProblem | null>(null);
  readonly library = signal<MediaAsset[] | null>(null);

  readonly images = computed(() => { const k = this.kinds(); return (this.library() ?? []).filter(m => k.includes(m.kind)); });
  readonly accept = computed(() => this.kinds().map(k => k === 'Video' ? 'video/*' : k === 'Model' ? '.glb,.gltf,model/*' : 'image/*').join(','));
  readonly uploadLabel = computed(() => {
    const k = this.kinds();
    return k.length === 1 && k[0] === 'Video' ? 'Upload a new film' : k.length > 1 ? 'Upload a new file' : 'Upload a new image';
  });
  readonly chosen = computed(() => {
    const id = this.value();
    return id ? (this.library() ?? []).find(m => m.id === id) ?? null : null;
  });

  constructor() {
    // The current choice needs its picture even before the grid is opened.
    queueMicrotask(() => { if (this.value()) void this.load(); });
  }

  toggle(): void {
    this.open.set(!this.open());
    if (this.open() && this.library() === null) void this.load();
  }

  choose(m: MediaAsset | null): void {
    this.picked.emit(m);
    this.open.set(false);
  }

  async upload(e: Event): Promise<void> {
    const file = (e.target as HTMLInputElement).files?.[0];
    if (!file) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      const alt = file.name.replace(/\.[a-z0-9]+$/i, '').replace(/[-_]+/g, ' ');
      const asset = await firstValueFrom(this.api.upload(file, alt));
      this.library.set([asset, ...(this.library() ?? [])]);
      const cached = MediaPicker.shared;
      if (cached) MediaPicker.shared = { at: cached.at, items: cached.items.then(all => [asset, ...all]) };
      this.choose(asset);
    } catch (p) {
      this.problem.set(p as ApiProblem);
    } finally {
      this.busy.set(false);
      (e.target as HTMLInputElement).value = '';
    }
  }

  url(m: MediaAsset): string {
    if (m.kind === 'Video') return this.api.mediaUrl(m.storageKey);
    const small = [...(m.variants ?? [])].sort((a, b) => (a.width ?? 0) - (b.width ?? 0))[0];
    return this.api.mediaUrl(small?.storageKey ?? m.storageKey);
  }

  /**
   * One read of the library for every picker on the page - a list of twenty jobs, each with a
   * logo, is twenty pickers and must not be twenty requests. Kept for a minute; an upload adds
   * to it in place.
   */
  private static shared: { at: number; items: Promise<MediaAsset[]> } | null = null;

  private async load(): Promise<void> {
    const fresh = MediaPicker.shared !== null && Date.now() - MediaPicker.shared.at < 60_000;
    if (!fresh) MediaPicker.shared = { at: Date.now(), items: firstValueFrom(this.api.media(1, 200)).then(p => p.items) };
    try {
      this.library.set([...(await MediaPicker.shared!.items)]);
    } catch (p) {
      MediaPicker.shared = null;
      this.problem.set(p as ApiProblem);
      this.library.set([]);
    }
  }
}
