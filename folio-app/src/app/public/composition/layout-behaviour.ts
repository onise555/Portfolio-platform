import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject } from '@angular/core';
import type { components } from '../../core/api/schema';
import { LayoutSpec, MotionSpec } from '../../core/api/models';
import { iconElement, type IconName } from 'design';
import { copy } from '../copy';
import type { SpecSet } from './composition';
import { MotionPlayer } from './motion';

type CarouselSpec = components['schemas']['CarouselSpecDto'];

/** Where a responsive override starts. The domain's four, the site's own widths. */
export const BREAKPOINTS: Record<string, number> = { Sm: 480, Md: 768, Lg: 1024, Xl: 1440 };
export const ORDER = ['Sm', 'Md', 'Lg', 'Xl'];

/** The carousel a spec names when it names none of its own options: the domain's defaults. */
const PLAIN_CAROUSEL: CarouselSpec = {
  axis: 'Horizontal', loop: false, snapAlign: 'Start', perspectivePx: 0, depth: 0,
  autoplayMs: null, dragInertia: 0, tiltDeg: 0, wheel: 'ScrollPage',
  reflection: false, floorShadow: true, dimBack: 0.55, frontScale: 1
};

/** How fast a glide dies away, per 16 ms frame: the inertia decides how fast it starts. */
const GLIDE_DECAY = 0.95;
/** How far a pointer moves before a press becomes a drag, so a click on a card is still a click. */
const DRAG_THRESHOLD = 6;

/**
 * The half of a composition a stylesheet cannot say: a carousel's controls, autoplay, drag and
 * wheel, a marquee's pause, a 3D scene's camera following the pointer and the scroll, and a card
 * spec's enter, hover and press motions on the items of any list.
 *
 * `CompositionStyles` registers every class it writes; when the class needs any of these - at
 * any width - the elements carrying it are found as they reach the page and given their
 * behaviour, and lose it as they leave. Inside the admin's preview (`[data-folio-preview]`) the
 * breakpoints are read against the preview pane's width, as its stylesheet's are. A watcher on the document rather than a directive
 * on each host, because a layout reaches the page through several hosts (the section host, the
 * block host, a gallery facet) and the class is the one thing they share. Browser only: the
 * server renders the strip as the stylesheet lays it out, scrollable with or without script.
 */
@Injectable({ providedIn: 'root' })
export class LayoutBehaviours {
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly specs = new Map<string, SpecSet>();
  private readonly attached = new Map<Element, Behaviour>();
  private observer: MutationObserver | null = null;
  private pending = false;

  register(cls: string, specs: SpecSet): void {
    if (!this.browser || this.specs.has(cls) || !needs(specs)) return;
    this.specs.set(cls, specs);
    this.watch();
    this.schedule();
  }

  private watch(): void {
    if (this.observer || typeof MutationObserver === 'undefined' || !this.document.body) return;
    this.observer = new MutationObserver(() => this.schedule());
    this.observer.observe(this.document.body, { childList: true, subtree: true });
    writeUiStyles(this.document);
  }

  /** Once per frame at most, and after hydration has placed the server's nodes. */
  private schedule(): void {
    const win = this.document.defaultView;
    if (this.pending || !win) return;
    this.pending = true;
    win.requestAnimationFrame(() => {
      this.pending = false;
      this.sync();
    });
  }

  private sync(): void {
    for (const [el, b] of this.attached) {
      if (!el.isConnected || !el.classList.contains(b.cls)) {
        b.destroy();
        this.attached.delete(el);
      }
    }
    for (const [cls, specs] of this.specs) {
      for (const el of Array.from(this.document.getElementsByClassName(cls))) {
        if (!this.attached.has(el)) this.attached.set(el, new Behaviour(el as HTMLElement, cls, specs, this.document));
      }
    }
  }
}

/** Whether a composition needs script: a carousel, a marquee or a scene at some width, or card motions. */
function needs(specs: SpecSet): boolean {
  const l = specs.layout;
  const p = (x: LayoutSpec) => x.primitive === 'Carousel' || x.primitive === 'Marquee' || x.primitive === 'Scene3D';
  const c = specs.card;
  return (!!l && (p(l) || (l.responsive ?? []).some(o => p(o.layout)))) || !!(c && (c.enter || c.hover || c.press));
}

/** The layout in force at a width: the base, or the widest override reached. */
function activeLayout(l: LayoutSpec, width: number): LayoutSpec {
  let active = l;
  const overrides = [...(l.responsive ?? [])]
    .filter(o => BREAKPOINTS[o.breakpoint])
    .sort((a, b) => ORDER.indexOf(a.breakpoint) - ORDER.indexOf(b.breakpoint));
  for (const o of overrides) if (width >= BREAKPOINTS[o.breakpoint]) active = o.layout;
  return active;
}

/**
 * One element's behaviour, rebuilt whenever its width crosses a breakpoint, the motion preference
 * changes, its list's items change (a page of testimonials, a filtered list), or the list itself is
 * replaced - a section drawn first as its loading outline and then as its items has a new list, and
 * a carousel left on the outline's would have no controls on the real one.
 */
class Behaviour {
  private teardown: (() => void)[] = [];
  private queries: (() => void)[] = [];
  private readonly box: HTMLElement | null;
  private active = '';
  private frame = 0;
  /** The list the behaviour was last built on. */
  private track: HTMLElement | null = null;

  constructor(private readonly scope: HTMLElement, readonly cls: string, private readonly specs: SpecSet, private readonly doc: Document) {
    const win = doc.defaultView!;
    this.box = scope.closest('[data-folio-preview]');
    const layout = specs.layout;
    const widths = this.box ? [] : (layout?.responsive ?? []).filter(o => BREAKPOINTS[o.breakpoint]).map(o => `(min-width:${BREAKPOINTS[o.breakpoint]}px)`);
    const media = ['(prefers-reduced-motion: reduce)', ...widths].map(q => win.matchMedia(q));
    const again = () => this.build();
    for (const m of media) {
      m.addEventListener('change', again);
      this.queries.push(() => m.removeEventListener('change', again));
    }
    if (this.box && typeof ResizeObserver !== 'undefined') {
      // The preview pane switches between phone and desktop widths; rebuilt only when that changes the layout in force.
      const ro = new ResizeObserver(() => { if (this.activeKey() !== this.active) this.build(); });
      ro.observe(this.box);
      this.queries.push(() => ro.disconnect());
    }
    if (typeof MutationObserver !== 'undefined') {
      // Rebuilt when the list is another element, or its items changed - not for what the behaviour
      // itself adds beside the list (the controls) or what changes inside an item (a picture arriving).
      const mo = new MutationObserver(records => {
        if (this.findTrack() === this.track && !records.some(r => r.target === this.track)) return;
        cancelAnimationFrame(this.frame);
        this.frame = win.requestAnimationFrame(() => this.build());
      });
      mo.observe(scope, { childList: true, subtree: true });
      this.queries.push(() => { mo.disconnect(); cancelAnimationFrame(this.frame); });
    }
    this.build();
  }

  private findTrack(): HTMLElement | null {
    return (this.scope.classList.contains('spec-items') ? this.scope : this.scope.querySelector('.spec-items')) as HTMLElement | null;
  }

  private width(): number { return this.box ? this.box.clientWidth : this.doc.defaultView!.innerWidth; }
  private activeKey(): string { return this.specs.layout ? JSON.stringify(activeLayout(this.specs.layout, this.width())) : ''; }

  destroy(): void {
    this.clear();
    for (const q of this.queries) q();
    this.queries = [];
  }

  private clear(): void {
    for (const t of this.teardown.reverse()) t();
    this.teardown = [];
  }

  private build(): void {
    this.clear();
    const win = this.doc.defaultView!;
    const track = this.findTrack();
    this.track = track;
    if (!track) return;
    const reduced = win.matchMedia('(prefers-reduced-motion: reduce)').matches;
    this.active = this.activeKey();
    const layout = this.specs.layout;
    if (layout) {
      const active = activeLayout(layout, this.width());
      if (active.primitive === 'Carousel') new Carousel(this.scope, track, { ...PLAIN_CAROUSEL, ...(active.carousel ?? {}) }, reduced, win, this.teardown);
      else if (active.primitive === 'Marquee' && !reduced) marquee(track, this.doc, this.teardown);
      else if (active.primitive === 'Scene3D' && !reduced) scene(this.scope, win, this.teardown);
    }
    this.cardMotions(track, reduced);
  }

  /**
   * A card spec's motions on each item of the list - except the work grid, whose `folio-work-card`
   * plays them itself. Reduced motion plays each one's fallback, or nothing, as the directive does.
   */
  private cardMotions(track: HTMLElement, reduced: boolean): void {
    const c = this.specs.card;
    if (!c || this.scope.tagName === 'FOLIO-WORK-SECTION' || typeof Element.prototype.animate !== 'function') return;
    const items = (Array.from(track.children) as HTMLElement[]).filter(el => !el.classList.contains('section__empty') && el.tagName !== 'FOLIO-WORK-CARD');
    if (!items.length) return;
    const player = new MotionPlayer(this.doc, { push: fn => this.teardown.push(fn) });
    for (const asked of [c.enter, c.hover, c.press] as (MotionSpec | null | undefined)[]) {
      const spec = asked ? (reduced ? asked.reducedMotionFallback ?? null : asked) : null;
      if (spec?.tracks?.length) player.play(spec, items);
    }
  }
}

// --- the scene ------------------------------------------------------------------------------

/**
 * The camera of a 3D scene: the pointer's place over the band (-1..1 each way) and the band's
 * place in the viewport (-1 entering at the bottom, 1 leaving at the top), written as the custom
 * properties the stylesheet moves each layer by. Never attached for reduced motion, so the layers
 * keep their depth and do not drift.
 */
function scene(scope: HTMLElement, win: Window, teardown: (() => void)[]): void {
  let frame = 0;
  const set = (name: string, v: number) => scope.style.setProperty(name, v.toFixed(3));
  const move = (e: Event) => {
    const p = e as PointerEvent;
    if (p.pointerType === 'touch') return;
    const r = scope.getBoundingClientRect();
    set('--scene-x', ((p.clientX - r.left) / Math.max(r.width, 1)) * 2 - 1);
    set('--scene-y', ((p.clientY - r.top) / Math.max(r.height, 1)) * 2 - 1);
  };
  const leave = () => { set('--scene-x', 0); set('--scene-y', 0); };
  const scroll = () => {
    cancelAnimationFrame(frame);
    frame = win.requestAnimationFrame(() => {
      const r = scope.getBoundingClientRect();
      const vh = win.innerHeight || 1;
      const through = (vh - r.top) / (vh + r.height);
      set('--scene-s', Math.min(Math.max(through * 2 - 1, -1), 1));
    });
  };
  scope.addEventListener('pointermove', move);
  scope.addEventListener('pointerleave', leave);
  win.addEventListener('scroll', scroll, { passive: true });
  scroll();
  teardown.push(() => {
    cancelAnimationFrame(frame);
    scope.removeEventListener('pointermove', move);
    scope.removeEventListener('pointerleave', leave);
    win.removeEventListener('scroll', scroll);
    for (const n of ['--scene-x', '--scene-y', '--scene-s']) scope.style.removeProperty(n);
  });
}

// --- the marquee ----------------------------------------------------------------------------

/**
 * A pause button for a strip that drifts on its own for longer than five seconds (WCAG 2.2.2).
 * The stylesheet already holds it still under the pointer and with focus inside; this holds it
 * still until the reader asks for it again.
 */
function marquee(track: HTMLElement, doc: Document, teardown: (() => void)[]): void {
  const bar = doc.createElement('div');
  bar.className = 'flay__controls';
  const button = iconButton(doc, 'pause', '');
  const paint = () => {
    const paused = track.classList.contains('is-paused');
    button.replaceChildren(iconElement(doc, paused ? 'play' : 'pause'));
    button.setAttribute('aria-label', copy(paused ? 'Play the moving strip' : 'Pause the moving strip'));
  };
  const toggle = () => { track.classList.toggle('is-paused'); paint(); };
  button.addEventListener('click', toggle);
  paint();
  bar.appendChild(button);
  track.parentElement?.insertBefore(bar, track);
  teardown.push(() => { button.removeEventListener('click', toggle); bar.remove(); track.classList.remove('is-paused'); });
}

// --- the carousel ---------------------------------------------------------------------------

/**
 * A carousel as the WAI-ARIA pattern describes it, over the scroll-snapped strip the stylesheet
 * draws: previous and next buttons, a "3 of 8" position, the strip itself focusable and moved by
 * the arrow keys, Home and End.
 *
 * The spec's options that need script are honoured here:
 * - `autoplayMs` advances a slide at that interval. It pauses under the pointer, while focus is
 *   inside, while the tab is hidden and while the strip is off screen; a Pause/Play button is
 *   shown whenever it is on (WCAG 2.2.2); and it never starts for a reader who asked for reduced
 *   motion. Without `loop` it stops at the last slide.
 * - `dragInertia` scales the glide after a mouse or pen drag: the release speed times the
 *   inertia, dying away, then settling on the nearest slide. 0 stops dead; reduced motion too.
 *   Touch is left to the browser, whose own swipe already glides.
 * - `loop` wraps: next from the last slide goes to the first, previous from the first to the last.
 * - `wheel`: ScrollPage leaves the wheel to the page - a vertical strip passes it on instead of
 *   trapping it; AdvanceSlides turns one notch into one slide, handing the wheel back to the page
 *   at either end so nobody is trapped; Ignore keeps the strip from moving under the wheel at all.
 */
class Carousel {
  private readonly vertical: boolean;
  private readonly status: HTMLElement;
  private readonly prev: HTMLButtonElement;
  private readonly next: HTMLButtonElement;
  private readonly play: HTMLButtonElement | null = null;
  private readonly bar: HTMLElement;

  private timer: ReturnType<typeof setTimeout> | null = null;
  private frame = 0;
  private playing: boolean;
  private hovered = false;
  private focused = false;
  private visible = true;

  constructor(
    private readonly scope: HTMLElement,
    private readonly track: HTMLElement,
    private readonly spec: CarouselSpec,
    private readonly reduced: boolean,
    private readonly win: Window,
    private readonly teardown: (() => void)[]
  ) {
    const doc = win.document;
    this.vertical = spec.axis === 'Vertical';
    this.playing = !!spec.autoplayMs && !reduced;

    // The region: the host is usually already one (a section), so it only learns what kind.
    const restore = attrs(scope, ['role', 'aria-roledescription', 'aria-label']);
    if (!scope.getAttribute('role')) scope.setAttribute('role', 'region');
    scope.setAttribute('aria-roledescription', copy('carousel'));
    if (!scope.getAttribute('aria-label') && !scope.getAttribute('aria-labelledby')) scope.setAttribute('aria-label', copy('Carousel'));
    const restoreTrack = attrs(track, ['tabindex']);
    if (!track.hasAttribute('tabindex')) track.tabIndex = 0;
    track.classList.add('flay__track');
    teardown.push(() => { restore(); restoreTrack(); track.classList.remove('flay__track', 'is-dragging'); track.style.scrollSnapType = ''; });

    this.bar = doc.createElement('div');
    this.bar.className = 'flay__controls';
    this.prev = iconButton(doc, this.vertical ? 'chevron-up' : 'chevron-left', copy('Previous'));
    this.next = iconButton(doc, this.vertical ? 'chevron-down' : 'chevron-right', copy('Next'));
    this.status = doc.createElement('span');
    this.status.className = 'flay__status';
    this.bar.append(this.prev, this.status, this.next);
    if (spec.autoplayMs && !reduced) {
      this.play = iconButton(doc, 'pause', '');
      this.bar.appendChild(this.play);
    }
    track.parentElement?.insertBefore(this.bar, track);
    teardown.push(() => this.bar.remove());

    this.listen(this.prev, 'click', () => this.step(-1, true));
    this.listen(this.next, 'click', () => this.step(1, true));
    if (this.play) this.listen(this.play, 'click', () => this.togglePlay());
    this.listen(track, 'keydown', e => this.key(e as KeyboardEvent));
    this.listen(track, 'scroll', () => this.paintSoon(), { passive: true });
    this.wheel();
    this.drag();
    this.autoplay();

    if (typeof ResizeObserver !== 'undefined') {
      // The strip, and each slide: a slide that grows once its picture or font arrives makes the
      // strip scroll without the strip's own box changing, and the controls must then appear.
      const ro = new ResizeObserver(() => this.paint());
      ro.observe(track);
      for (const el of Array.from(track.children)) ro.observe(el);
      teardown.push(() => ro.disconnect());
    }
    teardown.push(() => { if (this.timer) clearTimeout(this.timer); cancelAnimationFrame(this.frame); });
    this.paint();
  }

  // --- position ---

  private slides(): HTMLElement[] {
    return (Array.from(this.track.children) as HTMLElement[]).filter(el => el.getClientRects().length > 0);
  }

  private pos(): number { return this.vertical ? this.track.scrollTop : this.track.scrollLeft; }
  private max(): number { return this.vertical ? this.track.scrollHeight - this.track.clientHeight : this.track.scrollWidth - this.track.clientWidth; }

  /** Where the strip scrolls to put a slide at its snap position, clamped to what it can scroll. */
  private target(el: HTMLElement): number {
    const t = this.track.getBoundingClientRect();
    const r = el.getBoundingClientRect();
    const offset = this.vertical ? r.top - t.top - this.track.clientTop + this.track.scrollTop : r.left - t.left - this.track.clientLeft + this.track.scrollLeft;
    const size = this.vertical ? r.height : r.width;
    const view = this.vertical ? this.track.clientHeight : this.track.clientWidth;
    const at = this.spec.snapAlign === 'Center' ? offset - (view - size) / 2 : this.spec.snapAlign === 'End' ? offset - (view - size) : offset;
    return Math.min(Math.max(at, 0), this.max());
  }

  /** The slide nearest its snap position now. */
  private current(): number {
    const slides = this.slides();
    const now = this.pos();
    let best = 0, gap = Infinity;
    slides.forEach((el, i) => { const d = Math.abs(this.target(el) - now); if (d < gap) { gap = d; best = i; } });
    return best;
  }

  private go(i: number): void {
    const el = this.slides()[i];
    if (!el) return;
    const to = this.target(el);
    this.track.scrollTo({ [this.vertical ? 'top' : 'left']: to, behavior: this.reduced ? 'auto' : 'smooth' });
  }

  /** One slide on, wrapping when the spec loops; false when it is at an end and does not. */
  private step(by: -1 | 1, byHand = false): boolean {
    const count = this.slides().length;
    if (!count) return false;
    const atStart = this.pos() <= 1;
    const atEnd = this.pos() >= this.max() - 1;
    let i = this.current() + by;
    if (by > 0 && (atEnd || i >= count)) {
      if (!this.spec.loop) return false;
      i = 0;
    } else if (by < 0 && (atStart || i < 0)) {
      if (!this.spec.loop) return false;
      i = count - 1;
    }
    if (byHand) this.restart();
    this.go(i);
    return true;
  }

  private paintSoon(): void {
    cancelAnimationFrame(this.frame);
    this.frame = this.win.requestAnimationFrame(() => this.paint());
  }

  /** The controls as the strip now stands: hidden when everything fits, the ends disabled unless it loops. */
  private paint(): void {
    const count = this.slides().length;
    const overflowing = this.max() > 1;
    this.bar.hidden = !overflowing;
    const loop = this.spec.loop;
    this.prev.disabled = !loop && this.pos() <= 1;
    this.next.disabled = !loop && this.pos() >= this.max() - 1;
    const atEnd = this.pos() >= this.max() - 1;
    this.status.textContent = count ? copy('{range} of {total}', undefined, { range: atEnd ? count : Math.min(this.current() + 1, count), total: count }) : '';
    // Announced when the reader moves it, silent while it moves itself (the APG's rule).
    this.status.setAttribute('aria-live', this.running() ? 'off' : 'polite');
    // Redrawn only when it changes: paint runs on every scrolled frame.
    const state = this.playing ? 'pause' : 'play';
    if (this.play && this.play.dataset['icon'] !== state) {
      this.play.dataset['icon'] = state;
      this.play.replaceChildren(iconElement(this.win.document, state));
      this.play.setAttribute('aria-label', copy(this.playing ? 'Pause the slideshow' : 'Play the slideshow'));
    }
  }

  // --- keyboard ---

  private key(e: KeyboardEvent): void {
    if (e.target !== this.track) return;
    const back = this.vertical ? 'ArrowUp' : 'ArrowLeft';
    const on = this.vertical ? 'ArrowDown' : 'ArrowRight';
    if (e.key === back) this.step(-1, true);
    else if (e.key === on) this.step(1, true);
    else if (e.key === 'Home') this.go(0);
    else if (e.key === 'End') this.go(this.slides().length - 1);
    else return;
    e.preventDefault();
  }

  // --- the wheel ---

  private wheel(): void {
    const mode = this.spec.wheel;
    if (mode === 'ScrollPage' && !this.vertical) return; // the page takes the wheel; sideways gestures move the strip, as browsers do
    let resting = 0;
    this.listen(this.track, 'wheel', ev => {
      const e = ev as WheelEvent;
      const scale = e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? this.win.innerHeight : 1;
      const dx = e.deltaX * scale, dy = e.deltaY * scale;
      const along = this.vertical ? dy : (Math.abs(dx) > Math.abs(dy) ? dx : dy);
      if (mode === 'ScrollPage') {
        // A vertical strip would swallow the page's scroll until its end; hand it on instead.
        e.preventDefault();
        this.win.scrollBy({ top: dy, left: 0 });
        return;
      }
      if (mode === 'Ignore') {
        if (this.vertical || Math.abs(dx) > Math.abs(dy)) e.preventDefault();
        if (this.vertical) this.win.scrollBy({ top: dy, left: 0 });
        return;
      }
      // AdvanceSlides: one notch, one slide; at an end that does not loop, the page scrolls on.
      if (Math.abs(along) < 4) return;
      const by: -1 | 1 = along > 0 ? 1 : -1;
      const atEdge = by > 0 ? this.pos() >= this.max() - 1 : this.pos() <= 1;
      if (atEdge && !this.spec.loop) return;
      e.preventDefault();
      const now = performance.now();
      if (now < resting) return;
      resting = now + 450;
      this.step(by, true);
    }, { passive: false });
  }

  // --- drag ---

  private drag(): void {
    let id: number | null = null;
    let start = 0, origin = 0, dragging = false;
    let samples: { t: number; p: number }[] = [];
    let swallowClick = false;

    const at = (e: PointerEvent) => (this.vertical ? e.clientY : e.clientX);
    const set = (v: number) => { if (this.vertical) this.track.scrollTop = v; else this.track.scrollLeft = v; };

    this.listen(this.track, 'pointerdown', ev => {
      const e = ev as PointerEvent;
      if (e.pointerType === 'touch' || e.button !== 0 || this.max() <= 1) return;
      id = e.pointerId; start = at(e); origin = this.pos(); dragging = false; samples = [{ t: e.timeStamp, p: start }];
      cancelAnimationFrame(this.frame);
    });
    this.listen(this.track, 'pointermove', ev => {
      const e = ev as PointerEvent;
      if (e.pointerId !== id) return;
      const p = at(e);
      if (!dragging && Math.abs(p - start) < DRAG_THRESHOLD) return;
      if (!dragging) {
        dragging = true;
        try { this.track.setPointerCapture(e.pointerId); } catch { /* a pointer the browser has already let go of */ }
        this.track.classList.add('is-dragging');
        this.track.style.scrollSnapType = 'none';
        this.restart();
      }
      set(origin - (p - start));
      samples.push({ t: e.timeStamp, p });
      if (samples.length > 6) samples.shift();
    });
    const end = (ev: Event) => {
      const e = ev as PointerEvent;
      if (e.pointerId !== id) return;
      id = null;
      if (!dragging) return;
      dragging = false;
      swallowClick = true;
      this.track.classList.remove('is-dragging');
      const first = samples[0], last = samples[samples.length - 1];
      const dt = Math.max(last.t - first.t, 1);
      // Pixels per millisecond at release, against the drag, scaled by the spec's inertia.
      const v = this.reduced ? 0 : (-(last.p - first.p) / dt) * this.spec.dragInertia;
      this.glide(v);
    };
    this.listen(this.track, 'pointerup', end);
    this.listen(this.track, 'pointercancel', end);
    // A drag that ends over a link must not follow it.
    this.listen(this.track, 'click', e => { if (swallowClick) { e.preventDefault(); e.stopPropagation(); swallowClick = false; } }, { capture: true });
    this.listen(this.track, 'dragstart', e => { if (id !== null) e.preventDefault(); });
  }

  /** The momentum after a release, then the nearest slide - the snap restored only once it has stopped. */
  private glide(velocity: number): void {
    let v = velocity;
    let last = performance.now();
    const settle = () => {
      this.track.style.scrollSnapType = '';
      this.go(this.current());
    };
    const tick = (now: number) => {
      const dt = Math.min(now - last, 48);
      last = now;
      const next = this.pos() + v * dt;
      if (this.vertical) this.track.scrollTop = next; else this.track.scrollLeft = next;
      v *= Math.pow(GLIDE_DECAY, dt / 16);
      const stuck = next <= 0 || next >= this.max();
      if (Math.abs(v) < 0.02 || stuck) settle();
      else this.frame = this.win.requestAnimationFrame(tick);
    };
    if (Math.abs(v) < 0.02) settle();
    else this.frame = this.win.requestAnimationFrame(tick);
  }

  // --- autoplay ---

  private running(): boolean {
    return this.playing && !this.hovered && !this.focused && this.visible && this.win.document.visibilityState !== 'hidden';
  }

  private autoplay(): void {
    if (!this.play) return;
    const doc = this.win.document;
    this.listen(this.scope, 'pointerenter', () => { this.hovered = true; this.restart(); });
    this.listen(this.scope, 'pointerleave', () => { this.hovered = false; this.restart(); });
    this.listen(this.scope, 'focusin', () => { this.focused = true; this.restart(); });
    this.listen(this.scope, 'focusout', e => {
      if (!this.scope.contains((e as FocusEvent).relatedTarget as Node | null)) { this.focused = false; this.restart(); }
    });
    this.listen(doc, 'visibilitychange', () => this.restart());
    if (typeof IntersectionObserver !== 'undefined') {
      const io = new IntersectionObserver(([entry]) => { this.visible = entry.isIntersecting; this.restart(); }, { threshold: 0.25 });
      io.observe(this.track);
      this.teardown.push(() => io.disconnect());
    }
    this.restart();
  }

  /** The next advance, counted afresh from now - so a reader's own move is never followed at once by another. */
  private restart(): void {
    if (this.timer) { clearTimeout(this.timer); this.timer = null; }
    if (this.running() && this.spec.autoplayMs) {
      this.timer = setTimeout(() => {
        this.timer = null;
        if (!this.step(1)) this.playing = false; // the last slide of a strip that does not loop
        this.paint();
        this.restart();
      }, this.spec.autoplayMs);
    }
    this.paint();
  }

  private togglePlay(): void {
    this.playing = !this.playing;
    if (this.playing && this.pos() >= this.max() - 1 && !this.spec.loop) this.go(0);
    // The button sits inside the carousel, so pressing it puts focus there; it should not count as a reason to wait.
    this.focused = false;
    this.restart();
  }

  private listen(target: EventTarget, type: string, fn: (e: Event) => void, options?: AddEventListenerOptions): void {
    target.addEventListener(type, fn, options);
    this.teardown.push(() => target.removeEventListener(type, fn, options));
  }
}

/** A control as the sheet draws one beside a strip: an icon on the small square button, its words in the label. */
function iconButton(doc: Document, icon: IconName, label: string): HTMLButtonElement {
  const b = doc.createElement('button');
  b.type = 'button';
  b.className = BUTTON;
  b.appendChild(iconElement(doc, icon));
  if (label) b.setAttribute('aria-label', label);
  return b;
}

/** Remembers attributes as they were, and returns what puts them back. */
function attrs(el: HTMLElement, names: string[]): () => void {
  const was = names.map(n => [n, el.getAttribute(n)] as const);
  return () => { for (const [n, v] of was) { if (v === null) el.removeAttribute(n); else el.setAttribute(n, v); } };
}

/** The controls are the site's own small square button: 36 to the eye, 44 to the finger, 0.94 pressed. */
const BUTTON = 'folio-button folio-button--small folio-button--icon flay__btn';

/** The bar's layout and the track's grab, from the site's tokens, written once. */
function writeUiStyles(doc: Document): void {
  if (doc.getElementById('folio-layout-ui')) return;
  const style = doc.createElement('style');
  style.id = 'folio-layout-ui';
  style.textContent = [
    '.flay__controls{display:flex;flex-wrap:wrap;align-items:center;gap:var(--folio-space-2);margin-block-end:var(--folio-space-2)}',
    '.flay__controls[hidden]{display:none}',
    '.flay__track:focus-visible{outline:2px solid var(--folio-accent);outline-offset:2px}',
    '.flay__status{font-family:var(--folio-font-mono);font-size:var(--folio-text-meta);color:var(--folio-text-faint);font-variant-numeric:tabular-nums;min-inline-size:6ch;text-align:center}',
    '@media (pointer:fine){.flay__track{cursor:grab}.flay__track.is-dragging{cursor:grabbing;user-select:none}}'
  ].join('');
  doc.head.appendChild(style);
}
