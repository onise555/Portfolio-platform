import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { SpecFormBase } from './form-base';
import { JsonPeek } from './json-peek';
import { StyleSpec, defaultStyle, styleIssues, styleSummary } from './spec-kit';

type Step = 'fontStep' | 'paddingStep' | 'marginStep' | 'radiusStep' | 'shadowStep';

/**
 * A `StyleSpec`: which element the part stands for, and the type size, colours, spacing,
 * corners, shadow, width and alignment it takes from the site's tokens. Every field but the
 * element may be left "as designed", which is the domain's null - the theme decides.
 *
 * Steps are the token scales the public renderer maps (font 0..9 onto the type scale, spacing
 * 0..11 on the 8 px rhythm, corners 0..7 from square to pill, shadow 0..4), so they are offered
 * as the steps, not as pixels the renderer would not honour.
 */
@Component({
  selector: 'folio-style-spec-form',
  imports: [JsonPeek],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <div class="spec">
      @if (spec(); as s) {
        <p class="spec-sum"><span>In short</span>{{ summary() }}</p>
        <div class="row row--3">
          <label class="field"><span class="field__label">Stands for <em>the landmark readers and search engines see</em></span>
            <select class="input" (change)="patch({ tag: value($event) })" [disabled]="disabled()">
              @for (t of options('SemanticTag'); track t) { <option [value]="t" [selected]="t === s.tag">{{ label('SemanticTag', t) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Alignment</span>
            <select class="input" (change)="patch({ align: optValue($event) })" [disabled]="disabled()">
              <option value="" [selected]="!s.align">As designed</option>
              @for (a of options('Alignment'); track a) { <option [value]="a" [selected]="a === s.align">{{ label('Alignment', a) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Widest <em>px; empty for no limit</em></span>
            <input class="input" type="number" inputmode="numeric" [min]="limit.maxWidthPx.min" [max]="limit.maxWidthPx.max" [step]="limit.maxWidthPx.step"
              [value]="s.maxWidthPx ?? ''" placeholder="No limit" (change)="patch({ maxWidthPx: optNum($event, limit.maxWidthPx) })" [disabled]="disabled()" /></label>
        </div>

        <div class="row row--2">
          <label class="field"><span class="field__label">Text colour</span>
            <select class="input" (change)="patch({ textRole: optValue($event) })" [disabled]="disabled()">
              <option value="" [selected]="!s.textRole">As designed</option>
              @for (r of options('ColorRole'); track r) { <option [value]="r" [selected]="r === s.textRole" [disabled]="r === s.backgroundRole">{{ label('ColorRole', r) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Background</span>
            <select class="input" (change)="patch({ backgroundRole: optValue($event) })" [disabled]="disabled()">
              <option value="" [selected]="!s.backgroundRole">As designed</option>
              @for (r of options('ColorRole'); track r) { <option [value]="r" [selected]="r === s.backgroundRole" [disabled]="r === s.textRole">{{ label('ColorRole', r) }}</option> }
            </select></label>
        </div>

        <div class="spec__nums">
          @for (f of stepFields; track f.key) {
            <label class="field"><span class="field__label">{{ f.name }} <em>{{ f.hint }}</em></span>
              <select class="input" (change)="setStep(f.key, $event)" [disabled]="disabled()">
                <option value="" [selected]="s[f.key] == null">As designed</option>
                @for (n of steps(f.rule); track n) { <option [value]="n" [selected]="n === s[f.key]">{{ n }}</option> }
              </select></label>
          }
        </div>

        @for (i of issues(); track i) { <p class="note note--bad" role="alert">{{ i }}</p> }
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="spec.set(fresh())" [disabled]="disabled()">Reset to default</button>
          @if (clearable()) { <button class="button button--quiet" type="button" (click)="spec.set(null)" [disabled]="disabled()">{{ clearText() }}</button> }
        </div>
        @if (peek()) { <folio-json-peek [value]="s" /> }
      } @else {
        <p class="note">{{ noneText() }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="spec.set(fresh())" [disabled]="disabled()">{{ addText() }}</button></div>
      }
    </div>
  `
})
export class StyleSpecForm extends SpecFormBase {
  readonly spec = model<StyleSpec | null>(null);
  readonly disabled = input(false);
  /** Offer "None", which sets the spec to null. */
  readonly clearable = input(true);
  readonly peek = input(true);
  readonly noneText = input('No style of its own: the theme decides.');
  readonly addText = input('Give it a style');
  readonly clearText = input('None');

  readonly summary = computed(() => styleSummary(this.spec()));
  readonly issues = computed(() => styleIssues(this.spec()));

  readonly stepFields: readonly { key: Step; name: string; hint: string; rule: { min: number; max: number } }[] = [
    { key: 'fontStep', name: 'Type size', hint: '0 small, 9 largest', rule: this.limit.fontStep },
    { key: 'paddingStep', name: 'Padding', hint: '8 px rhythm', rule: this.limit.spaceStep },
    { key: 'marginStep', name: 'Space around', hint: 'above and below', rule: this.limit.spaceStep },
    { key: 'radiusStep', name: 'Corners', hint: '0 square, 7 pill', rule: this.limit.radiusStep },
    { key: 'shadowStep', name: 'Shadow', hint: '0 none', rule: this.limit.shadowStep }
  ];

  fresh = defaultStyle;

  patch(change: Partial<StyleSpec>): void {
    const s = this.spec();
    if (s) this.spec.set({ ...s, ...change });
  }

  setStep(key: Step, e: Event): void {
    this.patch({ [key]: this.optStep(e) } as Partial<StyleSpec>);
  }
}
