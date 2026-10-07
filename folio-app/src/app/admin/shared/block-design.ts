import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { components } from '../../core/api/schema';
import { AdminEnums } from './enums';

type Style = components['schemas']['BlockStyleDto'];
type Json = 'motion' | 'overrides';

const VARIANTS = ['Default', 'Wide', 'Inset', 'SplitLeft', 'SplitRight'] as const;
const EMPHASES = ['Normal', 'Muted', 'Strong'] as const;
const LENSES = ['None', 'Recruiter', 'Engineer', 'Client'] as const;

const VARIANT_NAMES: Record<string, string> = {
  Default: 'Reading column', Wide: 'Wide', Inset: 'Inset', SplitLeft: 'Split, left', SplitRight: 'Split, right'
};

const PLAIN: Style = { variant: 'Default', emphasis: 'Normal', fullBleed: false, motion: null, overrides: null, lens: null };

/**
 * A block's design: how wide it sits, how loud it is, whether it runs edge to edge, who it is
 * shown to, and - for the owner who wants them - its own motion and style overrides. The API
 * has carried a style on every block since `BlockStyleDto` reached the contract, and the case
 * study renders all of it; no screen could set any of it, so every block was the default.
 *
 * Used inside both block editors, the case study's and a page's. It never saves: it emits the
 * whole style on every change and the editor holding the list decides when the list goes out.
 * Motion and overrides are JSON in the shape the composition schema documents, as the section
 * editor takes them; the API validates them, including the reduced-motion rule.
 */
@Component({
  selector: 'folio-block-design',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <details class="design" [open]="open()" (toggle)="open.set(asDetails($event).open)">
      <summary>Design @if (summary(); as s) { <span class="note">{{ s }}</span> }</summary>
      <div class="design__body">
        <div class="row row--3">
          <label class="field"><span class="field__label">Width</span>
            <select class="input" [value]="current().variant" (change)="patch({ variant: value($event) })" [disabled]="disabled()">
              @for (v of variants(); track v) { <option [value]="v">{{ variantName(v) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Emphasis</span>
            <select class="input" [value]="current().emphasis" (change)="patch({ emphasis: value($event) })" [disabled]="disabled()">
              @for (e of emphases(); track e) { <option [value]="e">{{ e }}</option> }
            </select></label>
          <label class="check"><input type="checkbox" [checked]="current().fullBleed" (change)="patch({ fullBleed: checked($event) })" [disabled]="disabled()" /> Edge to edge</label>
        </div>

        <fieldset class="design__lens">
          <legend class="field__label">Shown to <em>none ticked: everyone</em></legend>
          @for (l of lenses(); track l) {
            <label class="check"><input type="checkbox" [checked]="visibleTo().includes(l)" (change)="toggleLens(l, checked($event))" [disabled]="disabled()" /> {{ l }}</label>
          }
          <label class="field"><span class="field__label">Emphasis under those lenses</span>
            <select class="input design__select" [value]="current().lens?.emphasis ?? ''" (change)="setLensEmphasis(value($event))" [disabled]="disabled()">
              <option value="">As above</option>
              @for (e of emphases(); track e) { <option [value]="e">{{ e }}</option> }
            </select></label>
        </fieldset>

        <div class="row row--2">
          <label class="field"><span class="field__label">Motion <em>JSON; empty for none</em></span>
            <textarea class="input input--area input--mono" rows="4" spellcheck="false" [value]="json('motion')" (change)="setJson('motion', value($event))" [disabled]="disabled()" placeholder='{ "trigger": "InView", "tracks": [] }'></textarea></label>
          <label class="field"><span class="field__label">Style overrides <em>JSON; empty for none</em></span>
            <textarea class="input input--area input--mono" rows="4" spellcheck="false" [value]="json('overrides')" (change)="setJson('overrides', value($event))" [disabled]="disabled()" placeholder='{ "tag": "Div", "paddingStep": 2 }'></textarea></label>
        </div>
        <p class="field__help">Motion and overrides take the shapes in <a routerLink="/admin/system/schema">the composition schema</a>. A motion outside opacity, brightness and saturate needs a reduced-motion fallback, or saving the content is refused.</p>
        @if (error(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
        @if (customised()) {
          <div class="actions"><button class="button button--quiet" type="button" (click)="reset()" [disabled]="disabled()">Back to the plain design</button></div>
        }
      </div>
    </details>
  `,
  styles: `
    .design { border-block-start: 1px solid var(--folio-border); padding-block-start: var(--folio-space-2); }
    .design > summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; gap: var(--folio-space-2); font-weight: 500; }
    .design__body { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-2); }
    .design__lens { border: 0; margin: 0; padding: 0; display: flex; flex-wrap: wrap; align-items: end; gap: var(--folio-space-2) var(--folio-space-4); }
    .design__lens legend { inline-size: 100%; padding: 0; }
    .design__select { inline-size: auto; }
  `
})
export class BlockDesign {
  private readonly enums = inject(AdminEnums);

  readonly style = input<Style | null | undefined>(null);
  readonly disabled = input(false);
  /** The whole style after every change; null when it is back to the plain one. */
  readonly changed = output<Style | null>();

  readonly open = signal(false);
  readonly error = signal<string | null>(null);

  readonly variants = computed(() => this.enums.values('BlockVariant', VARIANTS));
  readonly emphases = computed(() => this.enums.values('Emphasis', EMPHASES));
  readonly lenses = computed(() => this.enums.values('AudienceLens', LENSES).filter(l => l !== 'None'));

  readonly current = computed<Style>(() => ({ ...PLAIN, ...(this.style() ?? {}) }));
  readonly visibleTo = computed(() => this.current().lens?.visibleTo ?? []);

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

  variantName(v: string): string { return VARIANT_NAMES[v] ?? v; }

  patch(change: Partial<Style>): void {
    this.emit({ ...this.current(), ...change });
  }

  toggleLens(lens: string, on: boolean): void {
    const list = on ? [...new Set([...this.visibleTo(), lens])] : this.visibleTo().filter(l => l !== lens);
    const emphasis = this.current().lens?.emphasis ?? null;
    this.patch({ lens: list.length || emphasis ? { visibleTo: list, emphasis } : null });
  }

  setLensEmphasis(value: string): void {
    const emphasis = value || null;
    this.patch({ lens: this.visibleTo().length || emphasis ? { visibleTo: this.visibleTo(), emphasis } : null });
  }

  json(part: Json): string {
    const v = this.current()[part];
    return v ? JSON.stringify(v, null, 2) : '';
  }

  /** Parsed here only far enough to know it is an object; the API checks its shape. */
  setJson(part: Json, text: string): void {
    if (!text.trim()) {
      this.error.set(null);
      this.patch({ [part]: null });
      return;
    }
    try {
      const v = JSON.parse(text) as unknown;
      if (typeof v !== 'object' || v === null || Array.isArray(v)) throw new Error();
      this.error.set(null);
      this.patch({ [part]: v } as Partial<Style>);
    } catch {
      this.error.set(`The ${part === 'motion' ? 'motion' : 'overrides'} box is not a JSON object; fix it or empty it.`);
    }
  }

  reset(): void {
    this.error.set(null);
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
