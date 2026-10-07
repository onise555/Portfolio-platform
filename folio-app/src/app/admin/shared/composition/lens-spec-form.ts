import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { SpecFormBase } from './form-base';
import { LensSpec, lensSummary } from './spec-kit';

/**
 * A `LensSpec`: who a section or a block is shown to, and how loudly it speaks to them. No lens
 * ticked is everyone, as the domain reads it, and "None" - the absence of a lens - is never
 * offered as an audience, because the domain refuses it as one.
 *
 * The value is null when nothing is set, so a caller that stores "no lens" as null keeps doing
 * so; `nullable` false makes it emit an empty lens instead, for a caller that always sends one.
 */
@Component({
  selector: 'folio-lens-spec-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <fieldset class="spec__group">
      <legend class="field__label">Shown to <em>none ticked: everyone · {{ summary() }}</em></legend>
      <div class="actions">
        @for (l of lenses(); track l) {
          <label class="check"><input type="checkbox" [checked]="visibleTo().includes(l)" (change)="toggle(l, checked($event))" [disabled]="disabled()" /> {{ l }}</label>
        }
        <label class="check">{{ emphasisLabel() }}
          <select class="input" style="inline-size:auto" (change)="setEmphasis(optValue($event))" [disabled]="disabled()">
            <option value="" [selected]="!spec()?.emphasis">{{ emphasisNone() }}</option>
            @for (e of options('Emphasis'); track e) { <option [value]="e" [selected]="e === spec()?.emphasis">{{ e }}</option> }
          </select>
        </label>
      </div>
    </fieldset>
  `
})
export class LensSpecForm extends SpecFormBase {
  readonly spec = model<LensSpec | null>(null);
  readonly disabled = input(false);
  readonly nullable = input(true);
  readonly emphasisLabel = input('Emphasis for them');
  readonly emphasisNone = input('As designed');

  readonly lenses = computed(() => this.options('AudienceLens').filter(l => l !== 'None'));
  readonly visibleTo = computed(() => this.spec()?.visibleTo ?? []);
  readonly summary = computed(() => lensSummary(this.spec()));

  toggle(lens: string, on: boolean): void {
    const now = this.visibleTo();
    this.emit(on ? [...new Set([...now, lens])] : now.filter(l => l !== lens), this.spec()?.emphasis ?? null);
  }

  setEmphasis(emphasis: string | null): void {
    this.emit(this.visibleTo(), emphasis);
  }

  private emit(visibleTo: string[], emphasis: string | null): void {
    this.spec.set(!visibleTo.length && !emphasis && this.nullable() ? null : { visibleTo, emphasis });
  }
}
