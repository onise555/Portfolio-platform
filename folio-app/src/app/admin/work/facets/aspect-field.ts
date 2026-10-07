import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { ASPECTS, aspectPreset } from '../../shared/content/block-words';

type Aspect = { width: number; height: number };

/**
 * A frame's shape, chosen by name - "Widescreen 16:9", "Cinema 2.39:1" - with the two numbers
 * offered only for a shape that is not on the list. Used by the film and the storyboard, which
 * store the shape as a width and a height.
 */
@Component({
  selector: 'folio-aspect-field',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  template: `
    <div class="aspect">
      <label class="field"><span class="field__label">{{ label() }} @if (required()) { <em>required</em> }</span>
        <select class="input" (change)="choose(val($event))">
          @if (!required()) { <option value="" [selected]="mode() === 'none'">Not stated</option> }
          @for (a of aspects; track a.name) { <option [value]="a.name" [selected]="mode() === a.name">{{ a.name }}</option> }
          <option value="custom" [selected]="mode() === 'custom'">Another shape…</option>
        </select></label>
      @if (mode() === 'custom') {
        <div class="row row--2">
          <label class="field"><span class="field__label">Width</span>
            <input class="input" type="number" min="1" [value]="value()?.width || ''" (change)="side('width', val($event))" /></label>
          <label class="field"><span class="field__label">Height</span>
            <input class="input" type="number" min="1" [value]="value()?.height || ''" (change)="side('height', val($event))" /></label>
        </div>
      }
    </div>
  `,
  styles: `.aspect { display: grid; gap: var(--folio-space-2); }`
})
export class AspectField {
  readonly value = input<Aspect | null | undefined>(null);
  readonly label = input('Frame');
  readonly required = input(false);
  readonly changed = output<Aspect | null>();

  readonly aspects = ASPECTS;
  /** Set when the owner asks for another shape, so the numbers stay open while they match a preset. */
  private readonly customOpen = signal(false);

  readonly mode = computed(() => {
    const v = this.value();
    if (this.customOpen()) return 'custom';
    if (!v || (!v.width && !v.height)) return this.required() ? 'custom' : 'none';
    return aspectPreset(v) ?? 'custom';
  });

  choose(name: string): void {
    if (name === 'custom') { this.customOpen.set(true); return; }
    this.customOpen.set(false);
    if (!name) { this.changed.emit(null); return; }
    const a = ASPECTS.find(x => x.name === name);
    if (a) this.changed.emit({ width: a.width, height: a.height });
  }

  side(key: 'width' | 'height', raw: string): void {
    const n = Math.trunc(Number(raw));
    const now = this.value() ?? { width: 0, height: 0 };
    const next = { ...now, [key]: Number.isFinite(n) && n > 0 ? n : 0 };
    this.changed.emit(next.width > 0 || next.height > 0 || this.required() ? next : null);
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
}
