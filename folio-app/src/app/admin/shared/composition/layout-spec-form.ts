import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { SpecFormBase } from './form-base';
import { JsonPeek } from './json-peek';
import {
  CarouselSpec, GridSpec, LayoutSpec, ResponsiveOverride, SceneLight, SceneSpec, SpanRule, defaultLayout, defaultLight,
  layoutIssues, layoutSummary, moved, partOf, withPrimitive
} from './spec-kit';

type Kept = Partial<Pick<LayoutSpec, 'grid' | 'carousel' | 'scene' | 'sticky'>>;

/**
 * A `LayoutSpec`: how a part arranges its items, with the options of that arrangement and the
 * screen sizes at which it changes to another.
 *
 * Only the options the chosen arrangement reads are shown - columns for a grid, the snap and
 * the autoplay for a carousel, the camera and lights for a scene - because the domain refuses
 * a layout carrying another arrangement's options. Switching away and back keeps what was set,
 * for as long as the form is open. A screen-size change is a whole layout of its own, edited
 * with this same form, without changes of its own (the domain allows one level).
 */
@Component({
  selector: 'folio-layout-spec-form',
  imports: [JsonPeek, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <div class="spec">
      @if (spec(); as l) {
        <p class="spec-sum"><span>In short</span>{{ summary() }}</p>
        <label class="field"><span class="field__label">Arrangement</span>
          <select class="input" (change)="setPrimitive(value($event))" [disabled]="disabled()">
            @for (p of options('LayoutPrimitive'); track p) { <option [value]="p" [selected]="p === l.primitive">{{ label('LayoutPrimitive', p) }}</option> }
          </select></label>

        @if (l.grid; as g) {
          <fieldset class="spec__group">
            <legend class="field__label">{{ l.primitive === 'Masonry' ? 'Masonry' : 'Grid' }}</legend>
            <div class="spec__nums">
              <label class="field"><span class="field__label">Columns</span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.gridColumns.min" [max]="limit.gridColumns.max" [step]="1"
                  [value]="g.columns" (change)="setGrid({ columns: num($event, limit.gridColumns, g.columns) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Gap <em>px</em></span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.gridGapPx.min" [max]="limit.gridGapPx.max" [step]="limit.gridGapPx.step"
                  [value]="g.gapPx" (change)="setGrid({ gapPx: num($event, limit.gridGapPx, g.gapPx) })" [disabled]="disabled()" /></label>
            </div>
            @if (l.primitive === 'Grid') {
              <div class="actions">
                <label class="check"><input type="checkbox" [checked]="g.autoFit" (change)="setGrid({ autoFit: checked($event) })" [disabled]="disabled()" /> Fewer columns on narrow screens</label>
                <label class="check"><input type="checkbox" [checked]="g.flowDense" (change)="setGrid({ flowDense: checked($event) })" [disabled]="disabled()" /> Fill gaps with later items</label>
              </div>
              <fieldset class="spec__group">
                <legend class="field__label">Larger items <em>{{ (g.spanRules ?? []).length }} of at most {{ limit.spanRules }}</em></legend>
                <ol class="spec__list">
                  @for (r of g.spanRules ?? []; track $index; let i = $index, first = $first, last = $last) {
                    <li class="spec__item">
                      <div class="spec__nums">
                        <label class="field"><span class="field__label">Item number</span>
                          <input class="input" type="number" inputmode="numeric" min="1" step="1" [value]="r.index + 1"
                            (change)="setSpan(i, { index: num($event, { min: 1, step: 1 }, r.index + 1) - 1 })" [disabled]="disabled()" /></label>
                        <label class="field"><span class="field__label">Columns wide</span>
                          <input class="input" type="number" inputmode="numeric" [min]="1" [max]="g.columns" step="1" [value]="r.columnSpan"
                            (change)="setSpan(i, { columnSpan: num($event, { min: 1, max: g.columns, step: 1 }, r.columnSpan) })" [disabled]="disabled()" /></label>
                        <label class="field"><span class="field__label">Rows tall</span>
                          <input class="input" type="number" inputmode="numeric" [min]="limit.spanRows.min" [max]="limit.spanRows.max" step="1" [value]="r.rowSpan"
                            (change)="setSpan(i, { rowSpan: num($event, limit.spanRows, r.rowSpan) })" [disabled]="disabled()" /></label>
                        <label class="check"><input type="checkbox" [checked]="!!r.aspect" (change)="setSpan(i, { aspect: checked($event) ? { width: 16, height: 9 } : null })" [disabled]="disabled()" /> Fixed shape</label>
                        @if (r.aspect; as a) {
                          <label class="field"><span class="field__label">Shape width</span>
                            <input class="input" type="number" inputmode="numeric" [min]="limit.aspectPart.min" [max]="limit.aspectPart.max" step="1" [value]="a.width"
                              (change)="setSpan(i, { aspect: { width: num($event, limit.aspectPart, a.width), height: a.height } })" [disabled]="disabled()" /></label>
                          <label class="field"><span class="field__label">Shape height</span>
                            <input class="input" type="number" inputmode="numeric" [min]="limit.aspectPart.min" [max]="limit.aspectPart.max" step="1" [value]="a.height"
                              (change)="setSpan(i, { aspect: { width: a.width, height: num($event, limit.aspectPart, a.height) } })" [disabled]="disabled()" /></label>
                        }
                      </div>
                      <div class="actions">
                        <button class="ibtn ibtn--small" type="button" (click)="moveSpan(i, -1)" [disabled]="disabled() || first" [attr.aria-label]="'Move the rule for item ' + (r.index + 1) + ' up'"><folio-icon name="chevron-up" /></button>
                        <button class="ibtn ibtn--small" type="button" (click)="moveSpan(i, 1)" [disabled]="disabled() || last" [attr.aria-label]="'Move the rule for item ' + (r.index + 1) + ' down'"><folio-icon name="chevron-down" /></button>
                        <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeSpan(i)" [disabled]="disabled()" [attr.aria-label]="'Remove the rule for item ' + (r.index + 1)"><folio-icon name="trash" /></button>
                      </div>
                    </li>
                  }
                </ol>
                <div class="actions"><button class="button button--quiet" type="button" (click)="addSpan()" [disabled]="disabled() || (g.spanRules ?? []).length >= limit.spanRules">Make an item larger</button></div>
              </fieldset>
            }
          </fieldset>
        }

        @if (l.carousel; as c) {
          <fieldset class="spec__group">
            <legend class="field__label">Carousel</legend>
            <div class="row row--3">
              <label class="field"><span class="field__label">Direction</span>
                <select class="input" (change)="setCarousel({ axis: value($event) })" [disabled]="disabled()">
                  @for (a of options('CarouselAxis'); track a) { <option [value]="a" [selected]="a === c.axis">{{ label('CarouselAxis', a) }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Each slide stops</span>
                <select class="input" (change)="setCarousel({ snapAlign: value($event) })" [disabled]="disabled()">
                  @for (a of options('SnapAlign'); track a) { <option [value]="a" [selected]="a === c.snapAlign">{{ label('SnapAlign', a) }}</option> }
                </select></label>
              <label class="field"><span class="field__label">The scroll wheel over it</span>
                <select class="input" (change)="setCarousel({ wheel: value($event) })" [disabled]="disabled()">
                  @for (w of options('WheelBehavior'); track w) { <option [value]="w" [selected]="w === c.wheel">{{ label('WheelBehavior', w) }}</option> }
                </select></label>
            </div>
            <div class="actions">
              <label class="check"><input type="checkbox" [checked]="c.loop" (change)="setCarousel({ loop: checked($event) })" [disabled]="disabled()" /> Wrap around from the last slide to the first</label>
              <label class="check"><input type="checkbox" [checked]="c.autoplayMs != null" (change)="setCarousel({ autoplayMs: checked($event) ? 5000 : null })" [disabled]="disabled()" /> Advance on its own</label>
              <label class="check"><input type="checkbox" [checked]="c.floorShadow" (change)="setCarousel({ floorShadow: checked($event) })" [disabled]="disabled()" /> A shadow on the floor under each piece</label>
              <label class="check"><input type="checkbox" [checked]="c.reflection" (change)="setCarousel({ reflection: checked($event) })" [disabled]="disabled()" /> A faint reflection below each piece</label>
            </div>
            <div class="spec__nums">
              @if (c.autoplayMs != null) {
                <label class="field"><span class="field__label">Every <em>ms</em></span>
                  <input class="input" type="number" inputmode="numeric" [min]="limit.autoplayMs.min" [max]="limit.autoplayMs.max" [step]="limit.autoplayMs.step"
                    [value]="c.autoplayMs" (change)="setCarousel({ autoplayMs: num($event, limit.autoplayMs, c.autoplayMs) })" [disabled]="disabled()" /></label>
              }
              <label class="field"><span class="field__label">Glide after a drag <em>0 stops, 1 glides far</em></span>
                <input class="input" type="number" [min]="limit.dragInertia.min" [max]="limit.dragInertia.max" [step]="limit.dragInertia.step"
                  [value]="c.dragInertia" (change)="setCarousel({ dragInertia: num($event, limit.dragInertia, c.dragInertia) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Tilt <em>degrees</em></span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.tiltDeg.min" [max]="limit.tiltDeg.max" [step]="limit.tiltDeg.step"
                  [value]="c.tiltDeg" (change)="setCarousel({ tiltDeg: num($event, limit.tiltDeg, c.tiltDeg) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Perspective <em>px; 0 flat</em></span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.perspectivePx.min" [max]="limit.perspectivePx.max" [step]="limit.perspectivePx.step"
                  [value]="c.perspectivePx" (change)="setCarousel({ perspectivePx: num($event, limit.perspectivePx, c.perspectivePx) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Depth <em>0 to 1</em></span>
                <input class="input" type="number" [min]="limit.depth.min" [max]="limit.depth.max" [step]="limit.depth.step"
                  [value]="c.depth" (change)="setCarousel({ depth: num($event, limit.depth, c.depth) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Dim the pieces behind <em>0 none, 0.8 most</em></span>
                <input class="input" type="number" [min]="limit.dimBack.min" [max]="limit.dimBack.max" [step]="limit.dimBack.step"
                  [value]="c.dimBack" (change)="setCarousel({ dimBack: num($event, limit.dimBack, c.dimBack) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">The piece in front <em>×1 to ×1.12</em></span>
                <input class="input" type="number" [min]="limit.frontScale.min" [max]="limit.frontScale.max" [step]="limit.frontScale.step"
                  [value]="c.frontScale" (change)="setCarousel({ frontScale: num($event, limit.frontScale, c.frontScale) })" [disabled]="disabled()" /></label>
            </div>
          </fieldset>
        }

        @if (l.scene; as s) {
          <fieldset class="spec__group">
            <legend class="field__label">3D scene</legend>
            <div class="spec__nums">
              <label class="field"><span class="field__label">Field of view <em>degrees</em></span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.fov.min" [max]="limit.fov.max" [step]="limit.fov.step"
                  [value]="s.fov" (change)="setScene({ fov: num($event, limit.fov, s.fov) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Layers</span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.layerCount.min" [max]="limit.layerCount.max" step="1"
                  [value]="s.layerCount" (change)="setScene({ layerCount: num($event, limit.layerCount, s.layerCount) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Parallax depth <em>0 to 1</em></span>
                <input class="input" type="number" [min]="limit.parallaxDepth.min" [max]="limit.parallaxDepth.max" [step]="limit.parallaxDepth.step"
                  [value]="s.parallaxDepth" (change)="setScene({ parallaxDepth: num($event, limit.parallaxDepth, s.parallaxDepth) })" [disabled]="disabled()" /></label>
              <label class="field"><span class="field__label">Camera distance</span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.cameraDistance.min" [step]="limit.cameraDistance.step"
                  [value]="s.cameraDistance" (change)="setScene({ cameraDistance: num($event, limit.cameraDistance, s.cameraDistance) })" [disabled]="disabled()" /></label>
            </div>
            <fieldset class="spec__group">
              <legend class="field__label">Lights <em>{{ (s.lights ?? []).length }} of at most {{ limit.lights }}</em></legend>
              <ol class="spec__list">
                @for (light of s.lights ?? []; track $index; let i = $index, first = $first, last = $last) {
                  <li class="spec__item">
                    <div class="spec__nums">
                      <label class="field"><span class="field__label">Kind</span>
                        <select class="input" (change)="setLightKind(i, value($event))" [disabled]="disabled()">
                          @for (k of options('LightKind'); track k) {
                            <option [value]="k" [selected]="k === light.kind" [disabled]="k === 'Ambient' && light.kind !== 'Ambient' && hasAmbient()">{{ label('LightKind', k) }}</option>
                          }
                        </select></label>
                      <label class="field"><span class="field__label">Colour</span>
                        <select class="input" (change)="setLight(i, { colour: value($event) })" [disabled]="disabled()">
                          @for (r of options('ColorRole'); track r) { <option [value]="r" [selected]="r === light.colour">{{ label('ColorRole', r) }}</option> }
                        </select></label>
                      <label class="field"><span class="field__label">Strength <em>0 to 4</em></span>
                        <input class="input" type="number" [min]="limit.intensity.min" [max]="limit.intensity.max" [step]="limit.intensity.step"
                          [value]="light.intensity" (change)="setLight(i, { intensity: num($event, limit.intensity, light.intensity) })" [disabled]="disabled()" /></label>
                      @if (light.kind !== 'Ambient') {
                        @for (axis of axes; track axis) {
                          <label class="field"><span class="field__label">{{ axisName[axis] }} <em>-100 to 100</em></span>
                            <input class="input" type="number" inputmode="numeric" [min]="limit.lightAxis.min" [max]="limit.lightAxis.max" step="1"
                              [value]="light[axis]" (change)="setLightAxis(i, axis, $event)" [disabled]="disabled()" /></label>
                        }
                      }
                    </div>
                    <div class="actions">
                      <button class="ibtn ibtn--small" type="button" (click)="moveLight(i, -1)" [disabled]="disabled() || first" [attr.aria-label]="'Move light ' + (i + 1) + ' up'"><folio-icon name="chevron-up" /></button>
                      <button class="ibtn ibtn--small" type="button" (click)="moveLight(i, 1)" [disabled]="disabled() || last" [attr.aria-label]="'Move light ' + (i + 1) + ' down'"><folio-icon name="chevron-down" /></button>
                      <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeLight(i)" [disabled]="disabled()" [attr.aria-label]="'Remove light ' + (i + 1)"><folio-icon name="trash" /></button>
                    </div>
                  </li>
                }
              </ol>
              <div class="actions"><button class="button button--quiet" type="button" (click)="addLight()" [disabled]="disabled() || (s.lights ?? []).length >= limit.lights">Add a light</button></div>
            </fieldset>
          </fieldset>
        }

        @if (l.sticky; as k) {
          <fieldset class="spec__group">
            <legend class="field__label">Sticky</legend>
            <div class="spec__nums">
              <label class="field"><span class="field__label">Distance from the top <em>px</em></span>
                <input class="input" type="number" inputmode="numeric" [min]="limit.stickyTopPx.min" [max]="limit.stickyTopPx.max" step="1"
                  [value]="k.topOffsetPx" (change)="patch({ sticky: { topOffsetPx: num($event, limit.stickyTopPx, k.topOffsetPx) } })" [disabled]="disabled()" /></label>
            </div>
          </fieldset>
        }

        @if (!nested()) {
          <fieldset class="spec__group">
            <legend class="field__label">On larger screens <em>a different arrangement from a width up</em></legend>
            <ol class="spec__list">
              @for (o of l.responsive ?? []; track o.breakpoint; let i = $index, first = $first, last = $last) {
                <li class="spec__item">
                  <div class="spec__item-head">
                    <label class="field"><span class="field__label">From</span>
                      <select class="input" (change)="setOverride(i, { breakpoint: value($event) })" [disabled]="disabled()">
                        @for (b of options('Breakpoint'); track b) {
                          <option [value]="b" [selected]="b === o.breakpoint" [disabled]="b !== o.breakpoint && takenBreakpoints().includes(b)">{{ label('Breakpoint', b) }}</option>
                        }
                      </select></label>
                    <span class="actions">
                      <button class="ibtn ibtn--small" type="button" (click)="moveOverride(i, -1)" [disabled]="disabled() || first" [attr.aria-label]="'Move the ' + o.breakpoint + ' change up'"><folio-icon name="chevron-up" /></button>
                      <button class="ibtn ibtn--small" type="button" (click)="moveOverride(i, 1)" [disabled]="disabled() || last" [attr.aria-label]="'Move the ' + o.breakpoint + ' change down'"><folio-icon name="chevron-down" /></button>
                      <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeOverride(i)" [disabled]="disabled()" [attr.aria-label]="'Remove the ' + o.breakpoint + ' change'"><folio-icon name="trash" /></button>
                    </span>
                  </div>
                  <div class="spec__nested">
                    <folio-layout-spec-form [spec]="o.layout" (specChange)="setOverride(i, { layout: $event ?? defaultLayout() })" [nested]="true" [clearable]="false" [peek]="false" [disabled]="disabled()" />
                  </div>
                </li>
              }
            </ol>
            <div class="actions"><button class="button button--quiet" type="button" (click)="addOverride()" [disabled]="disabled() || !freeBreakpoints().length">Change it on a larger screen</button></div>
          </fieldset>
        }

        @if (!nested()) {
          @for (i of issues(); track i) { <p class="note note--bad" role="alert">{{ i }}</p> }
        }
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="spec.set(defaultLayout())" [disabled]="disabled()">Reset to default</button>
          @if (clearable()) { <button class="button button--quiet" type="button" (click)="spec.set(null)" [disabled]="disabled()">{{ clearText() }}</button> }
        </div>
        @if (peek()) { <folio-json-peek [value]="l" /> }
      } @else {
        <p class="note">{{ noneText() }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="spec.set(defaultLayout())" [disabled]="disabled()">{{ addText() }}</button></div>
      }
    </div>
  `
})
export class LayoutSpecForm extends SpecFormBase {
  readonly spec = model<LayoutSpec | null>(null);
  readonly disabled = input(false);
  readonly clearable = input(true);
  readonly peek = input(true);
  /** A screen-size change's own layout: no changes of its own. */
  readonly nested = input(false);
  readonly noneText = input('No layout of its own: the default arrangement.');
  readonly addText = input('Give it a layout');
  readonly clearText = input('None');

  readonly axes = ['x', 'y', 'z'] as const;
  readonly axisName = { x: 'Left to right', y: 'Bottom to top', z: 'Back to front' };
  defaultLayout = () => defaultLayout();

  /** What other arrangements had, while this form is open, so switching back does not lose it. */
  private kept: Kept = {};

  readonly summary = computed(() => layoutSummary(this.spec()));
  readonly issues = computed(() => layoutIssues(this.spec(), this.nested()));
  readonly takenBreakpoints = computed(() => (this.spec()?.responsive ?? []).map(o => o.breakpoint));
  readonly freeBreakpoints = computed(() => this.options('Breakpoint').filter(b => !this.takenBreakpoints().includes(b)));
  readonly hasAmbient = computed(() => (this.spec()?.scene?.lights ?? []).some(l => l.kind === 'Ambient'));

  patch(change: Partial<LayoutSpec>): void {
    const l = this.spec();
    if (l) this.spec.set({ ...l, ...change });
  }

  setPrimitive(primitive: string): void {
    const l = this.spec();
    if (!l) return;
    const part = partOf(l.primitive);
    if (part) this.kept = { ...this.kept, [part]: l[part] };
    // Grid and Masonry share their part, so the kept one carries straight across between them.
    this.spec.set(withPrimitive({ ...l, grid: null, carousel: null, scene: null, sticky: null }, primitive, this.kept));
  }

  // --- grid ---

  setGrid(change: Partial<GridSpec>): void {
    const g = this.spec()?.grid;
    if (!g) return;
    const next = { ...g, ...change };
    // Fewer columns than a span covers is refused; the spans shrink with the grid instead.
    next.spanRules = (next.spanRules ?? []).map(r => (r.columnSpan > next.columns ? { ...r, columnSpan: next.columns } : r));
    this.patch({ grid: next });
  }

  private spans(change: (rules: SpanRule[]) => SpanRule[]): void {
    const g = this.spec()?.grid;
    if (g) this.setGrid({ spanRules: change([...(g.spanRules ?? [])]) });
  }

  setSpan(i: number, change: Partial<SpanRule>): void { this.spans(list => list.map((r, j) => (j === i ? { ...r, ...change } : r))); }
  removeSpan(i: number): void { this.spans(list => list.filter((_, j) => j !== i)); }
  moveSpan(i: number, by: -1 | 1): void { this.spans(list => moved(list, i, by)); }

  /** The first item no rule covers yet, two columns wide when the grid has them. */
  addSpan(): void {
    const g = this.spec()?.grid;
    if (!g) return;
    const taken = new Set((g.spanRules ?? []).map(r => r.index));
    let index = 0;
    while (taken.has(index)) index++;
    this.spans(list => [...list, { index, columnSpan: Math.min(2, g.columns), rowSpan: 1, aspect: null }]);
  }

  // --- carousel ---

  setCarousel(change: Partial<CarouselSpec>): void {
    const c = this.spec()?.carousel;
    if (c) this.patch({ carousel: { ...c, ...change } });
  }

  // --- scene ---

  setScene(change: Partial<SceneSpec>): void {
    const s = this.spec()?.scene;
    if (s) this.patch({ scene: { ...s, ...change } });
  }

  private lights(change: (lights: SceneLight[]) => SceneLight[]): void {
    const s = this.spec()?.scene;
    if (s) this.setScene({ lights: change([...(s.lights ?? [])]) });
  }

  setLight(i: number, change: Partial<SceneLight>): void { this.lights(list => list.map((l, j) => (j === i ? { ...l, ...change } : l))); }

  /** An ambient light has no position, so becoming one puts it at the origin, as the domain requires. */
  setLightKind(i: number, kind: string): void {
    this.setLight(i, kind === 'Ambient' ? { kind, x: 0, y: 0, z: 0 } : { kind });
  }

  setLightAxis(i: number, axis: 'x' | 'y' | 'z', e: Event): void {
    const l = this.spec()?.scene?.lights?.[i];
    if (l) this.setLight(i, { [axis]: this.num(e, this.limit.lightAxis, l[axis]) });
  }

  addLight(): void { this.lights(list => [...list, defaultLight(list.some(l => l.kind === 'Ambient') || list.length ? 'Directional' : 'Ambient')]); }
  removeLight(i: number): void { this.lights(list => list.filter((_, j) => j !== i)); }
  moveLight(i: number, by: -1 | 1): void { this.lights(list => moved(list, i, by)); }

  // --- screen sizes ---

  private overrides(change: (list: ResponsiveOverride[]) => ResponsiveOverride[]): void {
    const l = this.spec();
    if (l) this.patch({ responsive: change([...(l.responsive ?? [])]) });
  }

  setOverride(i: number, change: Partial<ResponsiveOverride>): void { this.overrides(list => list.map((o, j) => (j === i ? { ...o, ...change } : o))); }
  removeOverride(i: number): void { this.overrides(list => list.filter((_, j) => j !== i)); }
  moveOverride(i: number, by: -1 | 1): void { this.overrides(list => moved(list, i, by)); }

  /** The next free width, starting from this layout without its own changes. */
  addOverride(): void {
    const l = this.spec();
    const breakpoint = this.freeBreakpoints()[0];
    if (!l || !breakpoint) return;
    this.overrides(list => [...list, { breakpoint, layout: { ...l, responsive: [] } }]);
  }
}
