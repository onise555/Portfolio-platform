import { WEB_FONTS, derivedVars, motionScale } from 'design';
import { STUDIO_LIMITS, ThemeFont, ThemePalette, ThemePayload } from './studio-api';

/**
 * The arithmetic behind the theme editor: the contrast the domain checks, the scale rules it
 * enforces, the CSS custom properties a preview is drawn with, the typefaces a theme may name,
 * and where a new theme starts.
 *
 * The checks here repeat the domain's so the editor can say what will be refused before it is
 * sent; the API stays the authority, and its refusal is what the screen shows when they differ.
 * The property names are the ones ThemeApplier writes on the live site, so the preview is the
 * site's own vocabulary rather than a second one.
 */

export const PALETTE_KEYS = ['background', 'surface', 'text', 'mutedText', 'accent', 'border'] as const;
export type PaletteKey = (typeof PALETTE_KEYS)[number];
export const PALETTE_LABELS: Record<PaletteKey, string> = {
  background: 'Background', surface: 'Surface', text: 'Text', mutedText: 'Muted text', accent: 'Accent', border: 'Border'
};

const HEX = /^#?[0-9a-fA-F]{6}$/;

export function isHex(value: string): boolean { return HEX.test(value.trim()); }

/** `#RRGGBB`, upper case, as the API writes it back. */
export function normalHex(value: string): string {
  const s = value.trim().replace(/^#/, '');
  return `#${s.toUpperCase()}`;
}

function luminance(hex: string): number {
  const v = parseInt(hex.replace('#', ''), 16);
  const lin = (c: number) => { const s = c / 255; return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4); };
  return 0.2126 * lin((v >> 16) & 0xff) + 0.7152 * lin((v >> 8) & 0xff) + 0.0722 * lin(v & 0xff);
}

export function contrast(a: string, b: string): number | null {
  if (!isHex(a) || !isHex(b)) return null;
  const l1 = luminance(a), l2 = luminance(b);
  return (Math.max(l1, l2) + 0.05) / (Math.min(l1, l2) + 0.05);
}

/**
 * The contrast of a label on a filled accent: the better of the site's near-black and white, which
 * is the one derivedVars writes there (PresentationProfile's theme.button_contrast holds it to 4.5:1).
 */
export function accentLabelContrast(p: ThemePalette): number | null {
  const ink = contrast(p.accent, '#0B0C10'), white = contrast(p.accent, '#FFFFFF');
  return ink === null || white === null ? null : Math.max(ink, white);
}

/** The four pairs ThemePalette.Create checks, in its order, with its codes and thresholds. */
export interface ContrastCheck { code: string; label: string; ratio: number | null; min: number; ok: boolean }
export function contrastChecks(p: ThemePalette): ContrastCheck[] {
  const pairs: [string, string, string, string, number][] = [
    ['palette.text_contrast', 'Text on background', p.text, p.background, 4.5],
    ['palette.surface_contrast', 'Text on surface', p.text, p.surface, 4.5],
    ['palette.muted_contrast', 'Muted text on background', p.mutedText, p.background, 3],
    ['palette.accent_contrast', 'Accent on background', p.accent, p.background, 3]
  ];
  return pairs.map(([code, label, a, b, min]) => {
    const ratio = contrast(a, b);
    return { code, label, ratio, min, ok: ratio !== null && ratio >= min };
  });
}

/** A scale's limits as the domain sets them: how many steps, and the range of each. */
export interface ScaleRule { min: number; max: number; lo: number; hi: number }

/** The first rule a scale breaks, worded for the owner, or null. */
export function scaleProblem(values: readonly number[], rule: ScaleRule, what: string): string | null {
  if (values.some(v => !Number.isInteger(v))) return `${what}: whole numbers of pixels only.`;
  if (values.length < rule.min || values.length > rule.max) return `${what} needs ${rule.min} to ${rule.max} steps.`;
  if (values.some(v => v < rule.lo || v > rule.hi)) return `${what}: each step is ${rule.lo} to ${rule.hi} px.`;
  for (let i = 1; i < values.length; i++) if (values[i] <= values[i - 1]) return `${what}: each step must be larger than the one before.`;
  return null;
}

/** The custom properties a preview element is drawn with: ThemeApplier's names, units and motion scale. */
export function previewVars(t: ThemePayload, dark: boolean): Record<string, string> {
  const p = dark && t.dark ? t.dark : t.light;
  const scale = motionScale(t.motion.intensity);
  const derived = derivedVars(p);
  const vars: Record<string, string> = {
    '--folio-bg': p.background, '--folio-surface': p.surface, '--folio-text': p.text,
    '--folio-text-muted': p.mutedText, '--folio-accent': p.accent, '--folio-border': p.border,
    // The title ink, the grounds, the edges and the ink on the accent, worked out as the site does.
    ...derived,
    // The primary button as the site fills it (styles.css: --primary-fill, --primary-ink).
    '--primary-fill': t.primaryFill === 'Accent' ? p.accent : (derived['--folio-text-title'] ?? p.text),
    '--primary-ink': t.primaryFill === 'Accent' ? (derived['--folio-on-accent'] ?? p.background) : p.background,
    '--folio-font-display': fontStack(t.heading), '--folio-font-text': fontStack(t.body),
    '--folio-duration-small': `${Math.round(t.motion.smallMs * scale)}ms`,
    '--folio-duration-medium': `${Math.round(t.motion.mediumMs * scale)}ms`,
    '--folio-duration-large': `${Math.round(t.motion.largeMs * scale)}ms`,
    '--folio-ease': EASING_CURVES[t.motion.easing] ?? EASING_CURVES['Standard']
  };
  t.typeScale.forEach((px, i) => (vars[`--folio-step-${i}`] = `${px / 16}rem`));
  t.spacing.forEach((px, i) => (vars[`--folio-space-${i + 1}`] = `${px / 16}rem`));
  t.radius.forEach((px, i) => (vars[`--folio-radius-${i}`] = `${px}px`));
  return vars;
}

/** The curves ThemeApplier writes for each easing the editor offers. */
const EASING_CURVES: Record<string, string> = {
  Linear: 'linear', Standard: 'cubic-bezier(0.2, 0, 0, 1)', Emphasized: 'cubic-bezier(0.3, 0, 0, 1)'
};

/** The family first, the Georgian face the site ships second, then the generic family - ThemeApplier's stack. */
export function fontStack(f: ThemeFont): string {
  const generic = f.fallback === 'Serif' ? 'serif' : f.fallback === 'Mono' ? 'monospace' : 'sans-serif';
  const name = f.name.trim().replace(/"/g, '');
  return name ? `"${name}", "Noto Sans Georgian", ${generic}` : generic;
}

/** A typeface a theme may name: the family, the generic family it falls back to, and where it comes from. */
export interface FontChoice { name: string; fallback: 'Sans' | 'Serif' | 'Mono'; shipped: boolean }

/**
 * The typefaces a theme can name and be sure of. The first three are the ones the site ships
 * (index.html and typography.css: Geist, Noto Sans Georgian, Geist Mono); the web fonts after
 * them the site fetches from Google Fonts when a theme names one (design: WEB_FONTS); the rest
 * are installed on nearly every computer and phone, so they need no download. A family outside
 * this list would silently fall back to its generic family for most readers, which is why the
 * editor offers a list rather than a text field.
 */
export const FONT_CHOICES: readonly FontChoice[] = [
  { name: 'Geist', fallback: 'Sans', shipped: true },
  { name: 'Noto Sans Georgian', fallback: 'Sans', shipped: true },
  { name: 'Geist Mono', fallback: 'Mono', shipped: true },
  // Fetched from Google Fonts by the site when a theme names one (design: WEB_FONTS).
  ...WEB_FONTS.map(f => ({ ...f, shipped: true })),
  { name: 'Arial', fallback: 'Sans', shipped: false },
  { name: 'Helvetica', fallback: 'Sans', shipped: false },
  { name: 'Verdana', fallback: 'Sans', shipped: false },
  { name: 'Georgia', fallback: 'Serif', shipped: false },
  { name: 'Times New Roman', fallback: 'Serif', shipped: false },
  { name: 'Courier New', fallback: 'Mono', shipped: false }
];

/**
 * The built-in default as a theme: the values tokens.css and typography.css declare on `:root`,
 * written out here because the API has no route that answers the default as a theme. Read from
 * constants rather than the document, so a new theme always starts from the light default -
 * never from the dark palette the owner's system happens to show, nor from a theme applied now.
 * The fluid type steps are taken at their largest size.
 */
const BUILT_IN: ThemePayload = {
  light: { background: '#FFFFFF', surface: '#FFFFFF', text: '#23252B', mutedText: '#575C68', accent: '#1D4ED8', border: '#E2E4E9' },
  dark: null,
  heading: { name: 'Geist', fallback: 'Sans' },
  body: { name: 'Geist', fallback: 'Sans' },
  typeScale: [17, 20, 25, 32, 40, 52],
  spacing: [4, 8, 16, 24, 40, 64, 104],
  radius: [0, 4, 10],
  motion: { smallMs: 150, mediumMs: 300, largeMs: 500, easing: 'Standard', intensity: 'Standard' },
  defaultScheme: 'Light',
  primaryFill: 'Ink'
};

/** The built-in dark palette, as tokens.css declares it, for a theme that adds one. */
export const BUILT_IN_DARK: ThemePalette = {
  background: '#0B0C10', surface: '#15171E', text: '#D2D5DC', mutedText: '#A0A5B1', accent: '#8AB0FF', border: '#272A33'
};

/** Where a new theme starts: a copy of the built-in default. */
export function builtInDefault(): ThemePayload { return clonePayload(BUILT_IN); }

export function clonePayload(t: ThemePayload): ThemePayload {
  return {
    light: { ...t.light }, dark: t.dark ? { ...t.dark } : null,
    heading: { ...t.heading }, body: { ...t.body },
    typeScale: [...t.typeScale], spacing: [...t.spacing], radius: [...t.radius],
    motion: { ...t.motion },
    // A theme saved before these existed opens light with the ink button, as the API reads it.
    defaultScheme: t.defaultScheme ?? 'Light',
    primaryFill: t.primaryFill ?? 'Ink'
  };
}

/** Every problem the editor can see before sending, worded for the owner. */
export function payloadProblems(name: string, t: ThemePayload): string[] {
  const out: string[] = [];
  if (!name.trim() || name.trim().length > STUDIO_LIMITS.themeName) out.push(`The theme needs a name (at most ${STUDIO_LIMITS.themeName} characters).`);
  const palettes: [string, ThemePalette | null | undefined][] = [['Light', t.light], ['Dark', t.dark]];
  for (const [label, p] of palettes) {
    if (!p) continue;
    if (PALETTE_KEYS.some(k => !isHex(p[k]))) { out.push(`${label} palette: every colour must be a # followed by six hex digits.`); continue; }
    for (const c of contrastChecks(p)) if (!c.ok) out.push(`${label} palette: ${c.label.toLowerCase()} must reach ${c.min}:1.`);
  }
  if (t.defaultScheme && t.defaultScheme !== 'Light' && !t.dark)
    out.push('A theme that opens dark, or follows the reader\'s device, needs colours for dark mode: add them first.');
  if (t.primaryFill === 'Accent') {
    for (const [label, p] of palettes) {
      if (!p) continue;
      const ratio = accentLabelContrast(p);
      if (ratio !== null && ratio < 4.5)
        out.push(`${label} palette: no label reads on this accent at 4.5:1 (${ratio.toFixed(2)}:1). Choose a lighter or darker accent, or fill the button with ink.`);
    }
  }
  for (const [label, f] of [['Heading', t.heading], ['Body', t.body]] as const) {
    if (!f.name.trim() || f.name.trim().length > STUDIO_LIMITS.fontName) out.push(`Choose a ${label.toLowerCase()} typeface.`);
  }
  const d = STUDIO_LIMITS.durationMs;
  const m = t.motion;
  if ([m.smallMs, m.mediumMs, m.largeMs].some(v => !Number.isInteger(v) || v < d.lo || v > d.hi)) out.push(`Durations must be between ${d.lo} and ${d.hi} ms.`);
  else if (!(m.smallMs < m.mediumMs && m.mediumMs < m.largeMs)) out.push('Durations must rise: short, then medium, then long.');
  for (const [values, rule, what] of [
    [t.typeScale, STUDIO_LIMITS.typeScale, 'Type sizes'], [t.spacing, STUDIO_LIMITS.spacing, 'Spacing'], [t.radius, STUDIO_LIMITS.radius, 'Corner radius']
  ] as const) {
    const p = scaleProblem(values, rule, what);
    if (p) out.push(p);
  }
  return out;
}
