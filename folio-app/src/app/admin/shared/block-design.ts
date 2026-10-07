import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { components } from '../../core/api/schema';
import { AdminEnums } from './enums';
import { CompositionPreview } from './composition/composition-preview';
import { LensSpecForm } from './composition/lens-spec-form';
import { MotionSpecForm } from './composition/motion-spec-form';
import { SaveAsPreset } from './composition/save-as-preset';
import { LensSpec, MotionSpec, StyleSpec, motionSummary, styleSummary } from './composition/spec-kit';
import { StyleSpecForm } from './composition/style-spec-form';

type Style = components['schemas']['BlockStyleDto'];
type Block = components['schemas']['BlockDto'];

const VARIANTS = ['Default', 'Wide', 'Inset', 'SplitLeft', 'SplitRight'] as const;
const EMPHASES = ['Normal', 'Muted', 'Strong'] as const;

const VARIANT_NAMES: Record<string, string> = {
  Default: 'Reading column', Wide: 'Wide', Inset: 'Inset', SplitLeft: 'Split, left', SplitRight: 'Split, right'
};

const PLAIN: Style = { variant: 'Default', emphasis: 'Normal', fullBleed: false, motion: null, overrides: null, lens: null };

/**
 * A block's design: how wide it sits, how loud it is, whether it runs edge to edge, who it is
 * shown to, and - for the owner who wants them - its own motion and style overrides. The API
 * has carried a style on every block since `BlockStyleDto` reached the contract, and the case
 * study renders all of it.
 *
 * Used inside both block editors, the case study's and a page's. It never saves: it emits the
 * whole style on every change and the editor holding the list decides when the list goes out.
 * Motion and overrides are the shared composition forms, folded until wanted; "None" in either
 * takes it off with the next save, the same as everywhere a design part can be cleared. A
 * block's motion plays on the block itself, so there is no stagger to offer.
 */
@Component({
  selector: 'folio-block-design',
  imports: [CompositionPreview, LensSpecForm, MotionSpecForm, StyleSpecForm, SaveAsPreset],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', './composition/composition.css'],
  template: `
    <details class="design" [open]="open()" (toggle)="open.set(asDetails($event).open)">
      <summary>Design @if (summary(); as s) { <span class="note">{{ s }}</span> }</summary>
      <div class="design__body">
        <div class="row row--3">
          <label class="field"><span class="field__label">Width</span>
            <select class="input" (change)="patch({ variant: value($event) })" [disabled]="disabled()">
              @for (v of variants(); track v) { <option [value]="v" [selected]="v === current().variant">{{ variantName(v) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Emphasis</span>
            <select class="input" (change)="patch({ emphasis: value($event) })" [disabled]="disabled()">
              @for (e of emphases(); track e) { <option [value]="e" [selected]="e === current().emphasis">{{ e }}</option> }
            </select></label>
          <label class="check"><input type="checkbox" [checked]="current().fullBleed" (change)="patch({ fullBleed: checked($event) })" [disabled]="disabled()" /> Edge to edge</label>
        </div>

        <folio-lens-spec-form [spec]="current().lens ?? null" (specChange)="setLens($event)" [disabled]="disabled()"
          emphasisLabel="Emphasis under those lenses" emphasisNone="As above" />

        <details class="spec__disclose">
          <summary class="field__label">Motion <em>{{ motionLine() }}</em></summary>
          <div class="spec spec__nested">
            <folio-motion-spec-form [spec]="current().motion ?? null" (specChange)="setMotion($event)" [staggerable]="false" [disabled]="disabled()"
              noneText="No motion: the block rests where it is drawn." addText="Give the block motion" />
            <folio-save-as-preset kind="Motion" [spec]="current().motion" [disabled]="disabled()" />
          </div>
        </details>

        <details class="spec__disclose">
          <summary class="field__label">Style overrides <em>{{ styleLine() }}</em></summary>
          <div class="spec spec__nested">
            <folio-style-spec-form [spec]="current().overrides ?? null" (specChange)="setOverrides($event)" [disabled]="disabled()"
              noneText="No overrides: the block takes the theme's style." addText="Override the style" />
            <folio-save-as-preset kind="Style" [spec]="current().overrides" [disabled]="disabled()" />
          </div>
        </details>

        <div class="actions">
          <button class="button button--quiet" type="button" (click)="previewing.set(!previewing())" [attr.aria-expanded]="previewing()">{{ previewing() ? 'Hide the preview' : 'Preview the block' }}</button>
          @if (customised()) { <button class="button button--quiet" type="button" (click)="reset()" [disabled]="disabled()">Back to the plain design</button> }
        </div>
        @if (previewing()) { <folio-composition-preview [blocks]="previewBlocks()" /> }
      </div>
    </details>
  `,
  styles: `
    .design { border-block-start: 1px solid var(--folio-border); padding-block-start: var(--folio-space-2); }
    .design > summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; gap: var(--folio-space-2); font-weight: 500; }
    .design__body { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-2); }
  `
})
export class BlockDesign {
  private readonly enums = inject(AdminEnums);

  readonly style = input<Style | null | undefined>(null);
  readonly disabled = input(false);
  /** The whole style after every change; null when it is back to the plain one. */
  readonly changed = output<Style | null>();

  /** The block being designed, for the preview; without it the preview shows a paragraph of sample text. */
  readonly block = input<Block | null>(null);

  readonly open = signal(false);
  readonly previewing = signal(false);

  readonly variants = computed(() => this.enums.values('BlockVariant', VARIANTS));
  readonly emphases = computed(() => this.enums.values('Emphasis', EMPHASES));

  readonly current = computed<Style>(() => ({ ...PLAIN, ...(this.style() ?? {}) }));
  readonly visibleTo = computed(() => this.current().lens?.visibleTo ?? []);
  readonly motionLine = computed(() => motionSummary(this.current().motion));
  readonly styleLine = computed(() => styleSummary(this.current().overrides));

  readonly customised = computed(() => {
    const s = this.current();
    return s.variant !== 'Default' || s.emphasis !== 'Normal' || s.fullBleed || !!s.motion || !!s.overrides
      || this.visibleTo().length > 0 || !!s.lens?.emphasis;
  });

  /** What is set, in a line, so a closed panel still says the block is not plain. */
  readonly summary = computed(() => {
    if (!this.customised()) return null;
    const s = this.current();
    const parts = [
      s.variant !== 'Default' ? this.variantName(s.variant) : null,
      s.emphasis !== 'Normal' ? s.emphasis : null,
      s.fullBleed ? 'edge to edge' : null,
      this.visibleTo().length ? `for ${this.visibleTo().join(', ')}` : null,
      s.motion ? 'motion' : null,
      s.overrides ? 'overrides' : null
    ].filter(Boolean);
    return parts.join(' · ');
  });

  /** The block with this design, as the case study would draw it. */
  readonly previewBlocks = computed<Block[]>(() => {
    const b = this.block() ?? {
      type: 'RichText', scrollReveal: false, interactive: false,
      markdown: 'A paragraph of sample text, drawn with this design: the width, the emphasis, the motion and the style overrides above.'
    };
    return [{ ...b, style: this.current() }];
  });

  variantName(v: string): string { return VARIANT_NAMES[v] ?? v; }

  patch(change: Partial<Style>): void {
    this.emit({ ...this.current(), ...change });
  }

  setMotion(motion: MotionSpec | null): void { this.patch({ motion }); }
  setOverrides(overrides: StyleSpec | null): void { this.patch({ overrides }); }
  setLens(lens: LensSpec | null): void { this.patch({ lens }); }

  reset(): void {
    this.emit(PLAIN);
  }

  private emit(s: Style): void {
    const plain = s.variant === 'Default' && s.emphasis === 'Normal' && !s.fullBleed && !s.motion && !s.overrides && !s.lens;
    this.changed.emit(plain ? null : s);
  }

  value(e: Event): string { return (e.target as HTMLInputElement).value; }
  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }
  asDetails(e: Event): HTMLDetailsElement { return e.target as HTMLDetailsElement; }
}
