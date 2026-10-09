import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, model, signal } from '@angular/core';
import { SpecFormBase } from './form-base';
import { JsonPeek } from './json-peek';
import {
  EFFECTS, EFFECT_EASES, Easing, Keyframe, MotionSpec, MotionTrack, REDUCED_SAFE, ScrollBinding, Stagger, autoFallback, defaultMotion,
  defaultStagger, defaultScroll, defaultTrack, effectOf, effectTracks, isReducedSafe, motionIssues, motionSummary,
  moved, restsAtStart, sameJson, scrollFor, unitOf
} from './spec-kit';

const CUSTOM = 'custom';

/**
 * A `MotionSpec`: when it plays, what moves, and what a reader who asked for less motion sees.
 *
 * Most owners want an effect, not a timeline, so the form opens on one: "Rise into place" at
 * 500 ms is a choice and a number. "Custom" opens the tracks underneath - one per property, each
 * with its own duration, delay and keyframes, each keyframe with the ease into the next. The
 * domain's track rules are kept by construction rather than reported: the first keyframe is at
 * the start and the last at the end, the ones between stay strictly between their neighbours,
 * and a property already moved by one track is not offered to another.
 *
 * The reduced-motion version is the domain's requirement for anything beyond fading, dimming
 * and desaturating. It is written for the owner - a fade on the same trigger and timing - and
 * kept in step with every change, unless the owner chooses to write their own, which is the
 * same form restricted to the properties the domain calls safe.
 */
@Component({
  selector: 'folio-motion-spec-form',
  imports: [JsonPeek, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <div class="spec">
      @if (spec(); as s) {
        <p class="spec-sum"><span>In short</span>{{ summary() }}</p>
        <div class="row row--2">
          <label class="field"><span class="field__label">Plays</span>
            @if (triggerChoices().length > 1) {
              <select class="input" (change)="setTrigger(value($event))" [disabled]="disabled()">
                @for (t of triggerChoices(); track t) { <option [value]="t" [selected]="t === s.trigger">{{ label('MotionTrigger', t) }}</option> }
              </select>
            } @else {
              <span class="note">{{ label('MotionTrigger', s.trigger) }}</span>
            }
          </label>
          <label class="field"><span class="field__label">Effect</span>
            <select class="input" (change)="setEffect(value($event))" [disabled]="disabled()">
              @for (e of effects(); track e.id) { <option [value]="e.id" [selected]="e.id === effectId()">{{ e.name }}</option> }
              <option [value]="custom" [selected]="effectId() === custom">Custom - track by track</option>
            </select></label>
        </div>

        @if (effect(); as e) {
          <div class="spec__nums">
            <label class="field"><span class="field__label">Ease</span>
              <select class="input" (change)="setEffectTiming({ ease: value($event) })" [disabled]="disabled()">
                @for (k of eases; track k) { <option [value]="k" [selected]="k === e.ease">{{ label('EasingKind', k) }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Duration <em>ms</em></span>
              <input class="input" type="number" inputmode="numeric" [min]="limit.durationMs.min" [max]="limit.durationMs.max" [step]="limit.durationMs.step"
                [value]="e.durationMs" (change)="setEffectTiming({ durationMs: num($event, limit.durationMs, e.durationMs) })" [disabled]="disabled()" /></label>
            <label class="field"><span class="field__label">Delay <em>ms</em></span>
              <input class="input" type="number" inputmode="numeric" [min]="limit.delayMs.min" [max]="limit.delayMs.max" [step]="limit.delayMs.step"
                [value]="e.delayMs" (change)="setEffectTiming({ delayMs: num($event, limit.delayMs, e.delayMs) })" [disabled]="disabled()" /></label>
          </div>
        } @else {
          <fieldset class="spec__group">
            <legend class="field__label">Tracks <em>one per property that moves</em></legend>
            <ol class="spec__list">
              @for (t of s.tracks; track $index; let ti = $index, firstT = $first, lastT = $last) {
                <li class="spec__item">
                  <div class="spec__item-head">
                    <label class="field"><span class="field__label">Moves</span>
                      <select class="input" (change)="setProperty(ti, value($event))" [disabled]="disabled()">
                        @for (p of properties(); track p) {
                          <option [value]="p" [selected]="p === t.property" [disabled]="p !== t.property && used().includes(p)">{{ label('AnimatableProperty', p) }}</option>
                        }
                      </select></label>
                    <span class="actions">
                      <button class="ibtn ibtn--small" type="button" (click)="moveTrack(ti, -1)" [disabled]="disabled() || firstT" [attr.aria-label]="'Move the ' + label('AnimatableProperty', t.property) + ' track up'"><folio-icon name="chevron-up" /></button>
                      <button class="ibtn ibtn--small" type="button" (click)="moveTrack(ti, 1)" [disabled]="disabled() || lastT" [attr.aria-label]="'Move the ' + label('AnimatableProperty', t.property) + ' track down'"><folio-icon name="chevron-down" /></button>
                      <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeTrack(ti)" [disabled]="disabled() || s.tracks.length < 2" [attr.aria-label]="'Remove the ' + label('AnimatableProperty', t.property) + ' track'"><folio-icon name="trash" /></button>
                    </span>
                  </div>
                  <div class="spec__nums">
                    <label class="field"><span class="field__label">Duration <em>ms</em></span>
                      <input class="input" type="number" inputmode="numeric" [min]="limit.durationMs.min" [max]="limit.durationMs.max" [step]="limit.durationMs.step"
                        [value]="t.durationMs" (change)="patchTrack(ti, { durationMs: num($event, limit.durationMs, t.durationMs) })" [disabled]="disabled()" /></label>
                    <label class="field"><span class="field__label">Delay <em>ms</em></span>
                      <input class="input" type="number" inputmode="numeric" [min]="limit.delayMs.min" [max]="limit.delayMs.max" [step]="limit.delayMs.step"
                        [value]="t.delayMs" (change)="patchTrack(ti, { delayMs: num($event, limit.delayMs, t.delayMs) })" [disabled]="disabled()" /></label>
                  </div>
                  <ol class="spec__list spec__nested" [attr.aria-label]="'Keyframes of ' + label('AnimatableProperty', t.property)">
                    @for (k of t.keyframes; track $index; let ki = $index, firstK = $first, lastK = $last) {
                      <li class="spec__nums">
                        <label class="field"><span class="field__label">At <em>{{ firstK ? 'start' : lastK ? 'end' : '0 to 1' }}</em></span>
                          <input class="input" type="number" [min]="atMin(t, ki)" [max]="atMax(t, ki)" [step]="limit.progress.step" [value]="k.at"
                            (change)="patchKeyframe(ti, ki, { at: num($event, { min: atMin(t, ki), max: atMax(t, ki), step: limit.progress.step }, k.at) })" [disabled]="disabled() || firstK || lastK" /></label>
                        <label class="field"><span class="field__label">Value <em>{{ unit(t.property).unit }}</em></span>
                          <input class="input" type="number" [attr.min]="unit(t.property).rule.min ?? null" [attr.max]="unit(t.property).rule.max ?? null" [step]="unit(t.property).rule.step ?? 'any'"
                            [value]="k.value" (change)="patchKeyframe(ti, ki, { value: num($event, unit(t.property).rule, k.value) })" [disabled]="disabled()" /></label>
                        @if (!lastK) {
                          <label class="field"><span class="field__label">Ease to the next</span>
                            <select class="input" (change)="setEasing(ti, ki, value($event))" [disabled]="disabled()">
                              <option value="" [selected]="!k.easing">Default</option>
                              @for (e of options('EasingKind'); track e) { <option [value]="e" [selected]="e === k.easing?.kind">{{ label('EasingKind', e) }}</option> }
                            </select></label>
                        }
                        @if (!firstK && !lastK) {
                          <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeKeyframe(ti, ki)" [disabled]="disabled()" [attr.aria-label]="'Remove the keyframe at ' + k.at"><folio-icon name="trash" /></button>
                        }
                        @if (k.easing?.kind === 'Custom' && !lastK) {
                          @for (n of [0, 1, 2, 3]; track n) {
                            <label class="field"><span class="field__label">{{ bezierNames[n] }}</span>
                              <input class="input" type="number" [attr.min]="n % 2 === 0 ? 0 : null" [attr.max]="n % 2 === 0 ? 1 : null" step="0.01"
                                [value]="k.easing?.bezier?.[n] ?? 0" (change)="setBezier(ti, ki, n, $event)" [disabled]="disabled()" /></label>
                          }
                        }
                        @if (k.easing?.kind === 'Spring' && !lastK) {
                          @for (f of springFields; track f.key) {
                            <label class="field"><span class="field__label">{{ f.name }}</span>
                              <input class="input" type="number" [attr.min]="f.key === 'initialVelocity' ? null : limit.springPositive.min" step="0.1"
                                [value]="k.easing?.spring?.[f.key] ?? 0" (change)="setSpring(ti, ki, f.key, $event)" [disabled]="disabled()" /></label>
                          }
                        }
                      </li>
                    }
                  </ol>
                  <div class="actions"><button class="button button--quiet" type="button" (click)="addKeyframe(ti)" [disabled]="disabled()">Add a keyframe</button></div>
                </li>
              }
            </ol>
            <div class="actions"><button class="button button--quiet" type="button" (click)="addTrack()" [disabled]="disabled() || !free().length">Add a track</button></div>
          </fieldset>
        }

        @if (staggerable()) {
          <fieldset class="spec__group">
            <legend class="field__label">Items one after another</legend>
            <label class="check"><input type="checkbox" [checked]="!!s.stagger" (change)="setStagger(checked($event) ? defaultStagger() : null)" [disabled]="disabled()" /> Stagger the items instead of moving them together</label>
            @if (s.stagger; as g) {
              <div class="spec__nums">
                <label class="field"><span class="field__label">Gap between items <em>ms</em></span>
                  <input class="input" type="number" inputmode="numeric" [min]="limit.durationMs.min" [max]="limit.durationMs.max" [step]="limit.durationMs.step"
                    [value]="g.stepMs" (change)="patchStagger({ stepMs: num($event, limit.durationMs, g.stepMs) })" [disabled]="disabled()" /></label>
                <label class="field"><span class="field__label">Starting</span>
                  <select class="input" (change)="patchStagger({ from: value($event) })" [disabled]="disabled()">
                    @for (f of options('StaggerFrom'); track f) { <option [value]="f" [selected]="f === g.from">{{ label('StaggerFrom', f) }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Order</span>
                  <select class="input" (change)="patchStagger({ order: value($event) })" [disabled]="disabled()">
                    @for (o of options('StaggerOrder'); track o) { <option [value]="o" [selected]="o === g.order">{{ label('StaggerOrder', o) }}</option> }
                  </select></label>
              </div>
            }
          </fieldset>
        }

        @if (s.trigger === 'OnScrollProgress' || s.trigger === 'OnScrollEnter') {
          <fieldset class="spec__group">
            <legend class="field__label">Scroll range <em>0 as the part enters at the bottom, 1 as it leaves at the top</em></legend>
            @if (s.trigger === 'OnScrollEnter') {
              <label class="check"><input type="checkbox" [checked]="!!s.scroll" (change)="setScroll(checked($event) ? defaultScroll() : null)" [disabled]="disabled()" /> Set where in the scroll it plays</label>
            }
            @if (s.scroll; as r) {
              <div class="spec__nums">
                <label class="field"><span class="field__label">Starts at</span>
                  <input class="input" type="number" [min]="0" [max]="r.end - limit.progress.step" [step]="limit.progress.step" [value]="r.start"
                    (change)="patchScroll({ start: num($event, { min: 0, max: r.end - limit.progress.step, step: limit.progress.step }, r.start) })" [disabled]="disabled()" /></label>
                <label class="field"><span class="field__label">Ends at</span>
                  <input class="input" type="number" [min]="r.start + limit.progress.step" [max]="1" [step]="limit.progress.step" [value]="r.end"
                    (change)="patchScroll({ end: num($event, { min: r.start + limit.progress.step, max: 1, step: limit.progress.step }, r.end) })" [disabled]="disabled()" /></label>
              </div>
              <div class="actions">
                <label class="check"><input type="checkbox" [checked]="r.scrub" (change)="patchScroll({ scrub: checked($event), snap: checked($event) ? false : r.snap })" [disabled]="disabled()" /> Follow the scroll exactly</label>
                <label class="check"><input type="checkbox" [checked]="r.pin" (change)="patchScroll({ pin: checked($event) })" [disabled]="disabled()" /> Hold it in place while it plays</label>
                <label class="check"><input type="checkbox" [checked]="r.snap" (change)="patchScroll({ snap: checked($event), scrub: checked($event) ? false : r.scrub })" [disabled]="disabled()" /> Snap the page to it</label>
              </div>
            }
          </fieldset>
        }

        @if (!fallbackMode() && !safe()) {
          <fieldset class="spec__group">
            <legend class="field__label">For readers who asked for less motion</legend>
            <p class="note">{{ s.reducedMotionFallback ? fallbackSummary() : 'Nothing yet.' }}</p>
            <label class="check"><input type="checkbox" [checked]="ownFallback()" (change)="setOwnFallback(checked($event))" [disabled]="disabled()" /> Write my own version instead of the automatic fade</label>
            @if (ownFallback()) {
              <div class="spec__nested">
                <folio-motion-spec-form [spec]="s.reducedMotionFallback ?? null" (specChange)="setFallback($event)" [fallbackMode]="true" [clearable]="false" [peek]="false" [disabled]="disabled()" />
              </div>
            } @else if (!s.reducedMotionFallback) {
              <div class="actions"><button class="button button--quiet" type="button" (click)="commit(s)" [disabled]="disabled()">Write the fade</button></div>
            }
          </fieldset>
        }

        @if (!fallbackMode()) {
          @for (i of issues(); track i) { <p class="note note--bad" role="alert">{{ i }}</p> }
        }
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="reset()" [disabled]="disabled()">Reset to default</button>
          @if (clearable()) { <button class="button button--quiet" type="button" (click)="spec.set(null)" [disabled]="disabled()">{{ clearText() }}</button> }
        </div>
        @if (peek()) { <folio-json-peek [value]="s" /> }
      } @else {
        <p class="note">{{ noneText() }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reset()" [disabled]="disabled()">{{ addText() }}</button></div>
      }
    </div>
  `
})
export class MotionSpecForm extends SpecFormBase {
  readonly spec = model<MotionSpec | null>(null);
  readonly disabled = input(false);
  readonly clearable = input(true);
  readonly peek = input(true);
  /** The triggers this place accepts - a card's hover motion only plays on hover. Null is all of them. */
  readonly triggers = input<readonly string[] | null>(null);
  /** Whether the motion is played on several items, so a stagger means something. */
  readonly staggerable = input(true);
  /** This is a reduced-motion version: only the safe properties, and no version of its own. */
  readonly fallbackMode = input(false);
  readonly noneText = input('No motion: it rests where it is drawn.');
  readonly addText = input('Give it motion');
  readonly clearText = input('None');

  readonly custom = CUSTOM;
  readonly eases = EFFECT_EASES;
  readonly bezierNames = ['First handle across (0-1)', 'First handle up', 'Second handle across (0-1)', 'Second handle up'];
  readonly springFields: readonly { key: 'mass' | 'stiffness' | 'damping' | 'initialVelocity'; name: string }[] = [
    { key: 'mass', name: 'Mass' }, { key: 'stiffness', name: 'Stiffness' }, { key: 'damping', name: 'Damping' }, { key: 'initialVelocity', name: 'Starting speed' }
  ];
  defaultStagger = defaultStagger;
  defaultScroll = defaultScroll;

  /** The owner chose Custom while the tracks still read as an effect; kept until they choose an effect again. */
  private readonly forcedCustom = signal(false);
  /** The owner's own choice about the reduced-motion version; null until they make one. */
  private readonly ownChoice = signal<boolean | null>(null);

  readonly summary = computed(() => motionSummary(this.spec()));
  readonly fallbackSummary = computed(() => motionSummary(this.spec()?.reducedMotionFallback));
  readonly issues = computed(() => motionIssues(this.spec(), this.fallbackMode()));
  readonly safe = computed(() => { const s = this.spec(); return !s || isReducedSafe(s); });

  readonly triggerChoices = computed(() => {
    const allowed = this.triggers();
    return allowed ? this.options('MotionTrigger').filter(t => allowed.includes(t)) : this.options('MotionTrigger');
  });
  readonly properties = computed(() => this.fallbackMode() ? this.options('AnimatableProperty').filter(p => REDUCED_SAFE.includes(p)) : this.options('AnimatableProperty'));
  readonly used = computed(() => (this.spec()?.tracks ?? []).map(t => t.property));
  readonly free = computed(() => this.properties().filter(p => !this.used().includes(p)));

  /** The effects that suit the trigger and, for a reduced-motion version, move only safe properties. */
  readonly effects = computed(() => {
    const s = this.spec();
    const rest = s ? restsAtStart(s.trigger) : false;
    return EFFECTS.filter(e => e.rest === rest && (!this.fallbackMode() || e.moves.every(([p]) => REDUCED_SAFE.includes(p))));
  });
  readonly effect = computed(() => {
    const s = this.spec();
    if (!s || this.forcedCustom()) return null;
    const e = effectOf(s);
    return e && this.effects().some(x => x.id === e.id) ? e : null;
  });
  readonly effectId = computed(() => this.effect()?.id ?? CUSTOM);

  readonly ownFallback = computed(() => {
    const choice = this.ownChoice();
    if (choice !== null) return choice;
    const s = this.spec();
    return !!s?.reducedMotionFallback && !sameJson(s.reducedMotionFallback, autoFallback(s));
  });

  unit = unitOf;

  /**
   * Every change goes out through here: the scroll range the trigger allows, and the reduced-motion
   * version kept as the domain requires - none when the motion is already safe, the automatic fade
   * unless the owner writes their own.
   */
  commit(next: MotionSpec): void {
    const s: MotionSpec = { ...next, scroll: scrollFor(next.trigger, next.scroll) };
    if (this.fallbackMode() || isReducedSafe(s)) s.reducedMotionFallback = null;
    else if (!this.ownFallback() || !s.reducedMotionFallback) s.reducedMotionFallback = autoFallback(s);
    this.spec.set(s);
  }

  reset(): void {
    this.forcedCustom.set(false);
    this.ownChoice.set(null);
    const allowed = this.triggerChoices();
    const fresh = defaultMotion(allowed.includes('OnInView') ? 'OnInView' : allowed[0] ?? 'OnInView');
    this.commit(fresh);
  }

  setTrigger(trigger: string): void {
    const s = this.spec();
    if (!s) return;
    const e = this.effect();
    let tracks = s.tracks;
    // An effect that does not suit the new trigger - a fade-in on hover - becomes the first that does.
    if (e && restsAtStart(trigger) !== restsAtStart(s.trigger)) {
      const first = EFFECTS.find(x => x.rest === restsAtStart(trigger) && (!this.fallbackMode() || x.moves.every(([p]) => REDUCED_SAFE.includes(p))));
      if (first) tracks = effectTracks(first.id, e.durationMs, e.delayMs, e.ease);
    }
    this.commit({ ...s, trigger, tracks });
  }

  setEffect(id: string): void {
    const s = this.spec();
    if (!s) return;
    if (id === CUSTOM) { this.forcedCustom.set(true); return; }
    this.forcedCustom.set(false);
    const now = this.effect() ?? { durationMs: s.tracks[0]?.durationMs ?? 400, delayMs: s.tracks[0]?.delayMs ?? 0, ease: 'Standard' };
    this.commit({ ...s, tracks: effectTracks(id, now.durationMs, now.delayMs, now.ease) });
  }

  setEffectTiming(change: Partial<{ durationMs: number; delayMs: number; ease: string }>): void {
    const s = this.spec();
    const e = this.effect();
    if (!s || !e) return;
    const t = { ...e, ...change };
    this.commit({ ...s, tracks: effectTracks(t.id, t.durationMs, t.delayMs, t.ease) });
  }

  setStagger(stagger: Stagger | null): void {
    const s = this.spec();
    if (s) this.commit({ ...s, stagger });
  }

  patchStagger(change: Partial<Stagger>): void {
    const g = this.spec()?.stagger;
    if (g) this.setStagger({ ...g, ...change });
  }

  setScroll(scroll: ScrollBinding | null): void {
    const s = this.spec();
    if (s) this.commit({ ...s, scroll });
  }

  patchScroll(change: Partial<ScrollBinding>): void {
    const r = this.spec()?.scroll;
    if (r) this.setScroll({ ...r, ...change });
  }

  setOwnFallback(own: boolean): void {
    this.ownChoice.set(own);
    const s = this.spec();
    if (s) this.commit({ ...s, reducedMotionFallback: own ? s.reducedMotionFallback ?? autoFallback(s) : null });
  }

  setFallback(fallback: MotionSpec | null): void {
    const s = this.spec();
    if (s) this.commit({ ...s, reducedMotionFallback: fallback });
  }

  // --- tracks ---

  private tracks(change: (tracks: MotionTrack[]) => MotionTrack[]): void {
    const s = this.spec();
    if (s) this.commit({ ...s, tracks: change([...s.tracks]) });
  }

  patchTrack(i: number, change: Partial<MotionTrack>): void {
    this.tracks(list => list.map((t, j) => (j === i ? { ...t, ...change } : t)));
  }

  /** A new property starts from its own sensible values: a rotation in degrees, not an opacity's 0 to 1. */
  setProperty(i: number, property: string): void {
    this.tracks(list => list.map((t, j) => {
      if (j !== i) return t;
      const u = unitOf(property);
      const last = t.keyframes.length - 1;
      return { ...t, property, keyframes: t.keyframes.map((k, n) => ({ ...k, value: n === 0 ? u.from : n === last ? u.to : u.from + (u.to - u.from) * k.at })) };
    }));
  }

  addTrack(): void {
    const property = this.free()[0];
    const first = this.spec()?.tracks[0];
    if (property) this.tracks(list => [...list, defaultTrack(property, first?.durationMs ?? 400)]);
  }

  removeTrack(i: number): void { this.tracks(list => list.filter((_, j) => j !== i)); }
  moveTrack(i: number, by: -1 | 1): void { this.tracks(list => moved(list, i, by)); }

  // --- keyframes ---

  private keyframes(ti: number, change: (k: Keyframe[]) => Keyframe[]): void {
    this.tracks(list => list.map((t, j) => (j === ti ? { ...t, keyframes: change([...t.keyframes]) } : t)));
  }

  /** A keyframe between two others stays strictly between them, as the domain requires. */
  atMin(t: MotionTrack, i: number): number { return i === 0 ? 0 : Number((t.keyframes[i - 1].at + this.limit.progress.step).toFixed(2)); }
  atMax(t: MotionTrack, i: number): number { return i === t.keyframes.length - 1 ? 1 : Number((t.keyframes[i + 1].at - this.limit.progress.step).toFixed(2)); }

  patchKeyframe(ti: number, ki: number, change: Partial<Keyframe>): void {
    this.keyframes(ti, list => list.map((k, j) => (j === ki ? { ...k, ...change } : k)));
  }

  /** Halfway between the last two keyframes, at the value the track has there; none when they are too close. */
  addKeyframe(ti: number): void {
    this.keyframes(ti, list => {
      const n = list.length;
      const a = list[n - 2], b = list[n - 1];
      const at = Number(((a.at + b.at) / 2).toFixed(2));
      if (at <= a.at || at >= b.at) return list;
      return [...list.slice(0, n - 1), { at, value: Number(((a.value + b.value) / 2).toFixed(3)), easing: null }, b];
    });
  }

  removeKeyframe(ti: number, ki: number): void { this.keyframes(ti, list => list.filter((_, j) => j !== ki)); }

  setEasing(ti: number, ki: number, kind: string): void {
    const easing: Easing | null = !kind ? null
      : kind === 'Custom' ? { kind, bezier: [0.2, 0, 0, 1], spring: null }
      : kind === 'Spring' ? { kind, bezier: null, spring: { mass: 1, stiffness: 170, damping: 26, initialVelocity: 0 } }
      : { kind, bezier: null, spring: null };
    this.patchKeyframe(ti, ki, { easing });
  }

  setBezier(ti: number, ki: number, n: number, e: Event): void {
    const k = this.spec()?.tracks[ti]?.keyframes[ki];
    const bezier = [...(k?.easing?.bezier ?? [0.2, 0, 0, 1])];
    bezier[n] = this.num(e, n % 2 === 0 ? this.limit.bezierX : this.limit.bezierY, bezier[n]);
    this.patchKeyframe(ti, ki, { easing: { kind: 'Custom', bezier, spring: null } });
  }

  setSpring(ti: number, ki: number, key: 'mass' | 'stiffness' | 'damping' | 'initialVelocity', e: Event): void {
    const k = this.spec()?.tracks[ti]?.keyframes[ki];
    const spring = { mass: 1, stiffness: 170, damping: 26, initialVelocity: 0, ...(k?.easing?.spring ?? {}) };
    spring[key] = this.num(e, key === 'initialVelocity' ? this.limit.springVelocity : this.limit.springPositive, spring[key]);
    this.patchKeyframe(ti, ki, { easing: { kind: 'Spring', bezier: null, spring } });
  }
}
