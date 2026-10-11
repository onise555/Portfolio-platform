import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { DestroyRef, Directive, ElementRef, PLATFORM_ID, afterNextRender, effect, inject, input } from '@angular/core';
import type { components } from '../../core/api/schema';
import { MotionSpec } from '../../core/api/models';

type Schemas = components['schemas'];
type Easing = Schemas['EasingDto'];
type Track = Schemas['MotionTrackDto'];

/**
 * The composition engine's motion half: a `MotionSpec` played with the Web Animations API.
 *
 * Every track of a spec is merged into one keyframe list over the longest track's time - so a
 * TranslateY and a Scale compose into one `transform` instead of the second overriding the
 * first - with each track's own delay and duration placed on that common timeline. The trigger
 * decides when it plays: on load, on entering the viewport (once, or every time it is in view),
 * on hover and press (forward in, back out), bound to scroll progress (scrubbed between the
 * binding's start and end, pinned and snapped when it says so), or continuously. A stagger
 * spreads it over the items in the order the owner chose.
 *
 * Reduced motion is the domain's rule made visible: a reader who asked for less sees the spec's
 * `reducedMotionFallback` - which the domain requires whenever the spec moves anything beyond
 * opacity, brightness and saturation - and nothing at all when there is none.
 *
 * Browser only. The server renders the content where it rests, so nothing is hidden from a
 * crawler or a reader without script, and the browser takes it from there.
 */
@Directive({ selector: '[folioMotion]' })
export class FolioMotion {
  /** One spec, or several - a card's enter, hover and press each carry their own trigger. */
  readonly folioMotion = input<MotionSpec | readonly (MotionSpec | null | undefined)[] | null | undefined>(null);
  /** The element itself, or the items it holds (`.spec-items > *`, else its children), staggered. */
  readonly motionTarget = input<'self' | 'items'>('self');

  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private teardown: (() => void)[] = [];
  private rendered = false;

  constructor() {
    if (!this.browser) return;
    afterNextRender(() => {
      this.rendered = true;
      this.start();
    });
    effect(() => {
      this.folioMotion();
      this.motionTarget();
      if (this.rendered) this.start();
    });
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  private start(): void {
    this.stop();
    const win = this.document.defaultView;
    if (!win || typeof Element.prototype.animate !== 'function') return;
    const query = win.matchMedia?.('(prefers-reduced-motion: reduce)');
    const reduced = query?.matches ?? false;

    const value = this.folioMotion();
    const specs = (Array.isArray(value) ? value : [value]) as (MotionSpec | null | undefined)[];
    // A reader who turns reduced motion on mid-visit gets the fallback at once - a running or an
    // in-view animation does not play on in full until something re-renders - and the spec back
    // when it is turned off.
    if (query && specs.some(s => !!s)) {
      const changed = () => this.start();
      query.addEventListener('change', changed);
      this.teardown.push(() => query.removeEventListener('change', changed));
    }
    for (const asked of specs) {
      const spec = asked ? (reduced ? asked.reducedMotionFallback ?? null : asked) : null;
      if (!spec || !spec.tracks?.length) continue;
      new MotionPlayer(this.document, { push: fn => this.teardown.push(fn) }).play(spec, this.targets());
    }
  }

  private stop(): void {
    for (const t of this.teardown) t();
    this.teardown = [];
  }

  private targets(): HTMLElement[] {
    const el = this.host.nativeElement as HTMLElement;
    if (this.motionTarget() === 'self') return [el];
    const items = el.querySelector('.spec-items');
    return Array.from((items ?? el).children) as HTMLElement[];
  }
}

/**
 * One spec played on a set of elements, every animation and listener it starts handed to
 * `teardown`. The directive uses it for a section's or a block's motion; `LayoutBehaviours`
 * uses it for a card spec's motions on the items of any list.
 */
export class MotionPlayer {
  constructor(private readonly document: Document, private readonly teardown: { push(fn: () => void): unknown }) {}

  play(spec: MotionSpec, targets: HTMLElement[]): void {
    const { keyframes, duration } = compose(spec.tracks);
    if (!keyframes.length || duration <= 0) return;
    const delays = stagger(spec, targets.length);
    const make = (el: HTMLElement, i: number, options: KeyframeAnimationOptions = {}) => {
      const anim = el.animate(keyframes, { duration, delay: delays[i], fill: 'both', ...options });
      this.teardown.push(() => anim.cancel());
      return anim;
    };

    switch (spec.trigger) {
      case 'OnLoad':
        targets.forEach((el, i) => make(el, i));
        break;

      case 'Continuous':
        targets.forEach((el, i) => make(el, i, { iterations: Infinity, direction: 'alternate' }));
        break;

      case 'OnScrollEnter':
      case 'OnInView': {
        const once = spec.trigger === 'OnScrollEnter';
        const anims = targets.map((el, i) => { const a = make(el, i); a.pause(); a.currentTime = 0; return a; });
        const io = new IntersectionObserver(entries => {
          for (const entry of entries) {
            const i = targets.indexOf(entry.target as HTMLElement);
            if (i < 0) continue;
            if (entry.isIntersecting) {
              anims[i].playbackRate = 1;
              anims[i].play();
              if (once) io.unobserve(entry.target);
            } else if (!once) {
              anims[i].pause();
              anims[i].currentTime = 0;
            }
          }
        }, { threshold: 0.15 });
        targets.forEach(el => io.observe(el));
        this.teardown.push(() => io.disconnect());
        break;
      }

      // A keyboard reader gets the same motion as a pointer: hover is also focus arriving inside the
      // element (and leaving it), press is also Enter or Space held down on it.
      case 'OnHover':
      case 'OnPress': {
        const hover = spec.trigger === 'OnHover';
        targets.forEach((el, i) => {
          const a = make(el, i, { delay: 0 });
          a.pause();
          a.currentTime = 0;
          const forward = () => { a.playbackRate = 1; a.play(); };
          const back = () => { a.playbackRate = -1; a.play(); };
          const left = (e: Event) => { if (!el.contains((e as FocusEvent).relatedTarget as Node | null)) back(); };
          const keyDown = (e: Event) => { const k = (e as KeyboardEvent).key; if ((k === 'Enter' || k === ' ') && !(e as KeyboardEvent).repeat) forward(); };
          const keyUp = (e: Event) => { const k = (e as KeyboardEvent).key; if (k === 'Enter' || k === ' ') back(); };
          const listeners: [string, (e: Event) => void][] = hover
            ? [['pointerenter', forward], ['pointerleave', back], ['focusin', forward], ['focusout', left]]
            : [['pointerdown', forward], ['pointerup', back], ['pointerleave', back], ['keydown', keyDown], ['keyup', keyUp], ['focusout', left]];
          for (const [type, fn] of listeners) el.addEventListener(type, fn);
          this.teardown.push(() => { for (const [type, fn] of listeners) el.removeEventListener(type, fn); });
        });
        break;
      }

      case 'OnScrollProgress':
        this.bindToScroll(spec, targets, make);
        break;
    }
  }

  /**
   * Progress through the viewport, 0 as the element's top enters at the bottom and 1 as its
   * bottom leaves at the top, mapped onto the binding's start and end. Scrubbed, the animation's
   * time follows it; otherwise crossing the start plays it once.
   */
  private bindToScroll(
    spec: MotionSpec, targets: HTMLElement[],
    make: (el: HTMLElement, i: number, options?: KeyframeAnimationOptions) => Animation
  ): void {
    const win = this.document.defaultView!;
    const binding = spec.scroll ?? { start: 0, end: 1, scrub: true, pin: false, snap: false };
    const anims = targets.map((el, i) => { const a = make(el, i, { delay: 0 }); a.pause(); a.currentTime = 0; return a; });
    const total = Number(anims[0]?.effect?.getComputedTiming().duration ?? 0);

    if (binding.pin) targets.forEach(el => { el.style.position = 'sticky'; el.style.top = '0'; });
    if (binding.snap) {
      targets.forEach(el => (el.style.scrollSnapAlign = 'start'));
      this.document.documentElement.style.scrollSnapType = 'y proximity';
      this.teardown.push(() => (this.document.documentElement.style.scrollSnapType = ''));
    }

    const span = Math.max(binding.end - binding.start, 0.0001);
    const update = () => {
      const vh = win.innerHeight || 1;
      targets.forEach((el, i) => {
        const rect = el.getBoundingClientRect();
        const through = (vh - rect.top) / (vh + rect.height);
        const p = Math.min(Math.max((through - binding.start) / span, 0), 1);
        if (binding.scrub) anims[i].currentTime = p * total;
        else if (p > 0 && anims[i].playState !== 'running' && anims[i].currentTime === 0) anims[i].play();
      });
    };
    update();
    win.addEventListener('scroll', update, { passive: true });
    win.addEventListener('resize', update, { passive: true });
    this.teardown.push(() => {
      win.removeEventListener('scroll', update);
      win.removeEventListener('resize', update);
    });
  }
}

// --- the tracks as one timeline -------------------------------------------------------------

interface Point { at: number; value: number; easing?: Easing | null }

/**
 * Every track on one timeline: each keyframe placed at its track's delay plus its share of its
 * track's duration, every track's value read at every offset any track has, and the values
 * written as the CSS properties they move.
 */
export function compose(tracks: readonly Track[]): { keyframes: Keyframe[]; duration: number } {
  const duration = Math.max(0, ...tracks.map(t => t.delayMs + t.durationMs));
  if (duration <= 0) return { keyframes: [], duration: 0 };

  const placed = tracks
    .filter(t => t.keyframes?.length)
    .map(t => ({
      property: t.property,
      points: [...t.keyframes]
        .sort((a, b) => a.at - b.at)
        .map(k => ({ at: (t.delayMs + k.at * t.durationMs) / duration, value: k.value, easing: k.easing }) as Point)
    }));

  const offsets = [...new Set([0, 1, ...placed.flatMap(t => t.points.map(p => round(p.at)))])].sort((a, b) => a - b);

  const keyframes = offsets.map(offset => {
    const values: Record<string, number> = {};
    let easing: string | undefined;
    for (const t of placed) {
      values[t.property] = valueAt(t.points, offset);
      const exact = t.points.find(p => round(p.at) === offset && p.easing);
      if (exact && !easing) easing = easingCss(exact.easing!);
    }
    return { offset, ...css(values), ...(easing ? { easing } : {}) } as Keyframe;
  });

  return { keyframes, duration };
}

function round(n: number): number {
  return Math.round(Math.min(Math.max(n, 0), 1) * 10000) / 10000;
}

/** A track's value at an offset: held before its first keyframe and after its last, linear between. */
function valueAt(points: Point[], offset: number): number {
  if (offset <= points[0].at) return points[0].value;
  const last = points[points.length - 1];
  if (offset >= last.at) return last.value;
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1], b = points[i];
    if (offset <= b.at) {
      const f = b.at === a.at ? 1 : (offset - a.at) / (b.at - a.at);
      return a.value + (b.value - a.value) * f;
    }
  }
  return last.value;
}

/** The domain's animatable properties as the CSS that moves them; transforms and filters composed. */
function css(values: Record<string, number>): Record<string, string> {
  const out: Record<string, string> = {};
  const transform: string[] = [];
  const filter: string[] = [];
  if ('Perspective' in values) transform.push(`perspective(${values['Perspective']}px)`);
  const tx = values['TranslateX'] ?? 0, ty = values['TranslateY'] ?? 0, tz = values['TranslateZ'] ?? 0;
  if ('TranslateX' in values || 'TranslateY' in values || 'TranslateZ' in values) transform.push(`translate3d(${tx}px, ${ty}px, ${tz}px)`);
  if ('RotateX' in values) transform.push(`rotateX(${values['RotateX']}deg)`);
  if ('RotateY' in values) transform.push(`rotateY(${values['RotateY']}deg)`);
  if ('RotateZ' in values) transform.push(`rotateZ(${values['RotateZ']}deg)`);
  if ('Scale' in values) transform.push(`scale(${values['Scale']})`);
  if ('SkewX' in values) transform.push(`skewX(${values['SkewX']}deg)`);
  if ('SkewY' in values) transform.push(`skewY(${values['SkewY']}deg)`);
  if ('Blur' in values) filter.push(`blur(${values['Blur']}px)`);
  if ('Brightness' in values) filter.push(`brightness(${values['Brightness']})`);
  if ('Saturate' in values) filter.push(`saturate(${values['Saturate']})`);
  if (transform.length) out['transform'] = transform.join(' ');
  if (filter.length) out['filter'] = filter.join(' ');
  if ('Opacity' in values) out['opacity'] = String(values['Opacity']);
  if ('ClipPath' in values) out['clipPath'] = `inset(0 0 ${values['ClipPath']}% 0)`;
  if ('LetterSpacing' in values) out['letterSpacing'] = `${values['LetterSpacing']}em`;
  if ('PathOffset' in values) out['offsetDistance'] = `${values['PathOffset']}%`;
  return out;
}

/** An easing as CSS: the named curves, the owner's own bezier, a spring sampled into `linear()`. */
export function easingCss(e: Easing): string {
  switch (e.kind) {
    case 'Linear': return 'linear';
    case 'Standard': return 'cubic-bezier(0.2, 0, 0, 1)';
    case 'Emphasized': return 'cubic-bezier(0.3, 0, 0, 1)';
    case 'Custom':
      return e.bezier?.length === 4 ? `cubic-bezier(${e.bezier.join(', ')})` : 'ease';
    case 'Spring':
      return e.spring ? spring(e.spring) : 'ease-out';
    default: return 'ease';
  }
}

/** A damped spring from 0 to 1, simulated and written as `linear()` stops where the browser has it. */
function spring(s: Schemas['SpringDto']): string {
  if (typeof CSS === 'undefined' || !CSS.supports?.('animation-timing-function', 'linear(0, 1)')) return 'cubic-bezier(0.34, 1.56, 0.64, 1)';
  const mass = Math.max(s.mass, 0.01), k = Math.max(s.stiffness, 0.01), c = Math.max(s.damping, 0);
  let x = 0, v = s.initialVelocity;
  const steps = 48, dt = 1 / 60;
  const stops: string[] = [];
  // Simulated long enough to settle, then sampled evenly over that time.
  const samples: number[] = [];
  for (let i = 0; i < 600; i++) {
    const a = (-k * (x - 1) - c * v) / mass;
    v += a * dt;
    x += v * dt;
    samples.push(x);
    if (i > 30 && Math.abs(x - 1) < 0.001 && Math.abs(v) < 0.001) break;
  }
  for (let i = 0; i <= steps; i++) stops.push(samples[Math.round((i / steps) * (samples.length - 1))].toFixed(3));
  stops[stops.length - 1] = '1';
  return `linear(0, ${stops.slice(1).join(', ')})`;
}

/** The last rank that waits a step longer than the one before it: the sixth item, as the sheet staggers a list. */
const STAGGER_STEPS = 5;

/**
 * Each target's delay: the stagger step times its rank in the order the owner chose - for the
 * first six; the rest arrive with the sixth, so a long list does not keep the reader waiting for
 * its tail.
 */
export function stagger(spec: MotionSpec, count: number): number[] {
  const s = spec.stagger;
  if (!s || count < 2) return Array.from({ length: count }, () => 0);
  const mid = (count - 1) / 2;
  const rank = (i: number) => {
    switch (s.from) {
      case 'Last': return count - 1 - i;
      case 'Center': return Math.abs(i - mid);
      case 'Edges': return mid - Math.abs(i - mid);
      default: return i;
    }
  };
  let ranks = Array.from({ length: count }, (_, i) => rank(i));
  if (s.order === 'Random') {
    // Shuffled, but the same way every time: a page that reorders its entrance on each visit
    // reads as broken, not lively.
    const keyed = ranks.map((_, i) => ({ i, key: Math.abs(Math.sin((i + 1) * 12.9898) * 43758.5453) % 1 }));
    keyed.sort((a, b) => a.key - b.key);
    ranks = new Array<number>(count);
    keyed.forEach((k, position) => (ranks[k.i] = position));
  }
  return ranks.map(r => Math.round(Math.min(r, STAGGER_STEPS) * s.stepMs));
}
