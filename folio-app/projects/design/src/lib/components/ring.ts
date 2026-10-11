import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, PLATFORM_ID, afterNextRender, computed, inject, input, signal
} from '@angular/core';
import { Icon } from './icon';

/** What one cover on the ring needs, and nothing the API shapes. */
export interface RingItem {
  id: string;
  title: string;
  summary: string;
  href: string;
  /** "Code · 2026 · Backend" - the mono line above the title. */
  meta: string;
  coverUrl: string | null;
  coverAlt: string;
  coverWidth?: number | null;
  coverHeight?: number | null;
  /** The cover's encoded sizes, best format first, as `<source>` srcsets. */
  coverSources?: readonly { type: string; srcset: string }[];
  /** The cover's average colour, painted while the bytes arrive. */
  color?: string | null;
  /** The language the title and summary are written in, for `lang`. */
  language?: string | null;
}

/**
 * The ring: the pieces of work as covers standing on a circle in depth, the chosen one facing
 * the reader, the others turning away to either side and dimming as they go. Beside it - on the
 * left from 900px, below it on a phone - the front piece's meta, title, one line, the way in, and
 * the arrows.
 *
 * Every cover sits at its own angle on the circle (so many degrees times its index) and the whole
 * circle turns; the numbers go to CSS as custom properties, so a drag is live and a settle is one
 * transition. Turning it: drag (mouse or touch), the two arrows, ← → on the keyboard, or a press
 * on a cover that is not in front. Left alone, it turns one cover every `every` seconds - never
 * while the pointer is over it, never while it has focus, never under reduced motion. The front
 * cover is a link; the others are handles. The caption is announced when the reader turned the
 * ring, not when it turned itself.
 *
 * Every piece's caption stands in the same cell, the front one seen and the rest unseen, so the
 * caption is as tall as its longest piece whichever is in front: a turn cross-fades the words and
 * nothing under the ring moves. Sizes are the v13 sheet's .orb, value for value.
 */
@Component({
  selector: 'folio-ring',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.--n]': 'items().length', '[class.ring--few]': 'items().length < 3' },
  template: `
    <div
      class="ring"
      [class.ring--drag]="dragging()"
      [style.--rot.deg]="rot()"
      role="region"
      aria-roledescription="carousel"
      [attr.aria-label]="label()"
      tabindex="0"
      (keydown)="onKey($event)"
      (mouseenter)="hovered.set(true)"
      (mouseleave)="hovered.set(false)"
      (focusin)="focused.set(true)"
      (focusout)="focused.set(false)">
      <!-- The wheel is what turns under a drag; the caption below it, with its buttons and its way
           in, is never part of one, so a press there is only ever a press. -->
      <div class="ring__stage"
           (pointerdown)="onDown($event)"
           (pointermove)="onMove($event)"
           (pointerup)="onUp()"
           (pointercancel)="onUp()">
        <div class="ring__wheel">
          @for (it of items(); track it.id; let k = $index) {
            <a
              class="ring__card"
              [class.ring__card--front]="k === active()"
              [class.ring__card--near]="distance(k) === 1"
              [style.--i]="k"
              [style.background-color]="it.color ?? null"
              [attr.href]="it.href"
              [attr.aria-hidden]="k === active() ? null : true"
              [attr.tabindex]="k === active() ? 0 : -1"
              [attr.lang]="it.language ?? null"
              (click)="onCard($event, k)"
              (dragstart)="$event.preventDefault()">
              @if (it.coverUrl; as cover) {
                <picture>
                  @for (src of it.coverSources ?? []; track src.type) {
                    <source [type]="src.type" [srcset]="src.srcset" sizes="(min-width: 900px) 320px, 240px" />
                  }
                  <img [src]="cover" [alt]="it.coverAlt" [attr.width]="it.coverWidth ?? null" [attr.height]="it.coverHeight ?? null"
                       [attr.loading]="k < 3 ? 'eager' : 'lazy'" decoding="async" draggable="false" />
                </picture>
              } @else {
                <span class="ring__blank">{{ it.title }}</span>
              }
            </a>
          }
        </div>
        <div class="ring__edge" aria-hidden="true"></div>
      </div>

      @if (current(); as it) {
        <!-- The piece in front, its words then the way in; and in the same cell, unseen, every
             piece's words with the way in's room, so the caption keeps its longest piece's height
             and a turn moves nothing outside it. -->
        <div class="ring__cap">
          <div class="ring__live">
            @for (say of [it]; track say.id) {
              <div class="ring__say" [attr.lang]="say.language ?? null">
                <p class="ring__meta">{{ say.meta }}</p>
                <p class="ring__title">{{ say.title }}</p>
                <p class="ring__summary">{{ say.summary }}</p>
              </div>
            }
            <span class="folio-visually-hidden" [attr.aria-live]="announce() ? 'polite' : 'off'" [attr.lang]="it.language ?? null">{{ announce() ? it.title : '' }}</span>
            <div class="ring__nav">
              <a class="folio-button folio-button--small" [attr.href]="it.href">{{ open() }} <folio-icon name="arrow" /></a>
              @if (items().length > 1) {
                <span class="ring__arrows">
                  <button type="button" class="folio-button folio-button--small folio-button--icon" (click)="step(-1)" [attr.aria-label]="previous()"><folio-icon name="chevron-left" /></button>
                  <button type="button" class="folio-button folio-button--small folio-button--icon" (click)="step(1)" [attr.aria-label]="next()"><folio-icon name="chevron-right" /></button>
                </span>
                <span class="ring__count" aria-hidden="true">{{ active() + 1 }} / {{ items().length }}</span>
              }
            </div>
          </div>
          @for (say of items(); track say.id) {
            <div class="ring__ghost" aria-hidden="true" inert>
              <div class="ring__say" [attr.lang]="say.language ?? null">
                <p class="ring__meta">{{ say.meta }}</p>
                <p class="ring__title">{{ say.title }}</p>
                <p class="ring__summary">{{ say.summary }}</p>
              </div>
              <div class="ring__nav">
                <span class="folio-button folio-button--small">{{ open() }} <folio-icon name="arrow" /></span>
                @if (items().length > 1) {
                  <span class="ring__arrows"><span class="folio-button folio-button--small folio-button--icon"></span><span class="folio-button folio-button--small folio-button--icon"></span></span>
                  <span class="ring__count">{{ items().length }} / {{ items().length }}</span>
                }
              </div>
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    /* The v13 sheet's .orb. Above 900px: the caption on the left (5 of 12), the stage on the right,
       32 apart and centred on each other. To 900px: one column, the stage then the caption, 8 apart. */
    /* To 900px the covers grow with the width they have - the sheet's 210 on a 390 phone, up to
       the desktop's 320 on a tablet - so a wide stage is never a few small cards in a lot of air.
       One or two pieces stand larger: there are no neighbours to fill the stage. */
    :host { display: block; container-type: inline-size; }
    .ring {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: 8px;
      padding-block: 8px 0;
      outline: none;
      --ring-w: clamp(210px, 38cqi, 320px);
      --ring-h: calc(var(--ring-w) * 2 / 3);
      --ring-r: calc(var(--ring-w) * 4 / 3);
      --ring-stage: calc(var(--ring-h) + 90px);
      --ring-depth: 900px;
    }
    :host(.ring--few) .ring { --ring-w: clamp(240px, 62cqi, 400px); }
    .ring > * { min-inline-size: 0; }
    @media (min-width: 901px) {
      .ring { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); gap: 32px; align-items: center; --ring-w: 320px; --ring-h: 213px; --ring-r: 400px; --ring-stage: 300px; --ring-depth: 1200px; }
      :host(.ring--few) .ring { --ring-w: 390px; --ring-h: 260px; --ring-r: 520px; --ring-stage: 330px; }
      .ring__cap { order: -1; }
    }
    .ring:focus-visible .ring__stage { outline: 2px solid var(--folio-focus); outline-offset: 4px; border-radius: 12px; }

    /* ---- the stage: a circle in depth, the front cover at z = 0, a soft floor under it --------- */
    .ring__stage {
      position: relative;
      block-size: var(--ring-stage);
      perspective: var(--ring-depth);
      overflow: hidden;
      touch-action: pan-y;
      cursor: grab;
      user-select: none;
      -webkit-user-select: none;
    }
    .ring__stage::before {
      content: '';
      position: absolute;
      inset-inline-start: 50%;
      inset-block-end: 10px;
      inline-size: 56%;
      block-size: 28px;
      translate: -50% 0;
      border-radius: 50%;
      background: radial-gradient(closest-side, color-mix(in oklab, var(--folio-text-title) 16%, transparent), transparent);
      filter: blur(6px);
      pointer-events: none;
    }
    .ring--drag .ring__stage { cursor: grabbing; }
    .ring__wheel {
      position: absolute;
      inset-inline-start: 50%;
      inset-block-start: 42%;
      inline-size: var(--ring-w);
      block-size: var(--ring-h);
      margin: calc(var(--ring-h) / -2) 0 0 calc(var(--ring-w) / -2);
      transform-style: preserve-3d;
      transform: translateZ(calc(-1 * var(--ring-r))) rotateY(var(--rot, 0deg));
      transition: transform 800ms var(--folio-ease);
    }
    .ring--drag .ring__wheel { transition: none; }
    .ring__card {
      position: absolute;
      inset: 0;
      display: grid;
      border-radius: var(--folio-radius-media);
      overflow: hidden;
      background: var(--folio-raised);
      transform: rotateY(calc(var(--i) * (360deg / var(--n)))) translateZ(var(--ring-r));
      box-shadow: 0 20px 50px -30px rgb(0 0 0 / 0.5);
      text-decoration: none;
      color: inherit;
      transition: box-shadow 600ms var(--folio-ease);
    }
    /* The front cover: a deeper shadow, a faint reflection on the floor, a hairline of light. */
    .ring__card--front { box-shadow: 0 30px 60px -28px rgb(0 0 0 / 0.55); -webkit-box-reflect: below 3px linear-gradient(transparent 74%, rgb(0 0 0 / 0.2)); }
    .ring__card--front::before { content: ''; position: absolute; inset: 0; z-index: 1; border-radius: inherit; box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.35); pointer-events: none; }
    .ring__card img { inline-size: 100%; block-size: 100%; object-fit: cover; pointer-events: none; }
    .ring__card picture { display: contents; }
    /* The covers behind dim under a veil of the page; the front one is clear. */
    .ring__card::after { content: ''; position: absolute; inset: 0; background: var(--folio-bg); opacity: 0.55; transition: opacity 600ms var(--folio-ease); }
    .ring__card--near::after { opacity: 0.3; }
    .ring__card--front::after { opacity: 0; }
    .ring__card:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 3px; }
    .ring__blank { place-self: center; padding: 16px; text-align: center; font-weight: 600; color: var(--folio-text-muted); }
    .ring__edge { position: absolute; inset: 0; pointer-events: none; background: linear-gradient(90deg, var(--folio-bg), transparent 14%, transparent 86%, var(--folio-bg)); }

    /* ---- the caption: what is in front - meta 12.5, title 32 (25 to 900px), one line at 17 ---- */
    .ring__cap { display: grid; }
    .ring__cap > * { grid-area: 1 / 1; min-inline-size: 0; }
    .ring__live, .ring__ghost { display: grid; gap: 10px; align-content: start; justify-items: start; }
    .ring__ghost { visibility: hidden; pointer-events: none; }
    .ring__say { display: grid; gap: 10px; justify-items: start; }
    /* A turn: the new words come up out of nothing where the old ones stood. */
    .ring__live .ring__say { animation: ring-say-in 320ms var(--folio-ease) both; }
    @keyframes ring-say-in { from { opacity: 0; } }
    .ring__meta { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .ring__title { margin: 0; font-size: 2rem; font-weight: 600; letter-spacing: -0.03em; line-height: 1.1; color: var(--folio-text-title); text-wrap: balance; }
    .ring__summary { margin: 0; max-inline-size: 40ch; color: var(--folio-text-muted); font-size: 1.0625rem; line-height: 1.55; text-wrap: pretty; }
    @media (max-width: 900px) { .ring__title { font-size: 1.5625rem; } }
    :host-context([lang='ka']) .ring__title { letter-spacing: -0.01em; line-height: 1.2; }
    .ring__nav { display: flex; align-items: center; flex-wrap: wrap; gap: 10px 12px; margin-block-start: 10px; }
    .ring__arrows { display: inline-flex; gap: 6px; }
    .ring__count { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }

    @media (prefers-reduced-motion: reduce) { .ring__wheel, .ring__card, .ring__card::after { transition: none; } .ring__live .ring__say { animation: none; } }
  `
})
export class Ring {
  readonly items = input.required<readonly RingItem[]>();
  readonly label = input('Selected work');
  /** Seconds between turns when nobody is touching it; 0 turns it off. */
  readonly every = input(4);
  /** The word on the way in. */
  readonly open = input('Open');
  /** The arrows' names, for a screen reader; the host passes them in the reader's language. */
  readonly previous = input('Previous piece');
  readonly next = input('Next piece');

  /** Degrees the ring has turned; negative brings the next cover to the front. */
  readonly rot = signal(0);
  readonly dragging = signal(false);
  readonly hovered = signal(false);
  readonly focused = signal(false);
  /** Whether the next caption change is the reader's doing, and so worth announcing. */
  readonly announce = signal(false);

  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly step$ = computed(() => (this.items().length ? 360 / this.items().length : 360));

  /** The index of the cover facing the reader. */
  readonly active = computed(() => {
    const n = this.items().length;
    if (!n) return 0;
    return ((Math.round(-this.rot() / this.step$()) % n) + n) % n;
  });
  readonly current = computed(() => this.items()[this.active()] ?? null);

  private timer: ReturnType<typeof setInterval> | undefined;
  private down: { x: number; rot: number; id: number } | null = null;
  private moved = false;

  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      this.start();
      destroy.onDestroy(() => this.stop());
    });
  }

  /** How many covers away from the front, the short way round. */
  distance(k: number): number {
    const n = this.items().length;
    const d = Math.abs(k - this.active());
    return Math.min(d, n - d);
  }

  /** Bring cover `k` to the front, the short way round. */
  go(k: number, byReader = true): void {
    const n = this.items().length;
    if (!n) return;
    const target = ((k % n) + n) % n;
    // Keep turning in the same direction rather than unwinding: move from the current angle.
    const current = this.rot();
    const want = -target * this.step$();
    let delta = ((want - current) % 360 + 540) % 360 - 180;
    if (Math.abs(Math.abs(delta) - 180) < 0.001) delta = k > this.active() ? -180 : 180;
    this.rot.set(current + delta);
    this.announce.set(byReader);
  }

  step(by: number): void {
    this.go(this.active() + by);
    this.start();
  }

  onCard(event: MouseEvent, k: number): void {
    if (this.moved) { event.preventDefault(); return; }
    if (k !== this.active()) { event.preventDefault(); this.go(k); this.start(); }
  }

  onKey(event: KeyboardEvent): void {
    if (event.key === 'ArrowLeft') { event.preventDefault(); this.step(-1); }
    if (event.key === 'ArrowRight') { event.preventDefault(); this.step(1); }
  }

  /**
   * A press on the wheel may become a drag. The pointer is captured only once it has moved: captured
   * at once, every click under it - a cover, the way in - went to the wheel instead of the thing
   * pressed, because a browser sends the click where the pointer was captured.
   */
  onDown(event: PointerEvent): void {
    if (event.button !== 0 && event.pointerType === 'mouse') return;
    this.down = { x: event.clientX, rot: this.rot(), id: event.pointerId };
    this.moved = false;
    this.stop();
  }

  onMove(event: PointerEvent): void {
    if (!this.down) return;
    const dx = event.clientX - this.down.x;
    if (!this.moved && Math.abs(dx) > 4) {
      this.moved = true;
      this.dragging.set(true);
      (event.currentTarget as HTMLElement).setPointerCapture?.(this.down.id);
    }
    if (this.moved) this.rot.set(this.down.rot + dx * 0.35);
  }

  onUp(): void {
    if (!this.down) return;
    this.down = null;
    if (!this.moved) { this.start(); return; }
    this.dragging.set(false);
    // Settle on the nearest cover.
    const step = this.step$();
    this.rot.set(Math.round(this.rot() / step) * step);
    this.announce.set(true);
    this.start();
  }

  private start(): void {
    this.stop();
    if (!this.inBrowser || this.every() <= 0 || this.items().length < 2) return;
    if (globalThis.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;
    this.timer = setInterval(() => {
      if (this.hovered() || this.focused() || this.dragging()) return;
      this.go(this.active() + 1, false);
    }, this.every() * 1000);
  }

  private stop(): void {
    if (this.timer) clearInterval(this.timer);
    this.timer = undefined;
  }
}
