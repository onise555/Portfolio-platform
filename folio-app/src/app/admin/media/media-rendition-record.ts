import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminEnums } from '../shared/enums';
import { MEDIA_LIMITS, MediaApi, MediaAsset, MediaVariant, VARIANT_FORMATS } from './media-api';

/**
 * The rendition record of one asset - its content type, weight, length and the variants the
 * resizer wrote, each by its storage key - for the day the resizer's account has to be corrected
 * by hand (`PUT media/{id}/rendition`).
 *
 * This is a repair tool, not an owner's form: it asks for storage keys and content types, which
 * the owner never types anywhere else. It was taken off the asset's page for that reason and is
 * kept here, whole, to be mounted on a System screen for whoever maintains the installation.
 */
@Component({
  selector: 'folio-media-rendition-record',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Rendition record</h2>
      <p class="note">What the uploader measured and the resizer wrote. Correct it only when the files in storage say otherwise.</p>
      <div class="row row--3">
        <label class="field"><span class="field__label">Content type</span>
          <input class="input input--mono" [attr.maxlength]="limits.contentType" [value]="rendition().contentType" (input)="setRendition('contentType', val($event))" placeholder="image/png" /></label>
        <label class="field"><span class="field__label">Bytes</span>
          <input class="input" type="number" min="1" [value]="rendition().bytes" (input)="setRendition('bytes', val($event))" /></label>
        <label class="field"><span class="field__label">Duration <em>ms, films only</em></span>
          <input class="input" type="number" min="1" [value]="rendition().durationMs" (input)="setRendition('durationMs', val($event))" /></label>
      </div>
      <h3 class="sub">Variants <span class="note">at most {{ limits.variants }}</span></h3>
      @for (v of variants(); track $index; let i = $index) {
        <div class="variant">
          <select class="input" (change)="setVariant(i, { format: val($event) })" [attr.aria-label]="'Format of variant ' + (i + 1)">
            @for (f of formats; track f) { <option [value]="f" [selected]="f === v.format">{{ f }}</option> }
          </select>
          <input class="input" type="number" min="1" [attr.max]="limits.variantWidthMax" [value]="v.width" (input)="setVariant(i, { width: num(val($event)) ?? 0 })" [attr.aria-label]="'Width of variant ' + (i + 1)" placeholder="width" />
          <input class="input input--mono" [value]="v.storageKey" (input)="setVariant(i, { storageKey: val($event) })" [attr.aria-label]="'Storage key of variant ' + (i + 1)" />
          <input class="input" type="number" min="1" [value]="v.bytes" (input)="setVariant(i, { bytes: num(val($event)) ?? 0 })" [attr.aria-label]="'Bytes of variant ' + (i + 1)" placeholder="bytes" />
          <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeVariant(i)" aria-label="Remove"><folio-icon name="trash" /></button>
        </div>
      }
      <div class="actions"><button class="button button--quiet" type="button" (click)="addVariant()" [disabled]="variants().length >= limits.variants">Add a variant</button></div>
      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      <div class="actions"><button class="button" type="button" (click)="save()" [disabled]="busy()">Save the rendition record</button></div>
    </section>
  `,
  styles: `
    .sub { margin: 0; font-size: var(--folio-step-0); font-weight: 500; }
    .variant { display: grid; gap: var(--folio-space-2); grid-template-columns: 1fr; }
    @media (min-width: 900px) { .variant { grid-template-columns: 7rem 7rem minmax(0, 1fr) 8rem auto; align-items: center; } }
  `
})
export class MediaRenditionRecord {
  private readonly api = inject(MediaApi);
  private readonly enums = inject(AdminEnums);

  readonly asset = input.required<MediaAsset>();
  readonly saved = output<void>();

  readonly limits = MEDIA_LIMITS;
  get formats() { return this.enums.values('MediaVariantFormat', VARIANT_FORMATS); }

  readonly rendition = signal({ contentType: '', bytes: '', durationMs: '' });
  readonly variants = signal<MediaVariant[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    effect(() => {
      const m = this.asset();
      untracked(() => {
        this.rendition.set({ contentType: m.contentType ?? '', bytes: m.bytes ? String(m.bytes) : '', durationMs: m.durationMs ? String(m.durationMs) : '' });
        this.variants.set(m.variants.map(v => ({ ...v })));
      });
    });
  }

  setRendition(key: 'contentType' | 'bytes' | 'durationMs', value: string): void { this.rendition.update(r => ({ ...r, [key]: value })); }
  setVariant(i: number, change: Partial<MediaVariant>): void { this.variants.update(l => l.map((v, j) => (j === i ? { ...v, ...change } : v))); }
  addVariant(): void { this.variants.update(l => [...l, { format: 'Avif', width: 0, storageKey: '', bytes: 0 }]); }
  removeVariant(i: number): void { this.variants.update(l => l.filter((_, j) => j !== i)); }

  async save(): Promise<void> {
    const r = this.rendition();
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.setRendition(this.asset().id, {
        contentType: r.contentType.trim() || null,
        bytes: this.num(r.bytes),
        durationMs: this.num(r.durationMs),
        variants: this.variants().map(v => ({ ...v, storageKey: v.storageKey.trim() }))
      }));
      this.note.set({ text: 'The rendition record is saved.', bad: false });
      this.saved.emit();
    } catch (e) {
      const p = (e ?? {}) as { detail?: string | null; title?: string };
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally {
      this.busy.set(false);
    }
  }

  num(v: string): number | null { const n = Number(v); return v.trim() && Number.isFinite(n) ? Math.trunc(n) : null; }
  val(e: Event): string { return (e.target as HTMLInputElement).value; }
}
