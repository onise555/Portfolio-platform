import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import type { MediaAsset } from '../../admin-api';
import { MediaPicker } from '../../shared/media-picker';
import { FACET_STYLES } from './facet-styles';
import { FACET_LIMITS, FACET_VOCAB, GenerationStep, ProvenanceFacet, checkedOf, moved, textOf, valueOf } from './facets-api';

/**
 * How a generated piece was made: a summary anyone may read, then the pipeline step by step -
 * what kind of step, which model and version, the prompt, the negative prompt, the seed, the
 * references fed in and the output that came out (both from the library), how many attempts it
 * took, and notes.
 *
 * Each step has its own "public" switch. Off, the public case study shows the step, its model
 * and its attempts, and withholds the prompt, the negative prompt, the seed and the notes - the
 * owner keeps how they work and the reader still sees how much work there was. The seed is kept
 * as text in the form so a 64-bit seed is not rounded on its way through.
 */
@Component({
  selector: 'folio-provenance-facet-form',
  imports: [MediaPicker, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES + `
    .refs { display: flex; flex-wrap: wrap; gap: var(--folio-space-3); align-items: start; }
  `,
  template: `
    <label class="field"><span class="field__label">Summary <em>always public, up to {{ limits.summary }}</em></span>
      <textarea class="input input--area" rows="2" [attr.maxlength]="limits.summary" [value]="value().summary ?? ''" (change)="patch({ summary: text($event) })"></textarea></label>

    <h4 class="sub">Steps <span class="note count">{{ steps().length }}; at least one, at most {{ limits.steps }}</span></h4>
    <ol class="rows">
      @for (s of steps(); track $index; let i = $index) {
        <li class="rowcard">
          <div class="rowcard__bar">
            <p class="rowcard__n">{{ i + 1 }}. {{ s.kind }} · {{ s.model || 'no model yet' }}</p>
            <span class="actions">
              <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="i === 0" aria-label="Move up"><folio-icon name="chevron-up" /></button>
              <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="i === steps().length - 1" aria-label="Move down"><folio-icon name="chevron-down" /></button>
              <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="remove(i)" aria-label="Remove"><folio-icon name="trash" /></button>
            </span>
          </div>
          <div class="row row--3">
            <label class="field"><span class="field__label">Step</span>
              <select class="input" (change)="set(i, { kind: raw($event) })">
                @for (k of vocab.stepKinds; track k) { <option [value]="k" [selected]="k === s.kind">{{ k }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Model <em>required</em></span>
              <input class="input" [attr.maxlength]="step.model" [value]="s.model" (change)="set(i, { model: raw($event).trim() })" placeholder="Midjourney" /></label>
            <label class="field"><span class="field__label">Version</span>
              <input class="input" [attr.maxlength]="step.modelVersion" [value]="s.modelVersion ?? ''" (change)="set(i, { modelVersion: text($event) })" placeholder="v7" /></label>
          </div>
          <label class="check"><input type="checkbox" [checked]="s.isPublic" (change)="set(i, { isPublic: checked($event) })" /> Public: show the prompt, the negative prompt, the seed and the notes on the site</label>
          <label class="field"><span class="field__label">Prompt <em>up to {{ step.prompt }}</em></span>
            <textarea class="input input--area input--mono" rows="4" [attr.maxlength]="step.prompt" [value]="s.prompt ?? ''" (change)="set(i, { prompt: text($event) })"></textarea></label>
          <label class="field"><span class="field__label">Negative prompt <em>up to {{ step.negativePrompt }}</em></span>
            <textarea class="input input--area input--mono" rows="2" [attr.maxlength]="step.negativePrompt" [value]="s.negativePrompt ?? ''" (change)="set(i, { negativePrompt: text($event) })"></textarea></label>
          <div class="row row--2">
            <label class="field"><span class="field__label">Seed</span>
              <input class="input input--mono" inputmode="numeric" pattern="-?[0-9]*" [value]="s.seed ?? ''" (change)="set(i, { seed: seedOf($event) })" /></label>
            <label class="field"><span class="field__label">Attempts <em>1 to 999</em></span>
              <input class="input" type="number" min="1" max="999" [value]="s.iterations ?? ''" (change)="set(i, { iterations: intOf($event) })" /></label>
          </div>
          <div class="field"><span class="field__label">References <em>what was fed in, at most {{ step.references }}</em></span>
            <div class="refs">
              @for (r of s.referenceIds ?? []; track r; let j = $index) {
                <folio-media-picker [value]="r" [kinds]="anyKind" [label]="'Reference ' + (j + 1)" (picked)="setReference(i, j, $event)" />
              }
              @if ((s.referenceIds ?? []).length < step.references) {
                <folio-media-picker [value]="null" [kinds]="anyKind" label="Add a reference" (picked)="addReference(i, $event)" />
              }
            </div>
          </div>
          <div class="field"><span class="field__label">Output <em>what came out of this step</em></span>
            <folio-media-picker [value]="s.outputId ?? null" [kinds]="anyKind" [label]="'Output of step ' + (i + 1)" (picked)="set(i, { outputId: $event?.id ?? null })" /></div>
          <label class="field"><span class="field__label">Notes <em>up to {{ step.notes }}; private with the prompt</em></span>
            <textarea class="input input--area" rows="2" [attr.maxlength]="step.notes" [value]="s.notes ?? ''" (change)="set(i, { notes: text($event) })"></textarea></label>
        </li>
      }
    </ol>
    <div class="actions"><button class="button button--quiet" type="button" (click)="add()" [disabled]="steps().length >= limits.steps">Add a step</button></div>
  `
})
export class ProvenanceFacetForm {
  readonly value = input.required<ProvenanceFacet>();
  readonly changed = output<ProvenanceFacet>();

  readonly vocab = FACET_VOCAB;
  readonly limits = FACET_LIMITS.provenance;
  readonly step = FACET_LIMITS.step;
  readonly anyKind = ['Image', 'Video'] as const;
  readonly raw = valueOf;
  readonly text = textOf;
  readonly checked = checkedOf;

  readonly steps = computed(() => this.value().steps);

  patch(change: Partial<ProvenanceFacet>): void { this.changed.emit({ ...this.value(), ...change }); }

  /** A whole number, or null; the factory says why when it is out of range. */
  intOf(e: Event): number | null { const v = valueOf(e).trim(); const n = Number(v); return v && Number.isFinite(n) ? Math.trunc(n) : null; }
  /** Digits only; JSON carries it as a number, so a seed past 2^53 is the one thing this loses. */
  seedOf(e: Event): number | null { const v = valueOf(e).trim(); return /^-?\d+$/.test(v) ? Number(v) : null; }

  add(): void {
    const last = this.steps().at(-1);
    this.patch({ steps: [...this.steps(), { order: this.steps().length, kind: last ? 'Still' : 'Script', model: last?.model ?? '', isPublic: true }] });
  }
  set(i: number, change: Partial<GenerationStep>): void { this.patch({ steps: this.steps().map((s, j) => (j === i ? { ...s, ...change } : s)) }); }
  remove(i: number): void { this.patch({ steps: this.steps().filter((_, j) => j !== i) }); }
  move(i: number, by: number): void { this.patch({ steps: moved(this.steps(), i, by) }); }

  addReference(i: number, m: MediaAsset | null): void {
    if (!m) return;
    const refs = this.steps()[i].referenceIds ?? [];
    if (!refs.includes(m.id)) this.set(i, { referenceIds: [...refs, m.id] });
  }
  setReference(i: number, j: number, m: MediaAsset | null): void {
    const refs = this.steps()[i].referenceIds ?? [];
    this.set(i, { referenceIds: m ? refs.map((r, k) => (k === j ? m.id : r)).filter((r, k, all) => all.indexOf(r) === k) : refs.filter((_, k) => k !== j) });
  }
}
