import {
  ChangeDetectionStrategy, Component, afterNextRender, computed, effect, input,
  output, signal
} from '@angular/core';
import { Icon, IconName } from './icon';

/** What one card on the ring needs, and nothing the API shapes. */
export interface OrbitItem {
  id: string;
  title: string;
  summary: string;
  href: string;
  kinds: readonly { icon: IconName; label: string }[];
  coverUrl: string | null;
  coverAlt: string;
  /** "2026" - the year the piece was published, or null when it was not. */
  year: string | null;
  /** The language the title and summary are written in, for `lang`. */
  language: string | null;
  /** The cover's average colour, painted while the bytes arrive. */
  color?: string | null;
  /** The cover's own size, so its box is reserved before it loads. */
  coverWidth?: number | null;
  coverHeight?: number | null;
  /** The cover's encoded sizes, best format first, as `<source>` srcsets. */
  coverSources?: readonly { type: string; srcset: string }[];
}

/**
 * The Orbit layout primitive: pieces of work on a shelf in depth, the chosen one in front and
 * the others receding to either side - a coverflow.
 *
 * Each card's place follows from its distance to the front card: so many card-widths along,
 * so far back, turned so many degrees away, and dimmer the further it stands. The numbers are
 * computed per card and handed to CSS as custom properties, so the drag is live and the
 * settle is one transition. The row wraps - past the last card comes the first - so the shelf
 * never runs out, and with three pieces it is three cards, not three cards repeated. The
 * whole thing is CSS 3D; no canvas, nothing to dispose.
 *
 * Turning it: drag (mouse or touch), a horizontal wheel, ← → on the keyboard, the two buttons,
 * the dots, or a click on a card that is not in front. The front card is a link; the others are
 * handles. When the owner asked for it (`every`), it turns by itself until the reader touches it,
 * never under reduced motion, and a Pause button beside the arrows stops it for good - WCAG 2.2.2
 * asks for that of anything that moves on its own for more than five seconds. The caption beneath
 * - kind, year, title, summary, the way in - changes with the front card, and is announced when
 * the reader turned the ring, never when it turned itself: a screen reader interrupted every few
 * seconds by a title nobody asked for is a page that cannot be read.
 *
 * The index under it counts pieces; a slot is a piece.
 */
@Component({
  selector: 'folio-orbit',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      class="orbit"
      [class.orbit--dragging]="dragging()"
      [style.--n]="slots().length"
      [style.--angle]="angle() + 'deg'"
      role="region"
      aria-roledescription="carousel"
      [attr.aria-label]="label()"
      tabindex="0"
      (keydown)="onKey($event)"
      (pointerdown)="onDown($event)"
      (pointermove)="onMove($event)"
      (pointerup)="onUp($event)"
      (pointercancel)="onUp($event)"
      (wheel)="onWheel($event)"
      (mouseenter)="hovered.set(true)"
      (mouseleave)="hovered.set(false)"
      (focusin)="focused.set(true)"
      (focusout)="focused.set(false)">
      <div class="orbit__ring">
        @for (s of slots(); track s.slot) {
          <a
            class="orbit__card"
            [class.orbit__card--front]="s.slot === active()"
            [style.--o]="place()[s.slot].o"
            [style.--ao]="place()[s.slot].ao"
            [style.--so]="place()[s.slot].so"
            [style.--k]="place()[s.slot].k"
            [style.z-index]="place()[s.slot].z"
            [style.background-color]="s.item.color ?? null"
            [attr.href]="s.item.href"
            [attr.aria-hidden]="s.slot === active() ? null : true"
            [attr.tabindex]="s.slot === active() ? 0 : -1"
            [attr.lang]="s.item.language"
            (click)="onCardClick($event, s.slot)"
            (dragstart)="$event.preventDefault()">
            @if (s.item.coverUrl; as cover) {
              <picture>
                @for (src of s.item.coverSources ?? []; track src.type) {
                  <source [type]="src.type" [srcset]="src.srcset" sizes="(min-width: 1024px) 540px, 60vw" />
                }
                <img [src]="cover" [alt]="s.item.coverAlt" [attr.width]="s.item.coverWidth ?? null" [attr.height]="s.item.coverHeight ?? null"
                     [attr.loading]="s.slot === 0 ? 'eager' : 'lazy'" decoding="async" draggable="false" />
              </picture>
            } @else {
              <span class="orbit__blank">{{ s.item.title }}</span>
            }
            <span class="orbit__tags">
              @for (k of s.item.kinds; track k.label) {
                <span class="orbit__tag">{{ k.label }}</span>
              }
            </span>
            <span class="orbit__label">
              <span class="orbit__label-title">{{ s.item.title }}</span>
            </span>
          </a>
        }
      </div>
      <div class="orbit__floor" aria-hidden="true"></div>
    </div>

    <div class="orbit__panel">
      @for (it of [current()]; track it.id) {
        <div class="orbit__caption" [attr.aria-live]="announce() ? 'polite' : 'off'" [attr.lang]="it.language">
          <p class="orbit__meta">
            @for (k of it.kinds; track k.label) {
              <span class="orbit__kind">{{ k.label }}</span>
            }
            @if (it.year) { <time>{{ it.year }}</time> }
          </p>
          <h3 class="orbit__title"><a [attr.href]="it.href">{{ it.title }}</a></h3>
          <p class="orbit__summary">{{ it.summary }}</p>
          <a class="orbit__open" [attr.href]="it.href">Open the case study<folio-icon name="arrow" /></a>
        </div>
      }

      <div class="orbit__controls">
        <button type="button" class="orbit__step" (click)="prev(); interacted.set(true)" aria-label="Previous piece">
          <folio-icon name="arrow" class="orbit__step-icon orbit__step-icon--back" />
        </button>
        <span class="orbit__index" aria-hidden="true">
          <span class="orbit__index-current">{{ pad(currentIndex() + 1) }}</span>
          <span class="orbit__index-sep">/</span>
          {{ pad(items().length) }}
        </span>
        <button type="button" class="orbit__step" (click)="next(); interacted.set(true)" aria-label="Next piece">
          <folio-icon name="arrow" />
        </button>
        @if (turning()) {
          <button type="button" class="orbit__step orbit__pause" [attr.aria-label]="paused() ? 'Play' : 'Pause'" [attr.title]="paused() ? 'Play' : 'Pause'" (click)="togglePause()">
            <folio-icon [name]="paused() ? 'play' : 'pause'" />
          </button>
        }
        <ol class="orbit__dots" aria-label="Pieces">
          @for (it of items(); track it.id; let i = $index) {
            <li>
              <button
                type="button"
                class="orbit__dot"
                [class.orbit__dot--on]="i === currentIndex()"
                [attr.aria-current]="i === currentIndex() ? 'true' : null"
                [attr.aria-label]="it.title"
                (click)="goItem(i); interacted.set(true)"></button>
            </li>
          }
        </ol>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; container-type: inline-size; }

    /* ---- the stage ------------------------------------------------------------------ */
    .orbit {
      --w: clamp(240px, 40cqw, 540px);
      --h: calc(var(--w) * 0.625);
      /* A neighbour stands this far along, this far back, turned this much away. */
      --gap: calc(var(--w) * 0.56);
      --back: calc(var(--w) * 0.5);
      --tilt: 38deg;
      --turn: 640ms;
      position: relative;
      block-size: calc(var(--h) + var(--folio-space-6) + var(--folio-space-4));
      perspective: 1400px;
      perspective-origin: 50% 36%;
      overflow: hidden;
      cursor: grab;
      user-select: none;
      -webkit-user-select: none;
      touch-action: pan-y;
      outline: none;
      /* The clipped edges fade rather than cut. */
      mask-image: linear-gradient(to right, transparent, #000 6%, #000 94%, transparent);
    }
    .orbit:focus-visible { box-shadow: inset 0 0 0 2px var(--folio-accent); border-radius: var(--folio-radius-media); }
    .orbit--dragging { cursor: grabbing; }

    /* The shelf: the front card at z = 0 in the middle, the rest placed from it. */
    .orbit__ring {
      position: absolute;
      inset-inline: 0;
      inset-block-start: var(--folio-space-4);
      block-size: var(--h);
      transform-style: preserve-3d;
    }

    .orbit__card {
      position: absolute;
      inset-inline-start: calc(50% - var(--w) / 2);
      inset-block-start: 0;
      inline-size: var(--w);
      block-size: var(--h);
      transform:
        translateX(calc(var(--o) * var(--gap)))
        translateZ(calc(var(--ao) * -1 * var(--back)))
        rotateY(calc(var(--so) * -1 * var(--tilt)));
      backface-visibility: hidden;
      border-radius: var(--folio-radius-media);
      overflow: hidden;
      background: var(--folio-sunk);
      color: #F2EFE9; /* words on the picture's darkened lower edge: light whatever the theme */
      text-decoration: none;
      box-shadow:
        0 0 0 1px color-mix(in oklab, var(--folio-text) 10%, transparent),
        0 24px 48px -24px rgb(0 0 0 / 0.55);
      /* Depth: --k is cos of the card's angle to the reader, 1 in front, 0 at the edge. */
      opacity: clamp(0, 0.1 + 0.9 * var(--k), 1);
      filter: brightness(calc(0.55 + 0.45 * var(--k))) saturate(calc(0.7 + 0.3 * var(--k)));
      transition:
        transform var(--turn) var(--folio-ease),
        opacity var(--turn) var(--folio-ease),
        filter var(--turn) var(--folio-ease),
        box-shadow var(--folio-duration-large) var(--folio-ease);
    }
    .orbit--dragging .orbit__card { transition: box-shadow var(--folio-duration-large) var(--folio-ease); }
    /* Beyond two neighbours a card is off the shelf. */
    .orbit__card[style*='--k: 0;'], .orbit__card[style*='--k:0'] { pointer-events: none; }
    .orbit__card--front {
      box-shadow:
        0 0 0 1px color-mix(in oklab, var(--folio-text) 16%, transparent),
        0 36px 72px -28px rgb(0 0 0 / 0.65);
    }
    .orbit__card:not(.orbit__card--front) { cursor: pointer; }
    .orbit__card picture { display: contents; }
    .orbit__card img {
      inline-size: 100%;
      block-size: 100%;
      object-fit: cover;
      pointer-events: none;
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }
    .orbit__card--front:hover img { scale: var(--folio-hover-scale); }
    .orbit__blank {
      display: grid;
      place-items: center;
      block-size: 100%;
      padding: var(--folio-space-4);
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-2);
      color: var(--folio-text);
      text-align: center;
    }

    /* The kind as typographic tags in the card's top corner, the title on its lower edge on a
       gradient - on the front card only; the rest are pictures. */
    .orbit__tags {
      position: absolute;
      inset-inline-start: var(--folio-space-3);
      inset-block-start: var(--folio-space-3);
      display: flex;
      gap: var(--folio-space-1);
      opacity: 0;
      transition: opacity var(--folio-duration-medium) var(--folio-ease);
    }
    .orbit__tag {
      display: inline-flex;
      align-items: center;
      min-block-size: 26px;
      padding: 0 10px;
      border-radius: var(--folio-radius-1);
      background: color-mix(in oklab, var(--folio-surface) 86%, transparent);
      backdrop-filter: blur(8px);
      -webkit-backdrop-filter: blur(8px);
      color: var(--folio-text-title);
      font-size: var(--folio-text-meta);
      font-weight: 500;
    }
    .orbit__label {
      position: absolute;
      inset-inline: 0;
      inset-block-end: 0;
      padding: var(--folio-space-6) var(--folio-space-3) var(--folio-space-3);
      background: linear-gradient(to top, rgb(0 0 0 / 0.72), rgb(0 0 0 / 0));
      opacity: 0;
      transition: opacity var(--folio-duration-medium) var(--folio-ease);
    }
    .orbit__card--front .orbit__label, .orbit__card--front .orbit__tags { opacity: 1; }
    .orbit__kind + .orbit__kind::before { content: ', '; }
    .orbit__label-title {
      display: block;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-1);
      font-weight: 600;
      line-height: 1.15;
      overflow-wrap: anywhere;
      text-wrap: balance;
      text-shadow: 0 2px 16px rgb(0 0 0 / 0.5);
    }

    .orbit__floor {
      position: absolute;
      inset-inline: 22%;
      inset-block-end: var(--folio-space-3);
      block-size: 28px;
      border-radius: 50%;
      background: radial-gradient(ellipse at center, rgb(0 0 0 / 0.5), transparent 70%);
      filter: blur(10px);
      pointer-events: none;
    }

    /* ---- the caption and the controls ----------------------------------------------- */
    .orbit__panel {
      display: grid;
      gap: var(--folio-space-4);
      align-items: start;
      padding-block-start: var(--folio-space-3);
    }
    @media (min-width: 768px) {
      .orbit__panel { grid-template-columns: minmax(0, 1fr) auto; gap: var(--folio-space-6); }
    }

    .orbit__caption {
      display: grid;
      gap: var(--folio-space-2);
      animation: orbit-rise var(--folio-duration-large) var(--folio-ease) both;
    }
    @keyframes orbit-rise {
      from { opacity: 0; translate: 0 10px; }
      to { opacity: 1; translate: 0 0; }
    }
    .orbit__meta {
      display: flex;
      flex-wrap: wrap;
      gap: var(--folio-space-3);
      margin: 0;
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
    }
    .orbit__title { font-size: var(--folio-step-2); font-weight: 600; line-height: 1.15; margin: 0; }
    .orbit__title a { color: var(--folio-text-title); text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .orbit__title a:hover { color: var(--folio-accent); }
    .orbit__summary { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step-0); line-height: 1.5; max-inline-size: 52ch; }
    /* The way in: the accent, and an arrow that steps forward - never a typed arrow. */
    .orbit__open {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      justify-self: start;
      min-block-size: 44px;
      font-size: 0.9375rem;
      font-weight: 500;
      color: var(--folio-accent);
      text-decoration: none;
    }
    .orbit__open folio-icon { inline-size: 16px; block-size: 16px; vertical-align: 0; transition: translate var(--folio-duration-medium) var(--folio-ease); }
    .orbit__open:hover folio-icon, .orbit__open:focus-visible folio-icon { translate: var(--folio-hover-shift) 0; }

    .orbit__controls {
      display: grid;
      grid-template-columns: repeat(4, auto);
      align-items: center;
      justify-content: start;
      gap: var(--folio-space-2) var(--folio-space-3);
    }
    @media (min-width: 768px) { .orbit__controls { justify-content: end; } }

    /* The controls are the site's quiet icon buttons: 44px, a 3:1 edge, the control corner. */
    .orbit__step {
      display: grid;
      place-items: center;
      inline-size: 44px;
      block-size: 44px;
      padding: 0;
      border: 1px solid var(--folio-control);
      border-radius: var(--folio-radius-control);
      background: var(--folio-surface);
      color: var(--folio-text-title);
      cursor: pointer;
      transition:
        border-color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease),
        translate 100ms var(--folio-ease);
    }
    .orbit__step folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; }
    .orbit__step:hover { border-color: var(--folio-text-title); background: var(--folio-raised); }
    .orbit__step:active { translate: 0 1px; }
    .orbit__step-icon--back { rotate: 180deg; }
    .orbit__step:focus-visible, .orbit__pause:focus-visible, .orbit__dot:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    /* Pause and play: the same icon button, its name said aloud (aria-label) and on hover. */
    .orbit__pause folio-icon { inline-size: 16px; block-size: 16px; }

    .orbit__index {
      font-variant-numeric: tabular-nums;
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      min-inline-size: 5ch;
      text-align: center;
    }
    .orbit__index-current { color: var(--folio-text); }
    .orbit__index-sep { margin-inline: 0.3em; opacity: 0.6; }

    .orbit__dots {
      grid-column: 1 / -1;
      display: flex;
      flex-wrap: wrap;
      gap: 0;
      padding: 0;
      margin: 0;
      list-style: none;
    }
    @media (min-width: 768px) { .orbit__dots { justify-content: end; } }
    /* 44 by 44 to the finger, a short rule to the eye: the target is the button, the mark is its middle. */
    .orbit__dot {
      display: block;
      inline-size: 44px;
      block-size: 44px;
      padding: 0;
      border: 0;
      background: transparent;
      cursor: pointer;
      position: relative;
    }
    .orbit__dot::after {
      content: '';
      position: absolute;
      inset-inline: 11px;
      inset-block-start: 21px;
      block-size: 2px;
      background: var(--folio-border);
      transition: background var(--folio-duration-medium) var(--folio-ease), inline-size var(--folio-duration-medium) var(--folio-ease);
    }
    .orbit__dot:hover::after { background: var(--folio-text-muted); }
    .orbit__dot--on { inline-size: 62px; }
    .orbit__dot--on::after { background: var(--folio-accent); }

    @media (prefers-reduced-motion: reduce) {
      .orbit { --turn: 1ms; }
      .orbit__caption { animation: none; }
    }
  `
})
export class Orbit {

  readonly items = input.required<readonly OrbitItem[]>();
  readonly label = input('Selected work');
  /**
   * Seconds between turns when nobody is touching it. Off by default: motion nobody asked for
   * is the one kind that draws the eye away from the reading, so an owner turns it on knowingly.
   */
  readonly every = input(0);

  /** Which piece is in front, whenever it changes. */
  readonly changed = output<OrbitItem>();

  /** Degrees the ring has turned. Negative brings the next slot to the front. */
  readonly angle = signal(0);
  readonly dragging = signal(false);
  readonly hovered = signal(false);
  readonly focused = signal(false);
  /** Once the reader has turned it themselves, it stops turning by itself. */
  readonly interacted = signal(false);
  /** Stopped with the Pause button: it stays still until Play. */
  readonly paused = signal(false);
  /** The last turn was the reader's, so the caption it brought is worth announcing. */
  readonly announce = signal(false);
  /** Set in the browser when the reader asked the system for less motion. */
  private readonly still = signal(false);

  /** Whether it turns by itself at all - and so whether there is anything to pause. */
  readonly turning = computed(() => this.every() > 0 && !this.still() && this.items().length > 1);

  /** The shelf's slots: one per piece, in the owner's order. */
  readonly slots = computed(() =>
    this.items().map((item, slot) => ({ slot, item }))
  );

  private readonly step = computed(() => (this.slots().length ? 360 / this.slots().length : 360));

  /** The slot facing the reader: the one the ring has turned to, modulo the ring. */
  readonly active = computed(() => {
    const n = this.slots().length;
    if (n === 0) return 0;
    const raw = Math.round(-this.angle() / this.step());
    return ((raw % n) + n) % n;
  });

  readonly current = computed<OrbitItem>(() => this.slots()[this.active()]?.item ?? this.items()[0]);
  readonly currentIndex = computed(() => {
    const n = this.items().length;
    return n ? this.active() % n : 0;
  });

  /**
   * Where each card stands, live while dragging: `o` is its signed distance from the front in
   * card-steps, wrapped so the row has no end; `ao` and `so` its magnitude and sign for the
   * CSS; `k` how near it is, 1 in front and 0 two steps away, which drives opacity and
   * brightness; `z` keeps the nearer card over the farther one.
   */
  readonly place = computed(() => {
    const n = this.slots().length;
    const front = n ? -this.angle() / this.step() : 0;
    return this.slots().map(s => {
      let o = s.slot - front;
      if (n > 1) o = ((((o + n / 2) % n) + n) % n) - n / 2;
      const ao = Math.abs(o);
      const k = Math.max(0, Math.min(1, 1 - ao / 2.2));
      return {
        o: Math.round(o * 1000) / 1000,
        ao: Math.round(ao * 1000) / 1000,
        so: o === 0 ? 0 : Math.sign(o),
        k: Math.round(k * 1000) / 1000,
        z: Math.round(100 - ao * 10)
      };
    });
  });

  private readonly mounted = signal(false);

  constructor() {
    afterNextRender(() => {
      const win = globalThis as unknown as Window;
      if (typeof win.matchMedia === 'function' && win.matchMedia('(prefers-reduced-motion: reduce)').matches) this.still.set(true);
      this.mounted.set(true);
    });

    // The interval follows `every`: an owner who changes the spec, or a section that arrives
    // after the ring, gets the pace it asked for rather than the one the first render saw.
    effect(onCleanup => {
      if (!this.mounted() || !this.turning() || this.paused()) return;
      const win = globalThis as unknown as Window;
      const id = win.setInterval(() => {
        if (this.interacted() || this.hovered() || this.focused() || this.dragging()) return;
        if (win.document.visibilityState !== 'visible') return;
        this.turnTo(Math.round(-this.angle() / this.step()) + 1, false);
      }, this.every() * 1000);
      onCleanup(() => win.clearInterval(id));
    });
  }

  togglePause(): void {
    this.paused.update(p => !p);
  }

  // --- turning it ------------------------------------------------------------------------------

  next(): void { this.turnTo(Math.round(-this.angle() / this.step()) + 1); }
  prev(): void { this.turnTo(Math.round(-this.angle() / this.step()) - 1); }

  /** To a slot, the short way round. */
  goSlot(slot: number): void {
    const n = this.slots().length;
    if (n === 0) return;
    const here = Math.round(-this.angle() / this.step());
    let delta = ((slot - here) % n + n) % n;
    if (delta > n / 2) delta -= n;
    this.turnTo(here + delta);
  }

  /** To a piece: the nearest slot that holds it. */
  goItem(index: number): void {
    const n = this.items().length;
    if (n === 0) return;
    const slots = this.slots().filter(s => s.slot % n === index).map(s => s.slot);
    const here = Math.round(-this.angle() / this.step());
    const total = this.slots().length;
    let best = slots[0];
    let bestDist = Infinity;
    for (const s of slots) {
      let d = ((s - here) % total + total) % total;
      if (d > total / 2) d -= total;
      if (Math.abs(d) < bestDist) { bestDist = Math.abs(d); best = s; }
    }
    this.goSlot(best);
  }

  /** `byReader` is false only for the ring's own turns, which are not announced. */
  private turnTo(turns: number, byReader = true): void {
    this.announce.set(byReader);
    this.angle.set(-turns * this.step());
    this.changed.emit(this.current());
  }

  private snap(): void {
    this.turnTo(Math.round(-this.angle() / this.step()));
  }

  // --- pointer, wheel, keys --------------------------------------------------------------------

  private pointerId: number | null = null;
  private startX = 0;
  private startAngle = 0;
  private moved = false;

  /**
   * A press on the stage may become a drag. The pointer is captured only once it has moved: captured
   * at once, a click on a card went to the stage instead - the browser sends the click where the
   * pointer was captured - so a cover could be neither opened nor turned to with a mouse.
   */
  onDown(e: PointerEvent): void {
    if (e.button !== 0 && e.pointerType === 'mouse') return;
    this.pointerId = e.pointerId;
    this.startX = e.clientX;
    this.startAngle = this.angle();
    this.moved = false;
  }

  onMove(e: PointerEvent): void {
    if (this.pointerId !== e.pointerId) return;
    const dx = e.clientX - this.startX;
    if (!this.moved && Math.abs(dx) < 6) return;
    if (!this.moved) {
      this.moved = true; this.dragging.set(true); this.interacted.set(true);
      (e.currentTarget as HTMLElement).setPointerCapture?.(e.pointerId);
    }
    const width = (e.currentTarget as HTMLElement).clientWidth || 1;
    // Half a turn across the stage: a card-width of drag moves about one slot.
    this.angle.set(this.startAngle + (dx / width) * 180);
  }

  onUp(e: PointerEvent): void {
    if (this.pointerId !== e.pointerId) return;
    this.pointerId = null;
    if (this.moved) {
      this.dragging.set(false);
      this.snap();
    }
  }

  onCardClick(e: MouseEvent, slot: number): void {
    // A drag that ended on a card is not a click on it.
    if (this.moved) { e.preventDefault(); this.moved = false; return; }
    if (slot !== this.active()) {
      e.preventDefault();
      this.interacted.set(true);
      this.goSlot(slot);
    }
  }

  private wheelBudget = 0;

  /** A sideways wheel or trackpad swipe turns it; the page keeps its vertical scroll. */
  onWheel(e: WheelEvent): void {
    if (Math.abs(e.deltaX) <= Math.abs(e.deltaY)) return;
    e.preventDefault();
    this.wheelBudget += e.deltaX;
    if (Math.abs(this.wheelBudget) < 60) return;
    this.interacted.set(true);
    if (this.wheelBudget > 0) this.next(); else this.prev();
    this.wheelBudget = 0;
  }

  onKey(e: KeyboardEvent): void {
    switch (e.key) {
      case 'ArrowRight': e.preventDefault(); this.interacted.set(true); this.next(); break;
      case 'ArrowLeft': e.preventDefault(); this.interacted.set(true); this.prev(); break;
      case 'Home': e.preventDefault(); this.interacted.set(true); this.goItem(0); break;
      case 'End': e.preventDefault(); this.interacted.set(true); this.goItem(this.items().length - 1); break;
    }
  }

  pad(n: number): string {
    return n < 10 ? `0${n}` : String(n);
  }
}
