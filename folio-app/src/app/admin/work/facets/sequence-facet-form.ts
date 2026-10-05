import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import type { MediaAsset } from '../../admin-api';
import { MediaPicker } from '../../shared/media-picker';
import { FACET_STYLES } from './facet-styles';
import { FACET_LIMITS, FACET_VOCAB, Panel, SequenceFacet, moved, numberOf, textOf, valueOf, words } from './facets-api';

/**
 * The storyboard: one frame for the whole board, its frame rate, a note, and the panels - each a
 * drawing from the library, a shot number, and what a script supervisor would write beside it:
 * slugline, action, dialogue, camera, lens, how long it holds, how it cuts out, and the shot that
 * was finally delivered for it.
 *
 * A board is three panels at least and two hundred at most, numbered by position; shot numbers
 * are unique on a board. "Add a panel" opens the library straight away and the drawing chosen is
 * the panel, because a panel without its drawing is not a panel the API will take. Each panel
 * folds to one line so a long board stays scannable.
 */
@Component({
  selector: 'folio-sequence-facet-form',
  imports: [MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES + `
    .panel-head { display: flex; align-items: center; gap: var(--folio-space-2); min-inline-size: 0; }
    .panel-head button.link { font: inherit; font-size: var(--folio-step--1); background: none; border: 0; padding: 0; color: var(--folio-text); cursor: pointer; text-align: start; text-decoration: underline; text-decoration-color: var(--folio-border); text-underline-offset: 0.2em; }
  `,
  template: `
    <div class="row--4">
      <label class="field"><span class="field__label">Frame width <em>required</em></span>
        <input class="input" type="number" min="1" [value]="value().aspect.width" (change)="patch({ aspect: { width: num($event) ?? 0, height: value().aspect.height } })" /></label>
      <label class="field"><span class="field__label">Frame height <em>required</em></span>
        <input class="input" type="number" min="1" [value]="value().aspect.height" (change)="patch({ aspect: { width: value().aspect.width, height: num($event) ?? 0 } })" /></label>
      <label class="field"><span class="field__label">Frame rate <em>12 to 60</em></span>
        <input class="input" type="number" min="12" max="60" [value]="value().frameRate ?? ''" (change)="patch({ frameRate: num($event) })" /></label>
    </div>
    <label class="field"><span class="field__label">Board note <em>up to {{ limits.boardNote }}</em></span>
      <textarea class="input input--area" rows="2" [attr.maxlength]="limits.boardNote" [value]="value().boardNote ?? ''" (change)="patch({ boardNote: text($event) })"></textarea></label>

    <h4 class="sub">Panels <span class="note count">{{ panels().length }}; at least {{ limits.minPanels }}, at most {{ limits.maxPanels }}</span></h4>
    <ol class="rows">
      @for (p of panels(); track $index; let i = $index) {
        <li class="rowcard">
          <div class="rowcard__bar">
            <span class="panel-head">
              <p class="rowcard__n">{{ i + 1 }}.</p>
              <button type="button" class="link" (click)="toggleOpen(i)" [attr.aria-expanded]="isOpen(i)">{{ p.shotNumber || 'No shot number' }}{{ p.slugline ? ' · ' + p.slugline : '' }}</button>
            </span>
            <span class="actions">
              <button class="button button--quiet" type="button" (click)="move(i, -1)" [disabled]="i === 0">Up</button>
              <button class="button button--quiet" type="button" (click)="move(i, 1)" [disabled]="i === panels().length - 1">Down</button>
              <button class="button button--danger" type="button" (click)="remove(i)">Remove</button>
            </span>
          </div>
          <div class="row row--2">
            <div class="field"><span class="field__label">Drawing <em>required</em></span>
              <folio-media-picker [value]="p.imageId || null" [label]="'Drawing for panel ' + (i + 1)" (picked)="set(i, { imageId: $event?.id ?? '' })" /></div>
            <label class="field"><span class="field__label">Shot number <em>required, unique</em></span>
              <input class="input" [attr.maxlength]="panelLimits.shotNumber" [value]="p.shotNumber" (change)="set(i, { shotNumber: raw($event).trim() })" placeholder="1A" /></label>
          </div>
          @if (isOpen(i)) {
            <label class="field"><span class="field__label">Slugline</span>
              <input class="input" [attr.maxlength]="panelLimits.slugline" [value]="p.slugline ?? ''" (change)="set(i, { slugline: text($event) })" placeholder="EXT. ROOFTOP - NIGHT" /></label>
            <div class="row row--2">
              <label class="field"><span class="field__label">Action</span>
                <textarea class="input input--area" rows="2" [attr.maxlength]="panelLimits.action" [value]="p.action ?? ''" (change)="set(i, { action: text($event) })"></textarea></label>
              <label class="field"><span class="field__label">Dialogue</span>
                <textarea class="input input--area" rows="2" [attr.maxlength]="panelLimits.dialogue" [value]="p.dialogue ?? ''" (change)="set(i, { dialogue: text($event) })"></textarea></label>
            </div>
            <div class="row--4">
              <label class="field"><span class="field__label">Camera</span>
                <input class="input" [attr.maxlength]="panelLimits.cameraNote" [value]="p.cameraNote ?? ''" (change)="set(i, { cameraNote: text($event) })" placeholder="slow push in" /></label>
              <label class="field"><span class="field__label">Lens <em>mm, 8 to 300</em></span>
                <input class="input" type="number" min="8" max="300" [value]="p.lensMm ?? ''" (change)="set(i, { lensMm: num($event) })" /></label>
              <label class="field"><span class="field__label">Holds for <em>ms, 100 to 60000</em></span>
                <input class="input" type="number" min="100" max="60000" step="100" [value]="p.durationMs ?? ''" (change)="set(i, { durationMs: num($event) })" /></label>
              <label class="field"><span class="field__label">Cuts out by</span>
                <select class="input" (change)="set(i, { out: raw($event) || null })">
                  <option value="" [selected]="!p.out">Not said</option>
                  @for (t of vocab.transitions; track t) { <option [value]="t" [selected]="t === p.out">{{ words(t) }}</option> }
                </select></label>
            </div>
            <div class="field"><span class="field__label">Delivered shot <em>the finished frame or clip this panel became</em></span>
              <folio-media-picker [value]="p.deliveredShotId ?? null" [kinds]="['Image', 'Video']" [label]="'Delivered shot for panel ' + (i + 1)" (picked)="set(i, { deliveredShotId: $event?.id ?? null })" /></div>
          }
        </li>
      }
    </ol>
    <div class="field">
      <span class="field__label">Add a panel <em>choose its drawing</em></span>
      @if (panels().length < limits.maxPanels) {
        <folio-media-picker [value]="null" label="Drawing for a new panel" (picked)="add($event)" />
      } @else {
        <p class="note">The board is full.</p>
      }
    </div>
  `
})
export class SequenceFacetForm {
  readonly value = input.required<SequenceFacet>();
  readonly changed = output<SequenceFacet>();

  readonly vocab = FACET_VOCAB;
  readonly limits = FACET_LIMITS.sequence;
  readonly panelLimits = FACET_LIMITS.panel;
  readonly words = words;
  readonly raw = valueOf;
  readonly text = textOf;
  readonly num = numberOf;

  readonly panels = computed(() => this.value().panels);
  /** Which panels are unfolded, by position. The last one added opens itself. */
  private readonly opened = signal(new Set<number>());

  patch(change: Partial<SequenceFacet>): void { this.changed.emit({ ...this.value(), ...change }); }

  isOpen(i: number): boolean { return this.opened().has(i); }
  toggleOpen(i: number): void { this.opened.update(s => { const n = new Set(s); n.has(i) ? n.delete(i) : n.add(i); return n; }); }

  add(m: MediaAsset | null): void {
    if (!m) return;
    const n = this.panels().length;
    this.opened.update(s => new Set(s).add(n));
    this.patch({ panels: [...this.panels(), { order: n, imageId: m.id, shotNumber: String(n + 1) }] });
  }
  set(i: number, change: Partial<Panel>): void { this.patch({ panels: this.panels().map((p, j) => (j === i ? { ...p, ...change } : p)) }); }
  remove(i: number): void { this.opened.set(new Set()); this.patch({ panels: this.panels().filter((_, j) => j !== i) }); }
  move(i: number, by: number): void { this.opened.set(new Set()); this.patch({ panels: moved(this.panels(), i, by) }); }
}
