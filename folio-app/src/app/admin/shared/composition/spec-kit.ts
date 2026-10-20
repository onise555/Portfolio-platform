import type { components } from '../../../core/api/schema';

type Schemas = components['schemas'];
export type LayoutSpec = Schemas['LayoutSpecDto'];
export type GridSpec = Schemas['GridSpecDto'];
export type SpanRule = Schemas['SpanRuleDto'];
export type CarouselSpec = Schemas['CarouselSpecDto'];
export type SceneSpec = Schemas['Scene3DSpecDto'];
export type SceneLight = Schemas['SceneLightDto'];
export type StickySpec = Schemas['StickySpecDto'];
export type ResponsiveOverride = Schemas['ResponsiveOverrideDto'];
export type MotionSpec = Schemas['MotionSpecDto'];
export type MotionTrack = Schemas['MotionTrackDto'];
export type Keyframe = Schemas['KeyframeDto'];
export type Easing = Schemas['EasingDto'];
export type Stagger = Schemas['StaggerDto'];
export type ScrollBinding = Schemas['ScrollBindingDto'];
export type StyleSpec = Schemas['StyleSpecDto'];
export type LensSpec = Schemas['LensSpecDto'];
export type CardSpec = Schemas['CardSpecDto'];

/**
 * The composition system's vocabulary for the admin's forms: the domain's enums with the names
 * an owner reads, the domain's numeric limits, a valid starting value for every spec, a line
 * that says what a spec does, and the domain's own rules checked before the API is asked.
 *
 * The limits are copied from the value objects in `Folio.Domain/Composition` (each names the
 * file it came from) because the API publishes the enums but not the ranges; a number input
 * that let the owner type 13 columns would only be refused on save, with the form already
 * closed. The rules in `*Issues` are the same ones the factories enforce, phrased for a person,
 * so a refusal is seen beside the field that causes it rather than after a round trip.
 */

// --- the domain's enums, as the build knows them ---------------------------------------------
// `AdminEnums.values(name, fallback)` answers the live list; these are what a select shows until
// it has answered, and what a value narrows to.

export const ENUM = {
  LayoutPrimitive: ['Stack', 'Grid', 'Masonry', 'Split', 'Carousel', 'Scene3D', 'Marquee', 'Orbit', 'Sticky'],
  CarouselAxis: ['Horizontal', 'Vertical'],
  SnapAlign: ['Start', 'Center'],
  WheelBehavior: ['ScrollPage', 'AdvanceSlides', 'Ignore'],
  Breakpoint: ['Sm', 'Md', 'Lg', 'Xl'],
  LightKind: ['Ambient', 'Directional', 'Point'],
  ColorRole: ['Background', 'Surface', 'Text', 'MutedText', 'Accent', 'Border'],
  MotionTrigger: ['OnLoad', 'OnScrollEnter', 'OnScrollProgress', 'OnHover', 'OnPress', 'OnInView', 'Continuous'],
  AnimatableProperty: [
    'Opacity', 'TranslateX', 'TranslateY', 'TranslateZ', 'RotateX', 'RotateY', 'RotateZ', 'Scale', 'SkewX', 'SkewY',
    'Blur', 'Brightness', 'Saturate', 'ClipPath', 'Perspective', 'LetterSpacing', 'PathOffset'
  ],
  EasingKind: ['Linear', 'Standard', 'Emphasized', 'Custom', 'Spring'],
  StaggerFrom: ['First', 'Last', 'Center', 'Edges'],
  StaggerOrder: ['Sequential', 'Random'],
  SemanticTag: ['Div', 'Section', 'Article', 'Aside', 'Figure', 'Header', 'Footer', 'Nav'],
  Alignment: ['Start', 'Center', 'End'],
  CardShell: ['Flat', 'Elevated', 'Outlined', 'Glass', 'Bare'],
  CardSlot: ['Media', 'Title', 'Summary', 'Tags', 'Meta', 'Actions'],
  MediaFit: ['Cover', 'Contain', 'Fill'],
  Emphasis: ['Normal', 'Muted', 'Strong'],
  AudienceLens: ['None', 'Recruiter', 'Engineer', 'Client']
} as const satisfies Record<string, readonly string[]>;

export type EnumName = keyof typeof ENUM;

/** What each value is called on screen. A value the build does not know is spelled out from its identifier. */
const LABELS: Partial<Record<EnumName, Record<string, string>>> = {
  LayoutPrimitive: {
    Stack: 'Stack - one column', Grid: 'Grid', Masonry: 'Masonry - staggered columns', Split: 'Split - two columns',
    Carousel: 'Carousel - a scrolling row', Scene3D: '3D scene - layers in depth', Marquee: 'Marquee - a drifting strip',
    Orbit: 'Orbit - the work wheel', Sticky: 'Sticky - items pin as you scroll'
  },
  CarouselAxis: { Horizontal: 'Sideways', Vertical: 'Up and down' },
  SnapAlign: { Start: 'To the start edge', Center: 'To the centre' },
  WheelBehavior: { ScrollPage: 'Scrolls the page', AdvanceSlides: 'Moves to the next slide', Ignore: 'Does nothing' },
  Breakpoint: { Sm: 'Small screens and up (480 px)', Md: 'Medium and up (768 px)', Lg: 'Large and up (1024 px)', Xl: 'Extra large and up (1440 px)' },
  LightKind: { Ambient: 'Ambient - from everywhere', Directional: 'Directional - like the sun', Point: 'Point - like a bulb' },
  ColorRole: { Background: 'Page background', Surface: 'Surface', Text: 'Text', MutedText: 'Muted text', Accent: 'Accent', Border: 'Border' },
  MotionTrigger: {
    OnLoad: 'When the page loads', OnScrollEnter: 'When scrolled into view, once', OnScrollProgress: 'Tied to scrolling',
    OnHover: 'On hover', OnPress: 'On press', OnInView: 'Each time it comes into view', Continuous: 'Continuously, back and forth'
  },
  AnimatableProperty: {
    Opacity: 'Fade (opacity)', TranslateX: 'Move sideways', TranslateY: 'Move up or down', TranslateZ: 'Move toward the reader',
    RotateX: 'Tilt forward or back', RotateY: 'Turn left or right', RotateZ: 'Spin', Scale: 'Grow or shrink',
    SkewX: 'Slant sideways', SkewY: 'Slant up or down', Blur: 'Blur', Brightness: 'Brightness', Saturate: 'Colour saturation',
    ClipPath: 'Reveal from the bottom', Perspective: 'Perspective', LetterSpacing: 'Letter spacing', PathOffset: 'Along a path'
  },
  EasingKind: { Linear: 'Even speed', Standard: 'Standard ease', Emphasized: 'Emphasised ease', Custom: 'Custom curve', Spring: 'Spring' },
  StaggerFrom: { First: 'From the first', Last: 'From the last', Center: 'From the middle out', Edges: 'From the edges in' },
  StaggerOrder: { Sequential: 'In order', Random: 'Shuffled' },
  SemanticTag: {
    Div: 'Plain block', Section: 'Section (a region)', Article: 'Article', Aside: 'Aside (related content)',
    Figure: 'Figure', Header: 'Header', Footer: 'Footer', Nav: 'Navigation'
  },
  Alignment: { Start: 'Start', Center: 'Centred', End: 'End' },
  CardShell: { Flat: 'Flat', Elevated: 'Raised, with a shadow', Outlined: 'Outlined', Glass: 'Glass', Bare: 'Bare, no frame' },
  CardSlot: { Media: 'Picture', Title: 'Title', Summary: 'Summary', Tags: 'Tags', Meta: 'Details (year, role)', Actions: 'Actions' },
  MediaFit: { Cover: 'Fill the frame, cropping', Contain: 'Show it whole', Fill: 'Stretch to the frame' }
};

export function label(name: EnumName, value: string | null | undefined): string {
  if (!value) return '';
  return LABELS[name]?.[value] ?? value.replace(/([a-z0-9])([A-Z])/g, '$1 $2');
}

/** The label without its explanation: "Masonry" for "Masonry - staggered columns", for summary lines. */
export function shortLabel(name: EnumName, value: string | null | undefined): string {
  return label(name, value).split(' - ')[0].split(' (')[0];
}

// --- the domain's limits --------------------------------------------------------------------

export interface NumberRule { min?: number; max?: number; step?: number; }

/** Every range the domain's factories enforce, by the field it guards. */
export const LIMIT = {
  gridColumns: { min: 1, max: 12, step: 1 },           // GridSpec
  gridGapPx: { min: 0, max: 200, step: 1 },            // GridSpec
  spanRules: 24,                                       // GridSpec.MaxSpanRules
  spanIndex: { min: 0, step: 1 },                      // SpanRule
  spanColumns: { min: 1, max: 12, step: 1 },           // SpanRule
  spanRows: { min: 1, max: 6, step: 1 },               // SpanRule
  aspectPart: { min: 1, max: 32, step: 1 },            // AspectRatio
  perspectivePx: { min: 0, max: 4000, step: 10 },      // CarouselSpec
  depth: { min: 0, max: 1, step: 0.05 },               // CarouselSpec
  autoplayMs: { min: 1000, max: 30000, step: 500 },    // CarouselSpec
  dragInertia: { min: 0, max: 1, step: 0.05 },         // CarouselSpec
  tiltDeg: { min: 0, max: 45, step: 1 },               // CarouselSpec
  dimBack: { min: 0, max: 0.8, step: 0.05 },           // CarouselSpec.MaxDimBack
  frontScale: { min: 1, max: 1.12, step: 0.01 },       // CarouselSpec.MaxFrontScale
  fov: { min: 20, max: 120, step: 1 },                 // Scene3DSpec
  parallaxDepth: { min: 0, max: 1, step: 0.05 },       // Scene3DSpec
  layerCount: { min: 1, max: 8, step: 1 },             // Scene3DSpec
  cameraDistance: { min: 1, step: 10 },                // Scene3DSpec: positive, no ceiling
  lights: 6,                                           // Scene3DSpec.MaxLights
  intensity: { min: 0, max: 4, step: 0.1 },            // SceneLight
  lightAxis: { min: -100, max: 100, step: 1 },         // SceneLight
  stickyTopPx: { min: 0, max: 400, step: 1 },          // StickySpec
  durationMs: { min: 16, max: 60000, step: 10 },       // Duration
  delayMs: { min: 0, max: 10000, step: 10 },           // Delay
  progress: { min: 0, max: 1, step: 0.01 },            // Keyframe, ScrollBinding
  bezierX: { min: 0, max: 1, step: 0.01 },             // Easing.Custom
  bezierY: { step: 0.01 },                             // Easing.Custom: unbounded
  springPositive: { min: 0.01, step: 0.1 },            // SpringSpec: mass, stiffness, damping > 0
  springVelocity: { step: 0.1 },                       // SpringSpec
  fontStep: { min: 0, max: 9, step: 1 },               // StyleSpec.MaxFontStep
  spaceStep: { min: 0, max: 11, step: 1 },             // StyleSpec.MaxSpaceStep
  radiusStep: { min: 0, max: 7, step: 1 },             // StyleSpec.MaxRadiusStep
  shadowStep: { min: 0, max: 4, step: 1 },             // StyleSpec.MaxShadowStep
  maxWidthPx: { min: 240, max: 1920, step: 10 },       // StyleSpec
  sizingPx: { min: 40, max: 1200, step: 10 }           // Sizing
} as const;

/** The properties a reader who asked for reduced motion may still be shown (MotionSpec). */
export const REDUCED_SAFE: readonly string[] = ['Opacity', 'Brightness', 'Saturate'];

/** What a keyframe's number means for each property, as the public renderer writes it. */
export const PROPERTY_UNIT: Record<string, { unit: string; rule: NumberRule; from: number; to: number }> = {
  Opacity: { unit: '0 hidden, 1 shown', rule: { min: 0, max: 1, step: 0.05 }, from: 0, to: 1 },
  TranslateX: { unit: 'px', rule: { step: 1 }, from: -24, to: 0 },
  TranslateY: { unit: 'px', rule: { step: 1 }, from: 24, to: 0 },
  TranslateZ: { unit: 'px', rule: { step: 1 }, from: -40, to: 0 },
  RotateX: { unit: 'degrees', rule: { step: 1 }, from: 12, to: 0 },
  RotateY: { unit: 'degrees', rule: { step: 1 }, from: 12, to: 0 },
  RotateZ: { unit: 'degrees', rule: { step: 1 }, from: -4, to: 0 },
  Scale: { unit: '1 is actual size', rule: { min: 0, step: 0.05 }, from: 0.95, to: 1 },
  SkewX: { unit: 'degrees', rule: { step: 1 }, from: 6, to: 0 },
  SkewY: { unit: 'degrees', rule: { step: 1 }, from: 6, to: 0 },
  Blur: { unit: 'px', rule: { min: 0, step: 1 }, from: 8, to: 0 },
  Brightness: { unit: '1 is unchanged', rule: { min: 0, step: 0.05 }, from: 0.8, to: 1 },
  Saturate: { unit: '1 is unchanged', rule: { min: 0, step: 0.05 }, from: 0, to: 1 },
  ClipPath: { unit: '% hidden from the bottom', rule: { min: 0, max: 100, step: 1 }, from: 100, to: 0 },
  Perspective: { unit: 'px', rule: { min: 1, step: 10 }, from: 800, to: 1200 },
  LetterSpacing: { unit: 'em', rule: { step: 0.01 }, from: 0.1, to: 0 },
  PathOffset: { unit: '% along the path', rule: { min: 0, max: 100, step: 1 }, from: 0, to: 100 }
};

export function unitOf(property: string): { unit: string; rule: NumberRule; from: number; to: number } {
  return PROPERTY_UNIT[property] ?? { unit: '', rule: { step: 0.01 }, from: 0, to: 1 };
}

// --- reading a number from an input ---------------------------------------------------------

/** A number held to a rule: clamped, put on the step's grid, and without float dust. */
export function fit(value: number, rule: NumberRule): number {
  let v = value;
  if (rule.min !== undefined) v = Math.max(rule.min, v);
  if (rule.max !== undefined) v = Math.min(rule.max, v);
  if (rule.step) {
    const base = rule.min ?? 0;
    v = base + Math.round((v - base) / rule.step) * rule.step;
    const decimals = (String(rule.step).split('.')[1] ?? '').length;
    v = Number(v.toFixed(decimals));
    if (rule.max !== undefined && v > rule.max) v -= rule.step;
  }
  return v;
}

/**
 * The number an input now holds, held to its rule, or the previous value when it holds none.
 * The input is rewritten with what was kept, so the field never shows a number that was refused.
 */
export function readNumber(e: Event, rule: NumberRule, previous: number): number {
  const el = e.target as HTMLInputElement;
  const raw = el.valueAsNumber;
  const v = Number.isFinite(raw) ? fit(raw, rule) : previous;
  el.value = String(v);
  return v;
}

/** As `readNumber`, for a field that may be left empty: empty is null. */
export function readOptionalNumber(e: Event, rule: NumberRule): number | null {
  const el = e.target as HTMLInputElement;
  if (el.value.trim() === '') return null;
  const raw = el.valueAsNumber;
  if (!Number.isFinite(raw)) { el.value = ''; return null; }
  const v = fit(raw, rule);
  el.value = String(v);
  return v;
}

export function inputValue(e: Event): string { return (e.target as HTMLInputElement).value; }
export function inputChecked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }

/** A list with one item moved by one place; the list unchanged when it cannot move. */
export function moved<T>(list: readonly T[], i: number, by: -1 | 1): T[] {
  const j = i + by;
  const next = [...list];
  if (j < 0 || j >= list.length) return next;
  [next[i], next[j]] = [next[j], next[i]];
  return next;
}

// --- valid starting points ------------------------------------------------------------------
// Each passes its domain factory as it stands, so "Set one" never produces a refusal.

// Fewer columns on narrow screens from the start: a first grid that squeezes a phone into three
// columns of 90px is a default nobody chose.
export const defaultGrid = (): GridSpec => ({ columns: 3, gapPx: 24, autoFit: true, flowDense: false, spanRules: [] });
export const defaultCarousel = (): CarouselSpec => ({
  axis: 'Horizontal', loop: false, snapAlign: 'Start', perspectivePx: 0, depth: 0,
  autoplayMs: null, dragInertia: 0.5, tiltDeg: 0, wheel: 'ScrollPage',
  reflection: false, floorShadow: true, dimBack: 0.55, frontScale: 1
});
export const defaultScene = (): SceneSpec => ({ fov: 50, parallaxDepth: 0.4, layerCount: 3, cameraDistance: 600, lights: [] });
export const defaultSticky = (): StickySpec => ({ topOffsetPx: 0 });
export const defaultLight = (kind = 'Directional'): SceneLight => (
  { kind, colour: 'Accent', intensity: 1, x: 0, y: 0, z: kind === 'Ambient' ? 0 : 10 }
);

export function defaultLayout(primitive = 'Stack'): LayoutSpec {
  return withPrimitive({ primitive, grid: null, carousel: null, scene: null, sticky: null, responsive: [] }, primitive);
}

/** Which part of a layout a primitive needs; the domain refuses the others ("spec_orphan"). */
export function partOf(primitive: string): 'grid' | 'carousel' | 'scene' | 'sticky' | null {
  switch (primitive) {
    case 'Grid': case 'Masonry': return 'grid';
    case 'Carousel': return 'carousel';
    case 'Scene3D': return 'scene';
    case 'Sticky': return 'sticky';
    default: return null;
  }
}

/** The layout on another primitive: its own part kept or started, every other part dropped. */
export function withPrimitive(l: LayoutSpec, primitive: string, keep: Partial<Pick<LayoutSpec, 'grid' | 'carousel' | 'scene' | 'sticky'>> = {}): LayoutSpec {
  const part = partOf(primitive);
  return {
    ...l,
    primitive,
    grid: part === 'grid' ? (l.grid ?? keep.grid ?? defaultGrid()) : null,
    carousel: part === 'carousel' ? (l.carousel ?? keep.carousel ?? defaultCarousel()) : null,
    scene: part === 'scene' ? (l.scene ?? keep.scene ?? defaultScene()) : null,
    sticky: part === 'sticky' ? (l.sticky ?? keep.sticky ?? defaultSticky()) : null
  };
}

export function defaultTrack(property = 'Opacity', durationMs = 400): MotionTrack {
  const u = unitOf(property);
  return { property, durationMs, delayMs: 0, keyframes: [{ at: 0, value: u.from, easing: null }, { at: 1, value: u.to, easing: null }] };
}

export function defaultMotion(trigger = 'OnInView'): MotionSpec {
  return { trigger, tracks: effectTracks(restsAtStart(trigger) ? 'brighten' : 'fade', 400, 0), stagger: null, scroll: scrollFor(trigger, null), reducedMotionFallback: null };
}

export const defaultScroll = (): ScrollBinding => ({ start: 0, end: 1, scrub: true, pin: false, snap: false });
export const defaultStagger = (): Stagger => ({ stepMs: 80, from: 'First', order: 'Sequential' });

/** The scroll binding a trigger may carry: required by OnScrollProgress, allowed on OnScrollEnter, refused elsewhere. */
export function scrollFor(trigger: string, current: ScrollBinding | null | undefined): ScrollBinding | null {
  if (trigger === 'OnScrollProgress') return current ?? defaultScroll();
  if (trigger === 'OnScrollEnter') return current ?? null;
  return null;
}

export const defaultStyle = (): StyleSpec => ({
  tag: 'Div', fontStep: null, textRole: null, backgroundRole: null, paddingStep: null, marginStep: null,
  radiusStep: null, shadowStep: null, maxWidthPx: null, align: null
});

export const defaultCard = (): CardSpec => ({
  shell: 'Flat', aspect: { width: 4, height: 3 }, mediaFit: 'Cover', slots: ['Media', 'Title', 'Summary', 'Tags', 'Meta', 'Actions'],
  sizing: { minPx: 240, maxPx: 480 }, enter: null, hover: null, press: null, titleFontStep: null
});

export type SpecKind = 'Layout' | 'Motion' | 'Card' | 'Style';
export type AnySpec = LayoutSpec | MotionSpec | CardSpec | StyleSpec;

export function defaultFor(kind: string): AnySpec {
  switch (kind) {
    case 'Motion': return defaultMotion();
    case 'Card': return defaultCard();
    case 'Style': return defaultStyle();
    default: return defaultLayout();
  }
}

/**
 * A stored spec (a preset's text, parsed) made whole: missing fields take the default's, so a
 * hand-written preset that left out `loop` still opens in the form. Null when it is not an object.
 */
export function completeSpec(kind: string, raw: unknown): AnySpec | null {
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return null;
  const r = raw as Record<string, unknown>;
  switch (kind) {
    case 'Motion': {
      const m = { ...defaultMotion(), ...r } as MotionSpec;
      return Array.isArray(m.tracks) ? m : null;
    }
    case 'Card': {
      const c = { ...defaultCard(), ...r } as CardSpec;
      return Array.isArray(c.slots) ? c : null;
    }
    case 'Style': return { ...defaultStyle(), ...r } as StyleSpec;
    default: {
      const l = { ...defaultLayout(), ...r } as LayoutSpec;
      if (typeof l.primitive !== 'string') return null;
      const full = withPrimitive(l, l.primitive);
      return {
        ...full,
        grid: full.grid ? { ...defaultGrid(), ...full.grid } : null,
        carousel: full.carousel ? { ...defaultCarousel(), ...full.carousel } : null,
        scene: full.scene ? { ...defaultScene(), ...full.scene } : null,
        responsive: Array.isArray(full.responsive) ? full.responsive : []
      };
    }
  }
}

// --- one line each --------------------------------------------------------------------------

const seconds = (ms: number) => (ms % 1000 === 0 ? `${ms / 1000} s` : `${(ms / 1000).toFixed(1)} s`);

export function layoutSummary(l: LayoutSpec | null | undefined): string {
  if (!l) return 'None';
  const bits: string[] = [shortLabel('LayoutPrimitive', l.primitive)];
  const g = l.grid;
  if (g && l.primitive !== 'Masonry') bits.push(`${g.autoFit ? 'up to ' : ''}${g.columns} column${g.columns === 1 ? '' : 's'}`, `${g.gapPx} px gap`);
  if (g && l.primitive === 'Masonry') bits.push(`${g.columns} column${g.columns === 1 ? '' : 's'}`, `${g.gapPx} px gap`);
  if (g?.spanRules?.length) bits.push(`${g.spanRules.length} wide item${g.spanRules.length === 1 ? '' : 's'}`);
  const c = l.carousel;
  if (c) {
    bits.push(label('CarouselAxis', c.axis).toLowerCase(), `snaps ${c.snapAlign === 'Center' ? 'to the centre' : 'to the start'}`);
    if (c.loop) bits.push('loops');
    if (c.autoplayMs) bits.push(`advances every ${seconds(c.autoplayMs)}`);
    if (c.tiltDeg) bits.push(`tilted ${c.tiltDeg}°`);
    if (c.reflection) bits.push('reflected');
    if (!c.floorShadow) bits.push('no floor shadow');
    if (c.dimBack) bits.push(`back dimmed ${Math.round(c.dimBack * 100)}%`);
    if (c.frontScale !== 1) bits.push(`front ×${c.frontScale}`);
  }
  const s = l.scene;
  if (s) bits.push(`${s.layerCount} layer${s.layerCount === 1 ? '' : 's'}`, `${s.fov}° view`, `${s.lights?.length ?? 0} light${s.lights?.length === 1 ? '' : 's'}`);
  if (l.sticky) bits.push(`${l.sticky.topOffsetPx} px from the top`);
  if (l.responsive?.length) bits.push(`changes at ${l.responsive.map(o => `${shortLabel('LayoutPrimitive', o.layout.primitive)} from ${o.breakpoint}`).join(', ')}`);
  return bits.join(' · ');
}

export function motionSummary(m: MotionSpec | null | undefined): string {
  if (!m) return 'None';
  const tracks = m.tracks ?? [];
  const longest = Math.max(0, ...tracks.map(t => t.delayMs + t.durationMs));
  const bits = [
    label('MotionTrigger', m.trigger),
    tracks.length ? tracks.map(t => label('AnimatableProperty', t.property).toLowerCase()).join(', ') : 'no tracks yet',
    longest ? `${longest} ms` : null,
    m.stagger ? `items ${m.stagger.stepMs} ms apart` : null,
    m.scroll ? (m.scroll.scrub ? 'follows the scroll' : 'starts on scroll') : null,
    m.reducedMotionFallback ? 'with a reduced-motion version' : null
  ];
  return bits.filter(Boolean).join(' · ');
}

export function styleSummary(s: StyleSpec | null | undefined): string {
  if (!s) return 'None';
  const bits = [
    s.tag !== 'Div' ? shortLabel('SemanticTag', s.tag) : null,
    s.fontStep != null ? `type size ${s.fontStep}` : null,
    s.textRole ? `${label('ColorRole', s.textRole).toLowerCase()} text` : null,
    s.backgroundRole ? `on ${label('ColorRole', s.backgroundRole).toLowerCase()}` : null,
    s.paddingStep != null ? `padding ${s.paddingStep}` : null,
    s.marginStep != null ? `spacing ${s.marginStep}` : null,
    s.radiusStep != null ? `corners ${s.radiusStep}` : null,
    s.shadowStep != null ? `shadow ${s.shadowStep}` : null,
    s.maxWidthPx != null ? `at most ${s.maxWidthPx} px wide` : null,
    s.align ? label('Alignment', s.align).toLowerCase() : null
  ].filter(Boolean);
  return bits.length ? bits.join(' · ') : 'Plain block, nothing overridden';
}

export function cardSummary(c: CardSpec | null | undefined): string {
  if (!c) return 'None';
  const motions = [c.enter ? 'enter' : null, c.hover ? 'hover' : null, c.press ? 'press' : null].filter(Boolean);
  return [
    shortLabel('CardShell', c.shell).split(',')[0],
    c.aspect ? `${c.aspect.width}:${c.aspect.height}` : null,
    label('MediaFit', c.mediaFit).toLowerCase(),
    (c.slots ?? []).map(s => label('CardSlot', s).split(' (')[0].toLowerCase()).join(', '),
    c.sizing ? `${c.sizing.minPx}-${c.sizing.maxPx} px wide` : null,
    motions.length ? `motion on ${motions.join(', ')}` : null
  ].filter(Boolean).join(' · ');
}

export function lensSummary(l: LensSpec | null | undefined): string {
  const to = l?.visibleTo ?? [];
  const bits = [to.length ? `for ${to.join(', ')}` : 'for everyone', l?.emphasis ? `${l.emphasis.toLowerCase()} for them` : null];
  return bits.filter(Boolean).join(' · ');
}

export function summaryFor(kind: string, spec: unknown): string {
  switch (kind) {
    case 'Motion': return motionSummary(spec as MotionSpec);
    case 'Card': return cardSummary(spec as CardSpec);
    case 'Style': return styleSummary(spec as StyleSpec);
    default: return layoutSummary(spec as LayoutSpec);
  }
}

// --- the domain's rules, before the API is asked ---------------------------------------------

export function layoutIssues(l: LayoutSpec | null | undefined, nested = false): string[] {
  if (!l) return [];
  const out: string[] = [];
  const g = l.grid;
  if (g) {
    const rules = g.spanRules ?? [];
    if (rules.length > LIMIT.spanRules) out.push(`At most ${LIMIT.spanRules} wide items.`);
    const seen = new Set<number>();
    for (const r of rules) {
      if (seen.has(r.index)) out.push(`Item ${r.index + 1} has two size rules; keep one.`);
      seen.add(r.index);
      if (r.columnSpan > g.columns) out.push(`Item ${r.index + 1} spans ${r.columnSpan} columns, but the grid has ${g.columns}.`);
    }
  }
  const s = l.scene;
  if (s) {
    const lights = s.lights ?? [];
    if (lights.length > LIMIT.lights) out.push(`A scene takes at most ${LIMIT.lights} lights.`);
    if (lights.filter(x => x.kind === 'Ambient').length > 1) out.push('A scene has at most one ambient light.');
  }
  const breakpoints = (l.responsive ?? []).map(o => o.breakpoint);
  if (new Set(breakpoints).size !== breakpoints.length) out.push('Each screen size can be changed only once.');
  if (nested && l.responsive?.length) out.push('A screen-size change cannot have its own screen-size changes.');
  for (const o of l.responsive ?? []) out.push(...layoutIssues(o.layout, true).map(x => `${label('Breakpoint', o.breakpoint)}: ${x}`));
  return out;
}

export function isReducedSafe(m: MotionSpec): boolean {
  return (m.tracks ?? []).every(t => REDUCED_SAFE.includes(t.property));
}

export function motionIssues(m: MotionSpec | null | undefined, fallback = false): string[] {
  if (!m) return [];
  const out: string[] = [];
  const tracks = m.tracks ?? [];
  if (!tracks.length) out.push('A motion needs at least one track.');
  const props = tracks.map(t => t.property);
  if (new Set(props).size !== props.length) out.push('Two tracks cannot move the same property.');
  if (m.trigger === 'OnScrollProgress' && !m.scroll) out.push('Tied to scrolling needs its scroll range.');
  if (m.scroll && m.scroll.start >= m.scroll.end) out.push('The scroll range must start before it ends.');
  if (m.scroll?.scrub && m.scroll.snap) out.push('Following the scroll and snapping cannot both be on.');
  if (fallback && !isReducedSafe(m)) out.push('The reduced-motion version may only fade, dim or desaturate.');
  if (!fallback && tracks.length && !isReducedSafe(m) && !m.reducedMotionFallback) {
    out.push('This motion moves things, so it needs a reduced-motion version for readers who asked for less motion.');
  }
  if (m.reducedMotionFallback) out.push(...motionIssues(m.reducedMotionFallback, true).map(x => `Reduced-motion version: ${x}`));
  return out;
}

export function styleIssues(s: StyleSpec | null | undefined): string[] {
  if (!s) return [];
  return s.textRole && s.backgroundRole && s.textRole === s.backgroundRole ? ['Text and background cannot use the same colour.'] : [];
}

export function cardIssues(c: CardSpec | null | undefined): string[] {
  if (!c) return [];
  const out: string[] = [];
  if (!c.slots?.includes('Title')) out.push('A card always shows its title.');
  if (c.sizing && c.sizing.minPx > c.sizing.maxPx) out.push('The narrowest a card may be is wider than the widest.');
  for (const [name, spec] of [['Entrance', c.enter], ['Hover', c.hover], ['Press', c.press]] as const) {
    out.push(...motionIssues(spec).map(x => `${name} motion: ${x}`));
  }
  return out;
}

// --- effects: the motions most owners want, by name -----------------------------------------

/**
 * A named effect is a set of tracks, each property moving from a value to its resting one, all
 * on one timing and one ease. The picker writes these; a motion whose tracks are exactly one
 * effect's (at any duration, delay and named ease) reads back as that effect, and anything else
 * is "Custom", edited track by track.
 *
 * Entrances start away from rest and arrive; the `rest` effects start at rest and leave it,
 * because a hover, a press or a loop sits at the start of its timeline until it is played - a
 * fade-in on hover would leave the item invisible until the pointer found it.
 */
export const EFFECTS: readonly { id: string; name: string; rest: boolean; moves: readonly (readonly [string, number, number])[] }[] = [
  { id: 'fade', name: 'Fade in', rest: false, moves: [['Opacity', 0, 1]] },
  { id: 'rise', name: 'Rise into place', rest: false, moves: [['Opacity', 0, 1], ['TranslateY', 24, 0]] },
  { id: 'slide', name: 'Slide in from the side', rest: false, moves: [['Opacity', 0, 1], ['TranslateX', -32, 0]] },
  { id: 'scale', name: 'Grow into place', rest: false, moves: [['Opacity', 0, 1], ['Scale', 0.94, 1]] },
  { id: 'blur', name: 'Come into focus', rest: false, moves: [['Opacity', 0, 1], ['Blur', 8, 0]] },
  { id: 'tilt', name: 'Tilt up', rest: false, moves: [['Opacity', 0, 1], ['RotateX', 14, 0]] },
  { id: 'lift', name: 'Lift', rest: true, moves: [['TranslateY', 0, -4], ['Scale', 1, 1.02]] },
  { id: 'brighten', name: 'Brighten', rest: true, moves: [['Brightness', 1, 1.12]] },
  { id: 'dim', name: 'Dim', rest: true, moves: [['Opacity', 1, 0.75]] },
  { id: 'pulse', name: 'Pulse', rest: true, moves: [['Scale', 1, 1.04]] }
];

/** The eases an effect may use; the curve and the spring are for custom tracks. */
export const EFFECT_EASES: readonly string[] = ['Standard', 'Emphasized', 'Linear'];

/** Whether a trigger plays from rest (hover, press, a loop) rather than bringing something in. */
export function restsAtStart(trigger: string): boolean {
  return trigger === 'OnHover' || trigger === 'OnPress' || trigger === 'Continuous';
}

export function effectTracks(id: string, durationMs: number, delayMs: number, ease = 'Standard'): MotionTrack[] {
  const e = EFFECTS.find(x => x.id === id) ?? EFFECTS[0];
  return e.moves.map(([property, from, to]) => ({
    property, durationMs, delayMs,
    keyframes: [{ at: 0, value: from, easing: { kind: ease, bezier: null, spring: null } }, { at: 1, value: to, easing: null }]
  }));
}

/** The effect these tracks are, with its timing and ease; null for anything an effect would not have written. */
export function effectOf(m: MotionSpec): { id: string; durationMs: number; delayMs: number; ease: string } | null {
  const t = m.tracks ?? [];
  if (!t.length) return null;
  const { durationMs, delayMs } = t[0];
  const ease = t[0].keyframes[0]?.easing?.kind ?? 'Standard';
  if (!EFFECT_EASES.includes(ease)) return null;
  const e = EFFECTS.find(x => x.moves.length === t.length && x.moves.every(([p, from, to], i) => {
    const k = t[i];
    return k.property === p && k.durationMs === durationMs && k.delayMs === delayMs && k.keyframes.length === 2
      && k.keyframes[0].value === from && k.keyframes[1].value === to
      && (k.keyframes[0].easing?.kind ?? 'Standard') === ease && !k.keyframes[1].easing;
  }));
  return e ? { id: e.id, durationMs, delayMs, ease } : null;
}

/**
 * The reduced-motion version written for the owner: a fade on the same trigger, timing, stagger
 * and scroll range. An entrance fades in from nothing; a hover, a press or a loop only dims a
 * little, because those rest at the start of their timeline and a fade from 0 would leave the
 * item invisible until touched.
 */
export function autoFallback(m: MotionSpec): MotionSpec | null {
  if (isReducedSafe(m)) return null;
  const durationMs = Math.min(LIMIT.durationMs.max, Math.max(LIMIT.durationMs.min, ...(m.tracks ?? []).map(t => t.durationMs)));
  const resting = restsAtStart(m.trigger);
  const [from, to] = resting ? [1, 0.85] : [0, 1];
  return {
    trigger: m.trigger,
    tracks: [{ property: 'Opacity', durationMs, delayMs: 0, keyframes: [{ at: 0, value: from, easing: null }, { at: 1, value: to, easing: null }] }],
    stagger: m.stagger ?? null,
    scroll: m.scroll ?? null,
    reducedMotionFallback: null
  };
}

export function sameJson(a: unknown, b: unknown): boolean {
  return JSON.stringify(a ?? null) === JSON.stringify(b ?? null);
}

// --- which parts reach the page -------------------------------------------------------------

export type SectionPart = 'layout' | 'motion' | 'style' | 'card';

/**
 * Why a part of a section's design does nothing for a kind, or null when it takes effect. The
 * public site lays out a section's `spec-items` and draws a card on each of them - the work
 * grid's cards, and the rows of every other list (experience, education, certificates, awards,
 * testimonials, languages, skills, contact). About is one piece of prose with no list, so it has
 * nothing to arrange and nothing to frame. Motion and style apply to every section.
 */
export function partAbsence(kind: string, part: SectionPart): string | null {
  if (part === 'layout' && kind === 'About') return 'About is one piece of prose, not a list of items, so there is nothing for a layout to arrange.';
  if (part === 'card' && kind === 'About') return 'About is one piece of prose, not a list of items, so there are no cards to draw.';
  return null;
}
