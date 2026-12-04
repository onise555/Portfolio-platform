import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';

export interface Palette {
  background: string;
  surface: string;
  text: string;
  mutedText: string;
  accent: string;
  border: string;
}

export interface ThemeFont {
  name: string;
  /** Sans, Serif or Mono: the generic family the stack ends on. */
  fallback: string;
}

export interface ThemeTokens {
  light: Palette;
  dark: Palette | null;
  typeScale: number[];
  spacing: number[];
  radius: number[];
  motion: { smallMs: number; mediumMs: number; largeMs: number; easing?: string | null; intensity?: string | null };
  heading?: ThemeFont | null;
  body?: ThemeFont | null;
  /** Light, Dark or System: the palette a reader sees before choosing one (ThemeModeStore). */
  defaultScheme?: string | null;
  /** Ink or Accent: what fills the primary button. */
  primaryFill?: string | null;
}

/** The id of the element the inlined theme lives in, so a second write replaces the first. */
const STYLE_ID = 'folio-theme';

/**
 * Writes a PresentationProfile into CSS custom properties.
 *
 * This is the payoff for keeping a theme as data: nothing is rebuilt, no class names change, and
 * the admin preview re-themes live because it renders the same components against the same
 * variables. The palette already clears WCAG AA — the domain refused to save it otherwise — so
 * there is no contrast check to repeat here.
 *
 * Two ways in. `inline` writes a `<style>` element into the head, light palette on `:root` and
 * the dark one under `[data-theme="dark"]` on the root - which is what the server render needs, because the
 * server cannot know the reader's preference and the first paint must already be in the theme.
 * `apply` writes the properties onto the root element for one chosen palette, which is what a live
 * preview wants.
 */
@Injectable({ providedIn: 'root' })
export class ThemeApplier {
  private readonly document = inject(DOCUMENT);

  /** The theme as a stylesheet in the head. Runs on the server; the browser receives it in the HTML. */
  inline(tokens: ThemeTokens): void {
    const head = this.document.head;
    if (!head) return;
    let style = this.document.getElementById(STYLE_ID) as HTMLStyleElement | null;
    if (!style) {
      style = this.document.createElement('style');
      style.id = STYLE_ID;
      head.appendChild(style);
    }
    style.textContent = themeCss(tokens);
    loadWebFonts(this.document, [tokens.heading?.name, tokens.body?.name], FONTS_ID);
  }

  apply(tokens: ThemeTokens): void {
    const root = this.document.documentElement;
    const prefersDark = this.document.documentElement.getAttribute('data-theme') === 'dark';
    const palette = prefersDark && tokens.dark ? tokens.dark : tokens.light;
    for (const [name, value] of Object.entries({ ...paletteVars(palette), ...scaleVars(tokens) }))
      root.style.setProperty(name, value);
  }
}

/** The whole theme as CSS: the scales and the light palette, the dark palette by preference. */
export function themeCss(tokens: ThemeTokens): string {
  const block = (vars: Record<string, string>) =>
    Object.entries(vars).map(([k, v]) => `${k}:${v};`).join('');
  // A theme whose day is itself dark (a studio that is night only) says so, so a field, a
  // scrollbar and a date picker are drawn for the night too, not white on the owner's black.
  const scheme = isDark(tokens.light.background) ? 'color-scheme:dark;' : '';
  let css = `:root{${scheme}${block({ ...paletteVars(tokens.light), ...scaleVars(tokens) })}}`;
  if (tokens.dark) css += `:root[data-theme='dark']{${block(paletteVars(tokens.dark))}}`;
  // A dark band (tokens.css: .folio-band-dark) is the theme's night wherever it stands, light page or not.
  if (tokens.dark) css += `.folio-band-dark,[data-band='dark']{${block(paletteVars(tokens.dark))}}`;
  // The primary button in the accent: its two properties (styles.css), set on the button so each
  // resolves against the palette it stands in - a dark band's accent inside a dark band. The label
  // is the ink derivedVars chose for the accent; the domain refused an accent it does not read on.
  if (tokens.primaryFill === 'Accent') css += ':root .folio-button--primary{--primary-fill:var(--folio-accent);--primary-ink:var(--folio-on-accent);}';
  // The stylesheet's own reduced-motion rule comes earlier in the cascade than this element, so
  // the theme's durations would win over it. Said again here, after them; the press and the reveal
  // (tokens.css) are derived from the small and the medium, so they follow.
  css += '@media (prefers-reduced-motion: reduce){:root{--folio-duration-small:1ms;--folio-duration-medium:1ms;--folio-duration-large:1ms;}}';
  return css;
}

/** A palette's six colours and every colour the stylesheet derives from them, as custom properties. */
export function paletteVars(p: Palette): Record<string, string> {
  return {
    '--folio-bg': safe(p.background),
    '--folio-surface': safe(p.surface),
    '--folio-text': safe(p.text),
    '--folio-text-muted': safe(p.mutedText),
    '--folio-accent': safe(p.accent),
    '--folio-border': safe(p.border),
    ...derivedVars(p)
  };
}

/**
 * The colours tokens.css spells out beside the six a theme stores: the title ink, the faint ink,
 * the grounds a step either side of the page, the edges, the solid and soft accent, focus, and
 * the ink on a filled accent.
 *
 * A theme wrote only the six, so everything else stayed the built-in cool ink and cobalt: a
 * heading in #0B0C0F, the focus ring and the range control cobalt, and the label on an accent
 * button white whatever the accent - on a lime accent, white on lime at 1.3:1. Each is now
 * worked out from the palette: the title a third of the way from the text to black or white,
 * the grounds and edges mixed from the page and the text, a control's edge the first mix that
 * reaches 3:1 on the page (WCAG 1.4.11), and the ink on the accent whichever of near-black and
 * white reads better on it. The faint ink is the muted one: the domain holds that to 3:1 and
 * nothing lighter is promised. A colour that is not #RRGGBB leaves the built-in values alone.
 */
export function derivedVars(p: Palette): Record<string, string> {
  const bg = rgb(p.background), text = rgb(p.text), muted = rgb(p.mutedText), accent = rgb(p.accent), border = rgb(p.border);
  if (!bg || !text || !muted || !accent || !border) return {};
  const night = luminance(bg) < 0.18;
  const black: Rgb = [0, 0, 0], white: Rgb = [255, 255, 255], ink: Rgb = [11, 12, 16];
  let control = mix(bg, text, 0.9);
  for (let t = 0.3; t <= 0.9; t += 0.02) {
    const c = mix(bg, text, t);
    if (contrast(c, bg) >= 3) { control = c; break; }
  }
  return {
    '--folio-text-title': hex(mix(text, night ? white : black, 0.35)),
    '--folio-text-faint': hex(muted),
    '--folio-ground': hex(mix(bg, text, night ? 0.03 : 0.035)),
    '--folio-raised': hex(mix(bg, text, night ? 0.08 : 0.06)),
    '--folio-sunk': hex(night ? mix(bg, black, 0.45) : mix(bg, text, 0.1)),
    '--folio-edge': hex(mix(border, text, 0.18)),
    '--folio-control': hex(control),
    '--folio-accent-solid': hex(accent),
    '--folio-accent-soft': hex(mix(bg, accent, 0.14)),
    '--folio-accent-2': hex(muted),
    '--folio-horizon': hex(accent),
    '--folio-focus': hex(accent),
    '--folio-on-accent': contrast(accent, ink) >= contrast(accent, white) ? hex(ink) : hex(white)
  };
}

type Rgb = [number, number, number];

function rgb(colour: string): Rgb | null {
  const m = /^#([0-9a-fA-F]{6})$/.exec(colour.trim());
  if (!m) return null;
  const v = parseInt(m[1], 16);
  return [(v >> 16) & 0xff, (v >> 8) & 0xff, v & 0xff];
}

function hex(c: Rgb): string {
  return '#' + c.map(v => Math.round(Math.min(255, Math.max(0, v))).toString(16).padStart(2, '0')).join('').toUpperCase();
}

/** `t` of the way from `a` to `b`. */
function mix(a: Rgb, b: Rgb, t: number): Rgb {
  return [0, 1, 2].map(i => a[i] + (b[i] - a[i]) * t) as Rgb;
}

/** WCAG relative luminance, the same arithmetic as the domain's Color.ContrastRatio. */
function luminance(c: Rgb): number {
  const lin = (v: number) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4); };
  return 0.2126 * lin(c[0]) + 0.7152 * lin(c[1]) + 0.0722 * lin(c[2]);
}

function contrast(a: Rgb, b: Rgb): number {
  const l1 = luminance(a), l2 = luminance(b);
  return (Math.max(l1, l2) + 0.05) / (Math.min(l1, l2) + 0.05);
}

function isDark(colour: string): boolean {
  const c = rgb(colour);
  return !!c && luminance(c) < 0.18;
}

/** The id of the link the owner's web fonts arrive by. */
const FONTS_ID = 'folio-theme-fonts';

/**
 * Typefaces a theme may name that the site fetches from Google Fonts, each in 400 to 700. Only
 * these: a name outside the list builds no address, so a theme can never point the page at a
 * stylesheet of its own choosing. Every one has the four weights asked for - a family without
 * one would make Google refuse the whole request. None has Georgian; the stack goes on to Noto
 * Sans Georgian for it, as with Geist.
 */
export const WEB_FONTS: readonly { name: string; fallback: 'Sans' | 'Serif' | 'Mono' }[] = [
  { name: 'Inter', fallback: 'Sans' },
  { name: 'Space Grotesk', fallback: 'Sans' },
  { name: 'Manrope', fallback: 'Sans' },
  { name: 'DM Sans', fallback: 'Sans' },
  { name: 'IBM Plex Sans', fallback: 'Sans' },
  { name: 'Fraunces', fallback: 'Serif' },
  { name: 'Playfair Display', fallback: 'Serif' },
  { name: 'JetBrains Mono', fallback: 'Mono' }
];

/** The Google Fonts address for the listed families among `names`, or null when none is listed. */
export function webFontsHref(names: readonly (string | null | undefined)[]): string | null {
  const families = [...new Set(names.map(n => n?.trim()).filter((n): n is string => !!n && WEB_FONTS.some(f => f.name === n)))];
  if (!families.length) return null;
  return 'https://fonts.googleapis.com/css2?' +
    families.map(f => `family=${f.replace(/ /g, '+')}:wght@400;500;600;700`).join('&') + '&display=swap';
}

/** One stylesheet link in the head for the listed families among `names`, replaced or removed as they change. */
export function loadWebFonts(document: Document, names: readonly (string | null | undefined)[], id: string): void {
  const href = webFontsHref(names);
  let link = document.getElementById(id) as HTMLLinkElement | null;
  if (!href) { link?.remove(); return; }
  if (!link) {
    link = document.createElement('link');
    link.id = id;
    link.rel = 'stylesheet';
    document.head?.appendChild(link);
  }
  if (link.getAttribute('href') !== href) link.setAttribute('href', href);
}

function scaleVars(tokens: ThemeTokens): Record<string, string> {
  const vars: Record<string, string> = {};
  // Sizes arrive as pixels and are written back as rem, so the reader's own browser font size
  // still applies — a pixel value would silently break that.
  tokens.typeScale.forEach((px, i) => (vars[`--folio-step-${i}`] = `${px / 16}rem`));
  tokens.spacing.forEach((px, i) => (vars[`--folio-space-${i + 1}`] = `${px / 16}rem`));
  tokens.radius.forEach((px, i) => (vars[`--folio-radius-${i}`] = `${px}px`));
  // The intensity scales every duration at once, so "Expressive" is the same choreography played
  // slower and "Minimal" the same played quicker; the factor is also written out for any
  // animation that wants to scale a distance or a delay by it. A press and a page's arrival are
  // derived from these two in tokens.css (--folio-duration-press, --folio-duration-reveal).
  const scale = motionScale(tokens.motion.intensity);
  vars['--folio-duration-small'] = `${Math.round(tokens.motion.smallMs * scale)}ms`;
  vars['--folio-duration-medium'] = `${Math.round(tokens.motion.mediumMs * scale)}ms`;
  vars['--folio-duration-large'] = `${Math.round(tokens.motion.largeMs * scale)}ms`;
  vars['--folio-motion-scale'] = String(scale);
  const ease = easing(tokens.motion.easing);
  if (ease) vars['--folio-ease'] = ease;
  if (tokens.heading?.name?.trim()) vars['--folio-font-display'] = stack(tokens.heading);
  if (tokens.body?.name?.trim()) vars['--folio-font-text'] = stack(tokens.body);
  return vars;
}

/**
 * A font as a stack that still sets Georgian: the owner's family first, then the Georgian face
 * the site ships, then the generic family the theme names.
 */
function stack(f: ThemeFont): string {
  const generic = f.fallback === 'Serif' ? 'serif' : f.fallback === 'Mono' ? 'monospace' : 'sans-serif';
  return `"${f.name.trim().replace(/["\\;{}<>]/g, '')}", "Noto Sans Georgian", ${generic}`;
}

/**
 * The domain's motion intensity as a factor on every duration: Minimal plays the theme's motion
 * at three quarters of its length, Standard as written, Expressive a quarter longer. An unknown
 * or missing intensity is Standard.
 */
export function motionScale(intensity: string | null | undefined): number {
  switch ((intensity ?? '').toLowerCase()) {
    case 'minimal': return 0.75;
    case 'expressive': return 1.25;
    default: return 1;
  }
}

/** The domain's easing kinds as curves; a custom curve or a spring is left to the stylesheet. */
function easing(name: string | null | undefined): string | null {
  switch ((name ?? '').toLowerCase()) {
    case 'linear': return 'linear';
    case 'standard': return 'cubic-bezier(0.2, 0, 0, 1)';
    case 'emphasized': return 'cubic-bezier(0.3, 0, 0, 1)';
    default: return null;
  }
}

/** A colour that cannot close the declaration it sits in. The domain stores #RRGGBB; this is a second fence. */
function safe(colour: string): string {
  return /^#[0-9a-fA-F]{3,8}$/.test(colour.trim()) ? colour.trim() : 'inherit';
}
