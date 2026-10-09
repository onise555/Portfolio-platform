import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { MEDIA_KINDS, MEDIA_LIMITS, MediaApi } from './media-api';
import { AdminEnums } from '../shared/enums';

import { SectionTabs } from '../shared/section-tabs';
/**
 * Registering a file that is already in storage - a film too large for the upload, copied to the
 * server by other means - so the library knows it and pages can use it. Nothing is uploaded here:
 * the file must already be at the address given, under the media root.
 *
 * What the API records about it - kind, size, length, weight, type - is read from a local copy
 * when the owner picks one, the same file: the browser measures it and fills the form, so the
 * numbers are the file's rather than somebody's guess. A picture still needs its alt text; the
 * API refuses one without, and so does this form.
 */
@Component({
  selector: 'folio-admin-media-register',
  imports: [SectionTabs, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Register a stored file</h1>
          <p class="screen__lead">For a file already on the server's media storage. To add a file from this computer, upload it in the library.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/media">The library</a>
      </header>
      <folio-admin-tabs />

      <form class="panel" (submit)="$event.preventDefault(); register()">
        <label class="field"><span class="field__label">Measure a local copy <em>optional: fills kind, size, length, weight and type from the same file</em></span>
          <input class="input" type="file" accept="image/*,video/*,.glb,.gltf" (change)="measure($event)" /></label>

        <div class="row row--3">
          <label class="field"><span class="field__label">Where it is <em>its path under the media root</em></span>
            <input class="input input--mono" required [value]="storageKey()" (input)="storageKey.set(asInput($event).value)" placeholder="films/rooftop-cut.mp4" spellcheck="false" /></label>
          <label class="field"><span class="field__label">Kind</span>
            <select class="input" (change)="kind.set(asSelect($event).value)">
              @for (k of kinds; track k) { <option [value]="k" [selected]="k === kind()">{{ k }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Type</span>
            <input class="input input--mono" [attr.maxlength]="limits.contentType" [value]="contentType()" (input)="contentType.set(asInput($event).value)" placeholder="video/mp4" /></label>
        </div>

        <label class="field"><span class="field__label">Alt text <em>{{ kind() === 'Image' ? 'required for a picture' : 'what it shows' }}</em></span>
          <input class="input" [value]="alt()" (input)="alt.set(asInput($event).value)" /></label>

        <div class="row row--3">
          <label class="field"><span class="field__label">Width</span><input class="input" type="number" min="1" [value]="width()" (input)="width.set(asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Height</span><input class="input" type="number" min="1" [value]="height()" (input)="height.set(asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Bytes</span><input class="input" type="number" min="1" [value]="bytes()" (input)="bytes.set(asInput($event).value)" /></label>
        </div>
        @if (kind() === 'Video') {
          <label class="field" style="max-inline-size: 16rem"><span class="field__label">Runs for <em>milliseconds</em></span>
            <input class="input" type="number" min="1" [value]="duration()" (input)="duration.set(asInput($event).value)" /></label>
        }

        @if (measured(); as m) { <p class="note note--ok">{{ m }}</p> }
        @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
        <div class="actions">
          <button class="button" type="submit" [disabled]="busy() || !ready()">Register it</button>
        </div>
      </form>
    </div>
  `
})
export class MediaRegister {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(MediaApi);
  private readonly router = inject(Router);

  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('MediaKind', MEDIA_KINDS); }
  readonly limits = MEDIA_LIMITS;

  readonly storageKey = signal('');
  readonly kind = signal<string>('Video');
  readonly contentType = signal('');
  readonly alt = signal('');
  readonly width = signal('');
  readonly height = signal('');
  readonly bytes = signal('');
  readonly duration = signal('');
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  readonly measured = signal<string | null>(null);

  readonly ready = computed(() => this.storageKey().trim().length > 0 && (this.kind() !== 'Image' || this.alt().trim().length > 0));

  async measure(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.problem.set(null);
    this.bytes.set(String(file.size));
    this.contentType.set(file.type);
    const kind = file.type.startsWith('video/') ? 'Video' : file.type.startsWith('image/') ? 'Image' : 'Model';
    this.kind.set(kind);
    if (!this.storageKey()) this.storageKey.set(file.name);
    if (!this.alt()) this.alt.set(file.name.replace(/\.[a-z0-9]+$/i, '').replace(/[-_]+/g, ' '));

    const url = URL.createObjectURL(file);
    try {
      if (kind === 'Image') {
        const img = await load<HTMLImageElement>(url, () => new Image(), 'load');
        this.width.set(String(img.naturalWidth));
        this.height.set(String(img.naturalHeight));
        this.measured.set(`Measured: ${img.naturalWidth} × ${img.naturalHeight}, ${Math.round(file.size / 1024)} KB.`);
      } else if (kind === 'Video') {
        const video = await load<HTMLVideoElement>(url, () => { const v = document.createElement('video'); v.preload = 'metadata'; return v; }, 'loadedmetadata');
        this.width.set(String(video.videoWidth));
        this.height.set(String(video.videoHeight));
        this.duration.set(String(Math.round(video.duration * 1000)));
        this.measured.set(`Measured: ${video.videoWidth} × ${video.videoHeight}, ${Math.round(video.duration)} s, ${Math.round(file.size / 1048576)} MB.`);
      } else {
        this.measured.set(`Measured: ${Math.round(file.size / 1024)} KB.`);
      }
    } catch {
      this.measured.set(`This browser could not open it to measure; the weight and type are filled in.`);
    } finally {
      URL.revokeObjectURL(url);
      input.value = '';
    }
  }

  async register(): Promise<void> {
    if (!this.ready()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      const id = await firstValueFrom(this.api.create({
        kind: this.kind(),
        storageKey: this.storageKey().trim(),
        altText: this.alt().trim() || null,
        width: num(this.width()),
        height: num(this.height()),
        durationMs: this.kind() === 'Video' ? num(this.duration()) : null,
        bytes: num(this.bytes()),
        contentType: this.contentType().trim() || null
      }));
      await this.router.navigate(['/admin/media', id]);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.detail || p.title || 'The file could not be registered.');
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}

function num(v: string): number | null { const n = Number(v); return v.trim() && Number.isFinite(n) && n > 0 ? Math.trunc(n) : null; }

/** An element pointed at a local file, resolved once the browser has read enough of it. */
function load<T extends HTMLImageElement | HTMLVideoElement>(url: string, make: () => T, event: string): Promise<T> {
  return new Promise((resolve, reject) => {
    const el = make();
    el.addEventListener(event, () => resolve(el), { once: true });
    el.addEventListener('error', () => reject(new Error('unreadable')), { once: true });
    el.src = url;
  });
}
