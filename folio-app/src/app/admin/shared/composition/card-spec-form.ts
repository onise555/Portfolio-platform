import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { SpecFormBase } from './form-base';
import { JsonPeek } from './json-peek';
import { MotionSpecForm } from './motion-spec-form';
import { CardSpec, MotionSpec, cardIssues, cardSummary, defaultCard } from './spec-kit';

/** The triggers each of a card's motions may use, as `CardSpec.Create` enforces them. */
const ENTER = ['OnLoad', 'OnInView', 'OnScrollEnter'];
const HOVER = ['OnHover'];
const PRESS = ['OnPress'];

/**
 * A `CardSpec`: the card a Work band draws each piece on - its frame, the shape of its picture
 * and how the picture fills it, what the card shows, how wide it may be, the title's size, and
 * the motions it makes as it arrives, under the pointer and when pressed.
 *
 * The title is always shown, because the domain refuses a card without it; the other parts are
 * ticked on and off. Each motion is the motion form held to the trigger the domain allows there.
 */
@Component({
  selector: 'folio-card-spec-form',
  imports: [JsonPeek, MotionSpecForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <div class="spec">
      @if (spec(); as c) {
        <p class="spec-sum"><span>In short</span>{{ summary() }}</p>
        <div class="row row--3">
          <label class="field"><span class="field__label">Frame</span>
            <select class="input" (change)="patch({ shell: value($event) })" [disabled]="disabled()">
              @for (s of options('CardShell'); track s) { <option [value]="s" [selected]="s === c.shell">{{ label('CardShell', s) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Picture</span>
            <select class="input" (change)="patch({ mediaFit: value($event) })" [disabled]="disabled()">
              @for (f of options('MediaFit'); track f) { <option [value]="f" [selected]="f === c.mediaFit">{{ label('MediaFit', f) }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Title size</span>
            <select class="input" (change)="patch({ titleFontStep: optStep($event) })" [disabled]="disabled()">
              <option value="" [selected]="c.titleFontStep == null">As designed</option>
              @for (n of steps(limit.fontStep); track n) { <option [value]="n" [selected]="n === c.titleFontStep">{{ n }}</option> }
            </select></label>
        </div>

        <div class="spec__nums">
          <label class="field"><span class="field__label">Picture shape: width</span>
            <input class="input" type="number" inputmode="numeric" [min]="limit.aspectPart.min" [max]="limit.aspectPart.max" step="1"
              [value]="c.aspect.width" (change)="patch({ aspect: { width: num($event, limit.aspectPart, c.aspect.width), height: c.aspect.height } })" [disabled]="disabled()" /></label>
          <label class="field"><span class="field__label">to height</span>
            <input class="input" type="number" inputmode="numeric" [min]="limit.aspectPart.min" [max]="limit.aspectPart.max" step="1"
              [value]="c.aspect.height" (change)="patch({ aspect: { width: c.aspect.width, height: num($event, limit.aspectPart, c.aspect.height) } })" [disabled]="disabled()" /></label>
          <label class="field"><span class="field__label">Narrowest <em>px</em></span>
            <input class="input" type="number" inputmode="numeric" [min]="limit.sizingPx.min" [max]="c.sizing.maxPx" [step]="limit.sizingPx.step"
              [value]="c.sizing.minPx" (change)="patch({ sizing: { minPx: num($event, { min: limit.sizingPx.min, max: c.sizing.maxPx, step: 1 }, c.sizing.minPx), maxPx: c.sizing.maxPx } })" [disabled]="disabled()" /></label>
          <label class="field"><span class="field__label">Widest <em>px</em></span>
            <input class="input" type="number" inputmode="numeric" [min]="c.sizing.minPx" [max]="limit.sizingPx.max" [step]="limit.sizingPx.step"
              [value]="c.sizing.maxPx" (change)="patch({ sizing: { minPx: c.sizing.minPx, maxPx: num($event, { min: c.sizing.minPx, max: limit.sizingPx.max, step: 1 }, c.sizing.maxPx) } })" [disabled]="disabled()" /></label>
        </div>

        <fieldset class="spec__group">
          <legend class="field__label">The card shows</legend>
          <div class="actions">
            @for (s of options('CardSlot'); track s) {
              <label class="check"><input type="checkbox" [checked]="c.slots.includes(s)" (change)="toggleSlot(s, checked($event))" [disabled]="disabled() || s === 'Title'" /> {{ label('CardSlot', s) }}</label>
            }
          </div>
        </fieldset>

        @for (m of motions; track m.key) {
          <details class="spec__disclose">
            <summary class="field__label">{{ m.name }} <em>{{ c[m.key] ? 'set' : 'none' }}</em></summary>
            <div class="spec__nested">
              <folio-motion-spec-form [spec]="c[m.key] ?? null" (specChange)="setMotion(m.key, $event)" [triggers]="m.triggers" [staggerable]="m.key === 'enter'"
                [peek]="false" [disabled]="disabled()" [noneText]="m.none" addText="Give it this motion" />
            </div>
          </details>
        }

        @for (i of issues(); track i) { <p class="note note--bad" role="alert">{{ i }}</p> }
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="spec.set(fresh())" [disabled]="disabled()">Reset to default</button>
          @if (clearable()) { <button class="button button--quiet" type="button" (click)="spec.set(null)" [disabled]="disabled()">{{ clearText() }}</button> }
        </div>
        @if (peek()) { <folio-json-peek [value]="c" /> }
      } @else {
        <p class="note">{{ noneText() }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="spec.set(fresh())" [disabled]="disabled()">{{ addText() }}</button></div>
      }
    </div>
  `
})
export class CardSpecForm extends SpecFormBase {
  readonly spec = model<CardSpec | null>(null);
  readonly disabled = input(false);
  readonly clearable = input(true);
  readonly peek = input(true);
  readonly noneText = input('No card of its own: the standard card.');
  readonly addText = input('Design the card');
  readonly clearText = input('None');

  readonly motions: readonly { key: 'enter' | 'hover' | 'press'; name: string; triggers: string[]; none: string }[] = [
    { key: 'enter', name: 'As the cards arrive', triggers: ENTER, none: 'The cards are simply there.' },
    { key: 'hover', name: 'Under the pointer', triggers: HOVER, none: 'Nothing moves on hover.' },
    { key: 'press', name: 'When pressed', triggers: PRESS, none: 'Nothing moves on press.' }
  ];

  fresh = defaultCard;
  readonly summary = computed(() => cardSummary(this.spec()));
  readonly issues = computed(() => cardIssues(this.spec()));

  patch(change: Partial<CardSpec>): void {
    const c = this.spec();
    if (c) this.spec.set({ ...c, ...change });
  }

  /** Slots kept in the domain's order, so the same choice always saves the same list. */
  toggleSlot(slot: string, on: boolean): void {
    const c = this.spec();
    if (!c) return;
    const set = new Set(c.slots);
    if (on) set.add(slot); else set.delete(slot);
    set.add('Title');
    this.patch({ slots: this.options('CardSlot').filter(s => set.has(s)) });
  }

  setMotion(key: 'enter' | 'hover' | 'press', m: MotionSpec | null): void {
    this.patch({ [key]: m } as Partial<CardSpec>);
  }
}
