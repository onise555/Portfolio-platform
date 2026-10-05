import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { ChipOption, ChipPicker } from '../../shared/chip-picker';
import { FACET_STYLES } from './facet-styles';
import { DesignFacet, Discipline, FACET_LIMITS, Tool, linesOf, textOf, valueOf } from './facets-api';

/**
 * Design work: which discipline it is, chosen from the vocabulary by name; who it was for; the
 * tools; and what was handed over - one deliverable per line, ten at most, each named once.
 */
@Component({
  selector: 'folio-design-facet-form',
  imports: [ChipPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES,
  template: `
    <div class="row row--2">
      <label class="field"><span class="field__label">Discipline <em>required</em></span>
        <select class="input" (change)="patch({ disciplineId: raw($event) })">
          @if (!known()) { <option value="" [selected]="true" disabled>Choose a discipline…</option> }
          @for (d of disciplines(); track d.id) { <option [value]="d.id" [selected]="d.id === value().disciplineId">{{ d.name }}</option> }
        </select>
        @if (!disciplines().length) { <span class="field__help">The vocabulary has no disciplines yet; add one under Taxonomy.</span> }</label>
      <label class="field"><span class="field__label">Client</span>
        <input class="input" [attr.maxlength]="limits.client" [value]="value().client ?? ''" (change)="patch({ client: text($event) })" /></label>
    </div>
    <div class="field"><span class="field__label">Tools <em>at most {{ limits.tools }}</em></span>
      <folio-chip-picker [options]="toolOptions()" [value]="value().toolIds ?? []" [max]="limits.tools" label="Tools" empty="No tools named." (changed)="patch({ toolIds: $event })" /></div>
    <label class="field"><span class="field__label">Deliverables <em>one per line, at most {{ limits.deliverables }}, each up to {{ limits.deliverable }} characters</em></span>
      <textarea class="input input--area" rows="4" [value]="(value().deliverables ?? []).join('\n')" (change)="patch({ deliverables: lines($event) })" placeholder="Logo suite&#10;Type specimen"></textarea></label>
  `
})
export class DesignFacetForm {
  readonly value = input.required<DesignFacet>();
  readonly disciplines = input.required<Discipline[]>();
  readonly tools = input.required<Tool[]>();
  readonly changed = output<DesignFacet>();

  readonly limits = FACET_LIMITS.design;
  readonly text = textOf;
  readonly raw = valueOf;
  readonly lines = linesOf;

  readonly known = computed(() => this.disciplines().some(d => d.id === this.value().disciplineId));
  readonly toolOptions = computed<ChipOption[]>(() => this.tools().map(t => ({ id: t.id, name: t.name, note: t.category })));

  patch(change: Partial<DesignFacet>): void { this.changed.emit({ ...this.value(), ...change }); }
}
