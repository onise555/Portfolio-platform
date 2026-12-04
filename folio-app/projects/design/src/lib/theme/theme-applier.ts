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
  let css = `:root{${block({ ...paletteVars(tokens.light), ...scaleVars(tokens) })}}`;
  if (tokens.dark) css += `:root[data-theme='dark']{${block(paletteVars(tokens.dark))}}`;
  // A dark band (tokens.css: .folio-band-dark) is the theme's night wherever it stands, light page or not.
  if (tokens.dark) css += `.folio-band-dark,[data-band='dark']{${block(paletteVars(tokens.dark))}}`;
  // The stylesheet's own reduced-motion rule comes earlier in the cascade than this element, so
  // the theme's durations would win over it. Said again here, after them; the press and the reveal
  // (tokens.css) are derived from the small and the medium, so they follow.
  css += '@media (prefers-reduced-motion: reduce){:root{--folio-duration-small:1ms;--folio-duration-medium:1ms;--folio-duration-large:1ms;}}';
  return css;
}

function paletteVars(p: Palette): Record<string, string> {
  return {
    '--folio-bg': safe(p.background),
    '--folio-surface': safe(p.surface),
    '--folio-text': safe(p.text),
    '--folio-text-muted': safe(p.mutedText),
    '--folio-accent': safe(p.accent),
    '--folio-border': safe(p.border)
  };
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
