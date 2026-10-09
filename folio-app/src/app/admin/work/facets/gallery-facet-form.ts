import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import type { MediaAsset } from '../../admin-api';
import { MediaPicker } from '../../shared/media-picker';
import { FACET_STYLES } from './facet-styles';
import { FACET_LIMITS, FACET_VOCAB, GalleryFacet, GalleryItemDto, moved, textOf, valueOf } from './facets-api';

/**
 * A gallery: images from the library, in order, each with an optional caption, and how they are
 * laid out - grid, masonry or carousel, the three the domain allows; none leaves it to the
 * section's own layout. Each image appears once, and the library offers the ones already in the
 * gallery as chosen rather than letting them in twice.
 */
@Component({
  selector: 'folio-gallery-facet-form',
  imports: [MediaPicker, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES,
  template: `
    <label class="field" style="max-inline-size: 20rem"><span class="field__label">Layout</span>
      <select class="input" (change)="patch({ layout: raw($event) || null })">
        <option value="" [selected]="!value().layout">The section decides</option>
        @for (l of vocab.galleryLayouts; track l) { <option [value]="l" [selected]="l === value().layout">{{ l }}</option> }
      </select></label>

    <h4 class="sub">Images <span class="note count">{{ items().length }}; at least one, at most {{ limits.items }}</span></h4>
    <ol class="rows">
      @for (it of items(); track it.mediaId; let i = $index) {
        <li class="rowcard">
          <div class="rowcard__bar">
            <p class="rowcard__n">{{ i + 1 }}.</p>
            <span class="actions">
              <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="i === 0" aria-label="Move up"><folio-icon name="chevron-up" /></button>
              <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="i === items().length - 1" aria-label="Move down"><folio-icon name="chevron-down" /></button>
              <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="remove(i)" aria-label="Remove"><folio-icon name="trash" /></button>
            </span>
          </div>
          <div class="row row--2">
            <folio-media-picker [value]="it.mediaId" [label]="'Image ' + (i + 1)" (picked)="replace(i, $event)" />
            <label class="field"><span class="field__label">Caption <em>up to {{ limits.caption }}</em></span>
              <input class="input" [attr.maxlength]="limits.caption" [value]="it.caption ?? ''" (change)="set(i, { caption: text($event) })" /></label>
          </div>
        </li>
      }
    </ol>
    @if (duplicate()) { <p class="note note--bad">That image is already in the gallery.</p> }
    <div class="field">
      <span class="field__label">Add an image</span>
      @if (items().length < limits.items) {
        <folio-media-picker [value]="null" label="Add to the gallery" (picked)="add($event)" />
      } @else {
        <p class="note">The gallery is full.</p>
      }
    </div>
  `
})
export class GalleryFacetForm {
  readonly value = input.required<GalleryFacet>();
  readonly changed = output<GalleryFacet>();

  readonly vocab = FACET_VOCAB;
  readonly limits = FACET_LIMITS.gallery;
  readonly raw = valueOf;
  readonly text = textOf;

  readonly items = computed(() => this.value().items);
  /** Set when the owner picks an image already in the list; cleared by the next change. */
  readonly duplicate = signal(false);

  patch(change: Partial<GalleryFacet>): void { this.duplicate.set(false); this.changed.emit({ ...this.value(), ...change }); }

  add(m: MediaAsset | null): void {
    if (!m) return;
    if (this.items().some(i => i.mediaId === m.id)) { this.duplicate.set(true); return; }
    this.patch({ items: [...this.items(), { order: this.items().length, mediaId: m.id, caption: m.altText ?? null }] });
  }
  replace(i: number, m: MediaAsset | null): void {
    if (!m) { this.remove(i); return; }
    if (this.items().some((x, j) => j !== i && x.mediaId === m.id)) { this.duplicate.set(true); return; }
    this.set(i, { mediaId: m.id });
  }
  set(i: number, change: Partial<GalleryItemDto>): void { this.patch({ items: this.items().map((x, j) => (j === i ? { ...x, ...change } : x)) }); }
  remove(i: number): void { this.patch({ items: this.items().filter((_, j) => j !== i) }); }
  move(i: number, by: number): void { this.patch({ items: moved(this.items(), i, by) }); }
}
