import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import type { components } from '../../core/api/schema';
import { LayoutSpec, StyleSpec } from '../../core/api/models';
import { BREAKPOINTS, LayoutBehaviours, ORDER } from './layout-behaviour';

type Schemas = components['schemas'];
export type CardSpec = Schemas['CardSpecDto'];
type GridSpec = Schemas['GridSpecDto'];

/** What the owner set on a section or a block, in the parts that become CSS. */
export interface SpecSet {
  layout?: LayoutSpec | null;
  style?: StyleSpec | null;
  card?: CardSpec | null;
}

/**
 * The composition engine's layout half: a section's or a block's `LayoutSpec`, `StyleSpec` and
 * `CardSpec`, turned into one scoped stylesheet and a class that applies it.
 *
 * A stylesheet rather than inline styles, because most of what the owner can author cannot be
 * said inline: a span rule is "the third item spans two columns", which is a selector; a
 * responsive override is "from 1024 on, a grid of four", which is a media query. Each distinct
 * spec gets a class named for its hash and a `<style>` element in the head, written once and
 * shared by every element that carries the same spec. Under the server render the elements
 * are part of the HTML, so the page arrives laid out; the browser finds them by id and does not
 * write them twice.
 *
 * A component opts its items in with `spec-items` on the element that holds them; the layout
 * primitives lay out that element's children. The style applies to the element carrying the
 * class. The card spec is handed to `folio-work-card` as the custom properties it reads, and
 * drawn directly on every other kind's items - the rows of experience, education, certificates,
 * awards, testimonials, languages, skills and contact - through the parts they share (a mark, a
 * title, a text, a meta line), so a card spec means the same on every list.
 *
 * The admin's preview subclasses this with `prefix` and `at` so its breakpoints answer to the
 * preview pane's width (a container query) rather than the admin window's.
 *
 * What a stylesheet cannot do - a carousel's controls, autoplay, drag and wheel, a marquee's
 * pause - is handed to `LayoutBehaviours` with the class, and attached in the browser to every
 * element that carries it.
 */
@Injectable({ providedIn: 'root' })
export class CompositionStyles {
  private readonly document = inject(DOCUMENT);
  private readonly behaviours = inject(LayoutBehaviours);
  private readonly written = new Set<string>();
  /** The class names' prefix. */
  protected readonly prefix: string = 'fspec';
  /** The rule a breakpoint is written in: the viewport's width, or a container's. */
  protected readonly at: string = '@media';

  /** The class that applies these specs, or null when there is nothing to apply. */
  classFor(specs: SpecSet | null | undefined): string | null {
    if (!specs || (!specs.layout && !specs.style && !specs.card)) return null;
    const key = JSON.stringify([specs.layout ?? null, specs.style ?? null, specs.card ?? null]);
    const cls = `${this.prefix}-${hash(key)}`;
    if (!this.written.has(cls)) {
      this.written.add(cls);
      this.write(cls, specCss(cls, specs, this.at));
      this.behaviours.register(cls, specs);
    }
    return cls;
  }

  private write(id: string, css: string): void {
    const head = this.document.head;
    if (!head || this.document.getElementById(id)) return;
    const style = this.document.createElement('style');
    style.id = id;
    style.textContent = css;
    head.appendChild(style);
  }
}

/** Every rule for one class: the style, the layout at each width, the card. */
export function specCss(cls: string, specs: SpecSet, at = '@media'): string {
  const scope = `.${cls}`;
  let css = '';
  // Doubled, as the layout's items are: a section's own frame (its padding, its rule) is one
  // class deep, and the owner's style has to win over it whichever stylesheet came first.
  if (specs.style) css += styleCss(scope + scope, specs.style);
  if (specs.layout) {
    // The narrowest an item may be drawn: the card's own minimum when the owner set one.
    const min = specs.card?.sizing?.minPx ?? ITEM_MIN;
    css += layoutCss(scope, specs.layout, at, min);
    const overrides = [...(specs.layout.responsive ?? [])]
      .filter(o => BREAKPOINTS[o.breakpoint])
      .sort((a, b) => ORDER.indexOf(a.breakpoint) - ORDER.indexOf(b.breakpoint));
    for (const o of overrides) css += `${at} (min-width:${BREAKPOINTS[o.breakpoint]}px){${layoutCss(scope, o.layout, at, min)}}`;
  }
  if (specs.card) css += cardCss(scope, specs.card);
  return css;
}

// --- style ----------------------------------------------------------------------------------

/** The domain's colour roles as the site's tokens. */
export function roleColour(role: string | null | undefined): string | null {
  switch (role) {
    case 'Background': return 'var(--folio-bg)';
    case 'Surface': return 'var(--folio-surface)';
    case 'Text': return 'var(--folio-text)';
    case 'MutedText': return 'var(--folio-text-muted)';
    case 'Accent': return 'var(--folio-accent)';
    case 'Border': return 'var(--folio-border)';
    default: return null;
  }
}

/** Font steps 0..9 onto the site's -1..5: the scale tops out at the name, as the design says. */
function fontStep(step: number): string {
  return `var(--folio-step-${Math.min(Math.max(step - 1, -1), 5)})`;
}

/** Spacing steps 0..11 on the 8px rhythm: the seven tokens, then whole multiples of the last. */
function space(step: number): string {
  if (step <= 0) return '0';
  if (step <= 7) return `var(--folio-space-${step})`;
  return `calc(var(--folio-space-7) * ${step - 6})`;
}

function radius(step: number): string {
  return ['0', 'var(--folio-radius-1)', 'var(--folio-radius-2)', '10px', '14px', '20px', '28px', '999px'][Math.min(Math.max(step, 0), 7)];
}

function shadow(step: number): string {
  return [
    'none',
    '0 1px 2px rgb(0 0 0 / 0.08)',
    '0 4px 12px -4px rgb(0 0 0 / 0.16)',
    '0 12px 28px -12px rgb(0 0 0 / 0.28)',
    '0 24px 56px -20px rgb(0 0 0 / 0.38)'
  ][Math.min(Math.max(step, 0), 4)];
}

export function styleCss(scope: string, s: StyleSpec): string {
  const d: string[] = [];
  if (s.fontStep != null) d.push(`font-size:${fontStep(s.fontStep)}`);
  const text = roleColour(s.textRole);
  if (text) d.push(`color:${text}`);
  const bg = roleColour(s.backgroundRole);
  if (bg) d.push(`background:${bg}`);
  if (s.paddingStep != null) d.push(`padding:${space(s.paddingStep)}`);
  if (s.marginStep != null) d.push(`margin-block:${space(s.marginStep)}`);
  if (s.radiusStep != null) d.push(`border-radius:${radius(s.radiusStep)}`);
  if (s.shadowStep != null) d.push(`box-shadow:${shadow(s.shadowStep)}`);
  if (s.maxWidthPx != null) d.push(`max-inline-size:${s.maxWidthPx}px`);
  switch (s.align) {
    case 'Start': d.push('text-align:start'); break;
    case 'Center': d.push('text-align:center;margin-inline:auto'); break;
    case 'End': d.push('text-align:end;margin-inline-start:auto'); break;
  }
  return d.length ? `${scope}{${d.join(';')}}` : '';
}

/** The landmark a semantic tag stands for, on an element whose tag the template fixes. */
export function tagRole(tag: string | null | undefined): string | null {
  switch (tag) {
    case 'Section': return 'region';
    case 'Article': return 'article';
    case 'Aside': return 'complementary';
    case 'Figure': return 'figure';
    case 'Header': return 'banner';
    case 'Footer': return 'contentinfo';
    case 'Nav': return 'navigation';
    default: return null;
  }
}

// --- layout ---------------------------------------------------------------------------------

function gap(grid: GridSpec | null | undefined): string {
  return grid ? `${grid.gapPx}px` : 'var(--folio-space-4)';
}

/** The gap in pixels, for a breakpoint's arithmetic: the token's 24 when the spec names none. */
function gapPx(grid: GridSpec | null | undefined): number {
  return grid ? grid.gapPx : 24;
}

/** The narrowest an item of a list is drawn when nothing says otherwise: two to a phone's row would be squeezed below it. */
export const ITEM_MIN = 192;

/**
 * Columns that are never squeezed: as many as `cols`, each at least `min` wide - fewer when the
 * list is narrower than that, down to one on a phone. Each track is at least the wider of `min`
 * and a `cols`-th of the row, so a wide row has exactly `cols` and a narrow one as many as fit.
 */
function fitting(cols: number, gapCss: string, min: number): string {
  return `repeat(auto-fit,minmax(min(max(${min}px,calc((100% - ${cols - 1} * ${gapCss}) / ${cols})),100%),1fr))`;
}

/**
 * One layout primitive, laid out on the scope's `.spec-items`. `at` is the rule the breakpoints
 * are written in, and `min` the narrowest an item is drawn where the primitive adapts to the width.
 */
export function layoutCss(scope: string, l: LayoutSpec, at = '@media', min = ITEM_MIN): string {
  // Doubled on purpose: a component's own list rule is two classes deep, and the owner's
  // layout has to win over it whichever stylesheet the head received first.
  const items = `${scope} .spec-items.spec-items`;
  const child = `${items} > *`;
  const g = l.grid;
  let css = '';

  switch (l.primitive) {
    case 'Stack':
      css += `${items}{display:flex;flex-direction:column;gap:${gap(g)}}`;
      break;

    case 'Grid':
    case 'Orbit': {
      // Orbit is the work section's own wheel; anywhere else it is a grid that fits the width.
      const cols = Math.max(1, g?.columns ?? 3);
      const adapts = l.primitive === 'Orbit' || !!g?.autoFit;
      // "Fewer columns on narrow screens": each column at least `min` wide, so a phone gets one.
      // Without it the owner's count holds at every width, a phone's included.
      const template = adapts ? fitting(cols, gap(g), min) : `repeat(${cols},minmax(0,1fr))`;
      css += `${items}{display:grid;grid-template-columns:${template};gap:${gap(g)};grid-auto-flow:${g?.flowDense ? 'row dense' : 'row'}}`;
      let spans = '';
      for (const r of g?.spanRules ?? []) {
        const ratio = r.aspect ? `;aspect-ratio:${r.aspect.width} / ${r.aspect.height};--cover-ratio:${r.aspect.width} / ${r.aspect.height}` : '';
        spans += `${child}:nth-child(${r.index + 1}){grid-column:span ${Math.min(r.columnSpan, cols)};grid-row:span ${r.rowSpan}${ratio}}`;
      }
      // A larger item spans columns that a narrow grid of fewer columns does not have - it would
      // add one past the edge - so on a grid that adapts it spans only once every column fits.
      if (spans) css += adapts ? `${at} (min-width:${cols * min + (cols - 1) * gapPx(g) + 64}px){${spans}}` : spans;
      break;
    }

    case 'Masonry': {
      // As many columns as the owner set, each at least `min` wide: a phone reads one.
      const cols = Math.max(1, g?.columns ?? 3);
      css += `${items}{display:block;columns:${min}px ${cols};column-gap:${gap(g)}}${child}{break-inside:avoid;margin-block-end:${gap(g)}}`;
      break;
    }

    case 'Split':
      // Two side by side where each has room for a line of reading, one above the other where not.
      css += `${items}{display:grid;grid-template-columns:${fitting(2, gap(g), Math.max(min, 288))};gap:${gap(g)};align-items:start}`;
      break;

    case 'Carousel': {
      const c = l.carousel;
      const vertical = c?.axis === 'Vertical';
      const snap = c?.snapAlign === 'Center' ? 'center' : c?.snapAlign === 'End' ? 'end' : 'start';
      // A slide is never wider than 85% of the strip: the card's own minimum (its sizing) holds where
      // there is room, and on a phone the next slide still shows at the edge instead of the first
      // one running past it.
      css += vertical
        ? `${items}{display:grid;grid-template:none;grid-auto-flow:row;gap:${gap(g)};max-block-size:80vh;overflow-y:auto;overscroll-behavior-y:contain;scroll-snap-type:y mandatory}`
        : `${items}{display:grid;grid-template:none;grid-auto-flow:column;grid-auto-columns:minmax(min(var(--card-min,18rem),85%),var(--card-max,1fr));gap:${gap(g)};overflow-x:auto;overscroll-behavior-x:contain;scroll-snap-type:x mandatory;padding-block:var(--folio-space-2)}`;
      css += `${child}{scroll-snap-align:${snap}}`;
      // The tilt and depth are motion as much as shape - the slides turn as they are reached - so a
      // reader who asked for less motion gets the flat strip.
      if (c && (c.perspectivePx > 0 || c.tiltDeg || c.depth)) {
        css += '@media (prefers-reduced-motion: no-preference){';
        css += `${items}{perspective:${Math.max(c.perspectivePx, 1)}px}`;
        css += `${child}{transform:rotate${vertical ? 'X' : 'Y'}(${c.tiltDeg}deg) translateZ(${-Math.abs(c.depth)}px);transition:transform var(--folio-duration-medium) var(--folio-ease)}`;
        css += `${child}:hover,${child}:focus-within{transform:none}`;
        css += '}';
      }
      // The ring's material - what the owner set in the taxonomy. The piece in front is the one
      // under the pointer or holding focus: it stands at full strength and, when asked, a little
      // larger; the rest are dimmed behind it. The floor shadow and the reflection are the
      // material under every piece, motion or not.
      if (c) {
        if (c.floorShadow) css += `${child}{box-shadow:0 24px 40px -22px rgb(0 0 0 / .5)}`;
        if (c.reflection) css += `${child}{-webkit-box-reflect:below 2px linear-gradient(transparent 72%, rgb(0 0 0 / .18))}`;
        if (c.dimBack > 0) css += `${items}:hover ${child}:not(:hover):not(:focus-within),${items}:focus-within ${child}:not(:hover):not(:focus-within){opacity:${(1 - c.dimBack).toFixed(2)};transition:opacity var(--folio-duration-medium) var(--folio-ease)}`;
        if (c.frontScale > 1) css += `@media (prefers-reduced-motion: no-preference){${child}:hover,${child}:focus-within{scale:${c.frontScale}}}`;
      }
      break;
    }

    case 'Scene3D': {
      const s = l.scene;
      const layers = Math.max(1, s?.layerCount ?? 3);
      // The parallax depth (0..1) is how far apart the layers stand and how far they drift: the
      // camera's offset (--scene-x/-y from the pointer, --scene-s from the scroll, written by
      // LayoutBehaviours; 0 at rest and for a reader who asked for less motion) moves each layer
      // by its distance, so the far ones slide against the near ones.
      const p = Math.min(Math.max(s?.parallaxDepth ?? 0.4, 0), 1);
      const depth = Math.round(p * 160);
      const drift = Math.round(p * 28);
      const perspective = s ? Math.round(s.cameraDistance / Math.tan((Math.min(Math.max(s.fov, 10), 160) * Math.PI) / 360)) : 1200;
      css += `${items}{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(16rem,100%),1fr));gap:${gap(g)};perspective:${perspective}px;transform-style:preserve-3d}`;
      for (let i = 0; i < layers; i++) {
        css += `${child}:nth-child(${layers}n+${i + 1}){transform:translate3d(calc(var(--scene-x,0) * ${-i * drift}px),calc((var(--scene-y,0) + var(--scene-s,0)) * ${-i * drift}px),${-i * depth}px)}`;
      }
      css += `@media (prefers-reduced-motion: no-preference){${child}{transition:transform 160ms linear}}`;
      const lights = sceneLights(s?.lights ?? []);
      if (lights) css += `${scope}{background-image:${lights}}`;
      break;
    }

    case 'Marquee':
      css += `${scope}{overflow:hidden}${items}{display:flex;gap:${gap(g)};inline-size:max-content;animation:folio-marquee 40s linear infinite alternate}`;
      css += `${child}{flex:0 0 auto;inline-size:min(20rem,80vw)}`;
      css += '@keyframes folio-marquee{from{transform:translateX(0)}to{transform:translateX(-50%)}}';
      // Held still under the pointer, with focus inside, and by its pause button (LayoutBehaviours).
      css += `${items}:hover,${items}:focus-within,${items}.is-paused{animation-play-state:paused}`;
      css += `@media (prefers-reduced-motion: reduce){${items}{animation:none;flex-wrap:wrap;inline-size:auto}}`;
      break;

    case 'Sticky': {
      const top = l.sticky?.topOffsetPx ?? 0;
      css += `${items}{display:grid;gap:${gap(g)}}${child}{position:sticky;top:${top}px}`;
      break;
    }
  }

  // A sticky offset on any primitive pins the whole section under the header.
  if (l.sticky && l.primitive !== 'Sticky') css += `${scope}{position:sticky;top:${l.sticky.topOffsetPx}px}`;
  // An item stretched to its row's tallest keeps its own lines together at the top: a short row of
  // experience beside a long one spread its few lines over the height it was given.
  css += `${child}{align-content:start}`;
  return css;
}

/** A scene's lights as the shading on its layers: ambient as a wash, the others as a falloff from where they stand. */
function sceneLights(lights: readonly Schemas['SceneLightDto'][]): string | null {
  // The domain gives a light a colour role (Accent, Surface...), the theme's own colours; a hex
  // from older data is still read. Intensity is 0..4, full strength from 2; positions are scene
  // units -100..100 across the band, y upward; a point light reaches further the nearer it stands.
  const layers = lights
    .map(l => ({ l, colour: roleColour(l.colour) ?? (/^#[0-9a-fA-F]{6}$/.test(l.colour) ? l.colour : null) }))
    .filter((x): x is { l: Schemas['SceneLightDto']; colour: string } => x.colour !== null)
    .map(({ l, colour }) => {
      const alpha = Math.round(Math.min(Math.max(l.intensity, 0) / 2, 1) * 40);
      const tint = `color-mix(in oklab, ${colour} ${alpha}%, transparent)`;
      if (l.kind === 'Ambient') return `linear-gradient(${tint}, ${tint})`;
      const x = Math.round(50 + Math.max(-100, Math.min(100, l.x)) / 2);
      const y = Math.round(50 - Math.max(-100, Math.min(100, l.y)) / 2);
      const reach = l.kind === 'Point' ? `${Math.round(35 + Math.max(-100, Math.min(100, l.z)) / 5)}%` : '90%';
      return `radial-gradient(circle at ${x}% ${y}%, ${tint}, transparent ${reach})`;
    });
  return layers.length ? layers.join(',') : null;
}

// --- card -----------------------------------------------------------------------------------

/** The card every item of the section is drawn on, as the custom properties `folio-work-card` reads. */
export function cardCss(scope: string, c: CardSpec): string {
  const vars: string[] = [];
  switch (c.shell) {
    // A framed card holds its picture and words off the frame by the 16px every card on the site keeps.
    case 'Flat': vars.push('--card-bg:var(--folio-surface)', '--card-border:0 solid transparent', '--card-shadow:none', '--card-backdrop:none', '--card-pad:var(--folio-space-3)'); break;
    case 'Elevated': vars.push('--card-bg:var(--folio-surface)', '--card-border:0 solid transparent', `--card-shadow:${shadow(3)}`, '--card-backdrop:none', '--card-pad:var(--folio-space-3)'); break;
    case 'Outlined': vars.push('--card-bg:transparent', '--card-border:1px solid var(--folio-border)', '--card-shadow:none', '--card-backdrop:none', '--card-pad:var(--folio-space-3)'); break;
    case 'Glass': vars.push('--card-bg:var(--folio-panel)', '--card-border:1px solid var(--folio-border)', '--card-shadow:var(--folio-panel-edge)', '--card-backdrop:var(--folio-panel-blur)', '--card-pad:var(--folio-space-3)'); break;
    case 'Bare': vars.push('--card-bg:transparent', '--card-border:0 solid transparent', '--card-shadow:none', '--card-backdrop:none', '--card-pad:0'); break;
  }
  if (c.aspect?.width && c.aspect.height) vars.push(`--cover-ratio:${c.aspect.width} / ${c.aspect.height}`);
  vars.push(`--card-fit:${c.mediaFit === 'Contain' ? 'contain' : c.mediaFit === 'Fill' ? 'fill' : 'cover'}`);
  if (c.sizing) vars.push(`--card-min:${c.sizing.minPx}px`, `--card-max:${c.sizing.maxPx}px`);
  if (c.titleFontStep != null) vars.push(`--card-title-size:${fontStep(c.titleFontStep)}`);

  // The slots the owner kept; every one left out is hidden. An empty list means all of them.
  const slots = new Set(c.slots ?? []);
  if (slots.size > 0) {
    const show = (slot: string, display: string) => (slots.has(slot) ? display : 'none');
    vars.push(
      `--card-media:${show('Media', 'block')}`,
      `--card-title:${show('Title', 'block')}`,
      `--card-summary:${show('Summary', 'block')}`,
      `--card-tags:${show('Tags', 'inline-flex')}`,
      `--card-meta:${show('Meta', 'inline')}`,
      `--card-meta-line:${show('Meta', 'flex')}`,
      `--card-actions:${show('Actions', 'inline-flex')}`
    );
  }
  return `${scope}{${vars.join(';')}}` + itemCardCss(scope, c);
}

/** The parts of a list row each card slot stands for, in every section's markup; `data-slot` names one anywhere. */
const SLOT_PARTS: Record<string, string> = {
  Media: '[data-slot=media],.row__logo,.skills__mark',
  Title: '[data-slot=title],.row__title,.languages__name,.skills__name,.quote__author',
  Summary: '[data-slot=summary],.row__text,.row__note,.quote__body,.languages__text,.skills__note',
  Tags: '[data-slot=tags],.timeline__highlights,.skills__chip',
  Meta: '[data-slot=meta],.meta>:not(.quote__author),.languages__level,.skills__level',
  Actions: '[data-slot=actions],.row__external,.quote__reply'
};

/**
 * The card drawn on the items of every list that is not the work grid (whose `folio-work-card`
 * reads the custom properties above): the shell as the item's frame, the sizing as its width, the
 * picture's shape and fit on its mark, the title's size, and the slots left out hidden.
 */
function itemCardCss(scope: string, c: CardSpec): string {
  const item = `${scope} .spec-items.spec-items>:not(folio-work-card):not(.section__empty)`;
  const part = (slot: string) => SLOT_PARTS[slot].split(',').map(sel => `${item} ${sel}`).join(',');
  let css = `${item}{background:var(--card-bg);border:var(--card-border);box-shadow:var(--card-shadow);backdrop-filter:var(--card-backdrop);-webkit-backdrop-filter:var(--card-backdrop);padding:var(--card-pad,var(--folio-space-3));border-radius:var(--folio-radius-2)`;
  if (c.sizing) css += `;min-inline-size:min(${c.sizing.minPx}px,100%);max-inline-size:${c.sizing.maxPx}px`;
  css += '}';
  if (c.aspect?.width && c.aspect.height) css += `${part('Media')}{aspect-ratio:${c.aspect.width} / ${c.aspect.height};block-size:auto}`;
  css += `:is(${part('Media')}) :is(img,video){object-fit:${c.mediaFit === 'Contain' ? 'contain' : c.mediaFit === 'Fill' ? 'fill' : 'cover'}}`;
  if (c.titleFontStep != null) css += `${part('Title')}{font-size:${fontStep(c.titleFontStep)}}`;
  const kept = new Set(c.slots ?? []);
  if (kept.size > 0) for (const slot of Object.keys(SLOT_PARTS)) if (slot !== 'Title' && !kept.has(slot)) css += `${part(slot)}{display:none}`;
  return css;
}

/** A short, stable name for a spec: FNV-1a over its JSON, in base 36. */
function hash(text: string): string {
  let h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) {
    h ^= text.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return (h >>> 0).toString(36);
}
