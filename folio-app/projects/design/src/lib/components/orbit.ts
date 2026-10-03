import {
  ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, computed, inject, input,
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
}

/**
 * The Orbit layout primitive: pieces of work standing on a ring, turned to face the reader one
 * at a time.
 *
 * Nine cards at most, on a circle whose radius follows from the card width and the count
 * (`r = w / 2·tan(π/n)`, in CSS), so the ring closes exactly whatever the screen. Only the near
 * half is visible - the far cards face away and `backface-visibility` hides them - and the
 * nearer a card, the brighter: a depth term per card, cos of its angle to the reader, drives
 * opacity and brightness. The whole thing is CSS 3D; no canvas, nothing to dispose.
 *
 * Turning it: drag (mouse or touch), a horizontal wheel, ← → on the keyboard, the two buttons,
 * the dots, or a click on a card that is not in front. The front card is a link; the others are
 * handles. It turns by itself every few seconds until the reader touches it, and never under
 * reduced motion. The caption beneath - kind, year, title, summary, the way in - changes with
 * the front card and announces itself politely.
 *
 * Fewer than eight pieces are laid around the ring more than once, so the wheel still reads as
 * a wheel with three; the index under it counts pieces, not slots.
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
      <div class="orbit__glow" aria-hidden="true"></div>
      <div class="orbit__ring">
        @for (s of slots(); track s.slot) {
          <a
            class="orbit__card"
            [class.orbit__card--front]="s.slot === active()"
            [style.--i]="s.slot"
            [style.--k]="depth()[s.slot]"
            [style.background-color]="s.item.color ?? null"
            [attr.href]="s.item.href"
            [attr.aria-hidden]="s.slot === active() ? null : true"
            [attr.tabindex]="s.slot === active() ? 0 : -1"
            [attr.lang]="s.item.language"
            (click)="onCardClick($event, s.slot)"
            (dragstart)="$event.preventDefault()">
            @if (s.item.coverUrl; as cover) {
              <img [src]="cover" [alt]="s.item.coverAlt" loading="lazy" decoding="async" draggable="false" />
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
        <div class="orbit__caption" aria-live="polite" [attr.lang]="it.language">
          <p class="orbit__meta">
            @for (k of it.kinds; track k.label) {
              <span class="orbit__kind">{{ k.label }}</span>
            }
            @if (it.year) { <time>{{ it.year }}</time> }
          </p>
          <h3 class="orbit__title"><a [attr.href]="it.href">{{ it.title }}</a></h3>
          <p class="orbit__summary">{{ it.summary }}</p>
          <a class="orbit__open" [attr.href]="it.href">Open the case study <folio-icon name="arrow" /></a>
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
      --step: calc(360deg / var(--n));
      /* The radius that closes the ring, plus a little air between neighbours. */
      --r: calc(var(--w) / (2 * tan(var(--step) / 2)) + var(--w) * 0.1);
      --turn: 800ms;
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
    .orbit:focus-visible { box-shadow: inset 0 0 0 2px var(--folio-accent); border-radius: var(--folio-radius-2); }
    .orbit--dragging { cursor: grabbing; }

    /* Warmth behind the front card, nothing more. */
    .orbit__glow {
      position: absolute;
      inset-inline: 25%;
      inset-block: 10% 30%;
      background: radial-gradient(ellipse at center, color-mix(in oklab, var(--folio-accent) 14%, transparent), transparent 70%);
      filter: blur(24px);
      pointer-events: none;
    }

    /* The ring: pushed back by its own radius so the front card stands at z = 0, then turned. */
    .orbit__ring {
      position: absolute;
      inset-inline: 0;
      inset-block-start: var(--folio-space-4);
      block-size: var(--h);
      transform-style: preserve-3d;
      transform: translateZ(calc(-1 * var(--r))) rotateY(var(--angle));
      transition: transform var(--turn) var(--folio-ease);
    }
    .orbit--dragging .orbit__ring { transition: none; }

    .orbit__card {
      position: absolute;
      inset-inline-start: calc(50% - var(--w) / 2);
      inset-block-start: 0;
      inline-size: var(--w);
      block-size: var(--h);
      transform: rotateY(calc(var(--i) * var(--step))) translateZ(var(--r));
      backface-visibility: hidden;
      border-radius: var(--folio-radius-2);
      overflow: hidden;
      background: var(--folio-surface);
      color: #F2EFE9;
      text-decoration: none;
      box-shadow:
        0 0 0 1px color-mix(in oklab, var(--folio-text) 10%, transparent),
        0 24px 48px -24px rgb(0 0 0 / 0.55);
      /* Depth: --k is cos of the card's angle to the reader, 1 in front, 0 at the edge. */
      opacity: clamp(0.35, 0.35 + 0.65 * var(--k), 1);
      filter: brightness(calc(0.62 + 0.38 * var(--k))) saturate(calc(0.75 + 0.25 * var(--k)));
      transition:
        opacity var(--turn) var(--folio-ease),
        filter var(--turn) var(--folio-ease),
        box-shadow var(--folio-duration-large) var(--folio-ease);
    }
    .orbit--dragging .orbit__card { transition: box-shadow var(--folio-duration-large) var(--folio-ease); }
    .orbit__card--front {
      box-shadow:
        0 0 0 1px color-mix(in oklab, var(--folio-text) 16%, transparent),
        0 36px 72px -28px rgb(0 0 0 / 0.65);
    }
    .orbit__card:not(.orbit__card--front) { cursor: pointer; }
    .orbit__card img {
      inline-size: 100%;
      block-size: 100%;
      object-fit: cover;
      pointer-events: none;
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }
    .orbit__card--front:hover img { scale: 1.03; }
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
      font-size: var(--folio-step--1);
      font-weight: 500;
      padding: 0.2em 0.7em;
      border-radius: 999px;
      background: rgb(255 255 255 / 0.88);
      color: #161616;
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
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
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
    .orbit__title a { text-decoration: none; }
    .orbit__title a:hover { text-decoration: underline; text-decoration-color: var(--folio-accent); }
    .orbit__summary { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step-0); line-height: 1.5; max-inline-size: 52ch; }
    .orbit__open {
      display: inline-block;
      margin-block-start: var(--folio-space-1);
      font-size: var(--folio-step-0);
      font-weight: 500;
      color: var(--folio-text);
    }
    .orbit__open folio-icon { display: none; }

    .orbit__controls {
      display: grid;
      grid-template-columns: auto auto auto;
      align-items: center;
      justify-content: start;
      gap: var(--folio-space-2) var(--folio-space-3);
    }
    @media (min-width: 768px) { .orbit__controls { justify-content: end; } }

    .orbit__step {
      display: grid;
      place-items: center;
      inline-size: 44px;
      block-size: 44px;
      border: 1px solid var(--folio-border);
      border-radius: 50%;
      background: transparent;
      color: var(--folio-text);
      cursor: pointer;
      transition:
        border-color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease),
        color var(--folio-duration-small) var(--folio-ease);
    }
    .orbit__step:hover { border-color: var(--folio-text); }
    .orbit__step:active { background: var(--folio-text); color: var(--folio-bg); }
    .orbit__step-icon--back { rotate: 180deg; }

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
      gap: var(--folio-space-2);
      padding: 0;
      margin: 0;
      list-style: none;
    }
    @media (min-width: 768px) { .orbit__dots { justify-content: end; } }
    .orbit__dot {
      display: block;
      inline-size: 22px;
      block-size: 24px;
      padding: 0;
      border: 0;
      background: transparent;
      cursor: pointer;
      position: relative;
    }
    .orbit__dot::after {
      content: '';
      position: absolute;
      inset-inline: 0;
      inset-block-start: 11px;
      block-size: 2px;
      background: var(--folio-border);
      transition: background var(--folio-duration-medium) var(--folio-ease), inline-size var(--folio-duration-medium) var(--folio-ease);
    }
    .orbit__dot:hover::after { background: var(--folio-text-muted); }
    .orbit__dot--on { inline-size: 40px; }
    .orbit__dot--on::after { background: var(--folio-accent); }

    @media (prefers-reduced-motion: reduce) {
      .orbit { --turn: 1ms; }
      .orbit__caption { animation: none; }
    }
  `
})
export class Orbit {
  private readonly destroy = inject(DestroyRef);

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

  /**
   * The ring's slots: every piece at least once, and around again until there are six, so
   * three pieces still make a wheel. A slot knows its piece and its place on the ring.
   */
  readonly slots = computed(() => {
    const items = this.items();
    if (items.length === 0) return [] as { slot: number; item: OrbitItem }[];
    const rounds = items.length >= 8 ? 1 : Math.ceil(8 / items.length);
    const out: { slot: number; item: OrbitItem }[] = [];
    for (let r = 0; r < rounds; r++)
      for (const item of items) out.push({ slot: out.length, item });
    return out;
  });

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

  /** cos of each slot's angle to the reader, live while dragging, so depth follows the turn. */
  readonly depth = computed(() => {
    const step = this.step();
    const a = this.angle();
    return this.slots().map(s => {
      const rel = (((s.slot * step + a) % 360) + 360) % 360;
      return Math.round(Math.cos((rel * Math.PI) / 180) * 1000) / 1000;
    });
  });

  constructor() {
    afterNextRender(() => {
      const win = globalThis as unknown as Window;
      if (typeof win.matchMedia !== 'function') return;
      if (win.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
      const seconds = this.every();
      if (seconds <= 0) return;
      const id = win.setInterval(() => {
        if (this.interacted() || this.hovered() || this.focused() || this.dragging()) return;
        if (win.document.visibilityState !== 'visible') return;
        this.next();
      }, seconds * 1000);
      this.destroy.onDestroy(() => win.clearInterval(id));
    });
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

  private turnTo(turns: number): void {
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

  onDown(e: PointerEvent): void {
    if (e.button !== 0 && e.pointerType === 'mouse') return;
    this.pointerId = e.pointerId;
    this.startX = e.clientX;
    this.startAngle = this.angle();
    this.moved = false;
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
  }

  onMove(e: PointerEvent): void {
    if (this.pointerId !== e.pointerId) return;
    const dx = e.clientX - this.startX;
    if (!this.moved && Math.abs(dx) < 6) return;
    if (!this.moved) { this.moved = true; this.dragging.set(true); this.interacted.set(true); }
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
