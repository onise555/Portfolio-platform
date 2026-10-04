import { STUDIO_LIMITS, ThemeFont, ThemePalette, ThemePayload } from './studio-api';

/**
 * The arithmetic behind the theme editor: the contrast the domain checks, the scale rules it
 * enforces, the CSS custom properties a preview is drawn with, and where a new theme starts.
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

/** "14, 16, 20" to numbers; anything that is not a whole number makes the list invalid. */
export function parseScale(text: string): number[] | null {
  const parts = text.split(/[\s,]+/).filter(Boolean);
  if (!parts.length || parts.some(p => !/^\d+$/.test(p))) return null;
  return parts.map(Number);
}
export function formatScale(values: readonly number[]): string { return values.join(', '); }

/** The first rule a scale breaks, worded as the domain words it, or null. */
export function scaleProblem(values: number[] | null, rule: { min: number; max: number; lo: number; hi: number }, what: string): string | null {
  if (!values) return `${what}: whole numbers of pixels, separated by commas.`;
  if (values.length < rule.min || values.length > rule.max) return `${what} needs ${rule.min}..${rule.max} steps.`;
  if (values.some(v => v < rule.lo || v > rule.hi)) return `${what} steps must be ${rule.lo}..${rule.hi} px.`;
  for (let i = 1; i < values.length; i++) if (values[i] <= values[i - 1]) return `${what} steps must strictly increase.`;
  return null;
}

/** The custom properties a preview element is drawn with: ThemeApplier's names and units. */
export function previewVars(t: ThemePayload, dark: boolean): Record<string, string> {
  const p = dark && t.dark ? t.dark : t.light;
  const vars: Record<string, string> = {
    '--folio-bg': p.background, '--folio-surface': p.surface, '--folio-text': p.text,
    '--folio-text-muted': p.mutedText, '--folio-accent': p.accent, '--folio-border': p.border,
    '--folio-font-display': fontStack(t.heading), '--folio-font-text': fontStack(t.body),
    '--folio-duration-small': `${t.motion.smallMs}ms`, '--folio-duration-medium': `${t.motion.mediumMs}ms`,
    '--folio-duration-large': `${t.motion.largeMs}ms`
  };
  t.typeScale.forEach((px, i) => (vars[`--folio-step-${i}`] = `${px / 16}rem`));
  t.spacing.forEach((px, i) => (vars[`--folio-space-${i + 1}`] = `${px / 16}rem`));
  t.radius.forEach((px, i) => (vars[`--folio-radius-${i}`] = `${px}px`));
  return vars;
}

export function fontStack(f: ThemeFont): string {
  const generic = f.fallback === 'Serif' ? 'serif' : f.fallback === 'Mono' ? 'monospace' : 'sans-serif';
  const name = f.name.trim();
  return name ? `"${name.replace(/"/g, '')}", ${generic}` : generic;
}

export function clonePayload(t: ThemePayload): ThemePayload {
  return {
    light: { ...t.light }, dark: t.dark ? { ...t.dark } : null,
    heading: { ...t.heading }, body: { ...t.body },
    typeScale: [...t.typeScale], spacing: [...t.spacing], radius: [...t.radius],
    motion: { ...t.motion }
  };
}

/**
 * Where a new theme starts: the built-in default the site is drawn with right now, read from
 * the document's own custom properties. The API has no route that answers the default as a
 * theme, so this is the nearest honest source - the values the visitor sees when no theme is
 * applied. Whatever cannot be read is left empty for the owner to fill, and the domain says so.
 */
export function starterFromDocument(): ThemePayload {
  const style = typeof document !== 'undefined' ? getComputedStyle(document.documentElement) : null;
  const read = (name: string) => style?.getPropertyValue(name).trim() ?? '';
  const color = (name: string) => { const v = read(name); return isHex(v) ? normalHex(v) : ''; };
  const px = (value: string): number | null => {
    const last = value.startsWith('clamp(') ? value.slice(6, -1).split(',').pop()?.trim() ?? '' : value;
    const m = /^(-?[\d.]+)(rem|px)?$/.exec(last);
    if (!m) return value === '0' ? 0 : null;
    return Math.round(Number(m[1]) * (m[2] === 'rem' ? 16 : 1));
  };
  const series = (prefix: string, from: number) => {
    const out: number[] = [];
    for (let i = from; i < from + 12; i++) {
      const v = px(read(`${prefix}${i}`));
      if (v === null) break;
      out.push(v);
    }
    return out;
  };
  const font = (name: string): ThemeFont => {
    const stack = read(name);
    const first = stack.split(',')[0]?.trim().replace(/^["']|["']$/g, '') ?? '';
    const fallback = /monospace/.test(stack) ? 'Mono' : /(^|,)\s*serif/.test(stack) ? 'Serif' : 'Sans';
    return { name: /^(serif|sans-serif|monospace|system-ui)$/.test(first) ? '' : first, fallback };
  };
  const ms = (name: string) => { const m = /^([\d.]+)ms$/.exec(read(name)); return m ? Math.round(Number(m[1])) : 0; };

  return {
    light: {
      background: color('--folio-bg'), surface: color('--folio-surface'), text: color('--folio-text'),
      mutedText: color('--folio-text-muted'), accent: color('--folio-accent'), border: color('--folio-border')
    },
    dark: null,
    heading: font('--folio-font-display'),
    body: font('--folio-font-text'),
    typeScale: series('--folio-step-', 0),
    spacing: series('--folio-space-', 1),
    radius: series('--folio-radius-', 0),
    motion: { smallMs: ms('--folio-duration-small'), mediumMs: ms('--folio-duration-medium'), largeMs: ms('--folio-duration-large'), easing: 'Standard', intensity: 'Standard' }
  };
}

/** Every problem the editor can see before sending, worded as the domain words it. */
export function payloadProblems(name: string, t: ThemePayload): string[] {
  const out: string[] = [];
  if (!name.trim() || name.trim().length > STUDIO_LIMITS.themeName) out.push(`Theme name is required (max ${STUDIO_LIMITS.themeName} chars).`);
  const palettes: [string, ThemePalette | null | undefined][] = [['Light', t.light], ['Dark', t.dark]];
  for (const [label, p] of palettes) {
    if (!p) continue;
    if (PALETTE_KEYS.some(k => !isHex(p[k]))) { out.push(`${label}: every colour must be a #RRGGBB hex value.`); continue; }
    for (const c of contrastChecks(p)) if (!c.ok) out.push(`${label}: ${c.label} must reach ${c.min}:1 (${c.code}).`);
  }
  for (const [label, f] of [['Heading', t.heading], ['Body', t.body]] as const) {
    if (!f.name.trim() || f.name.trim().length > STUDIO_LIMITS.fontName) out.push(`${label} font name is required (max ${STUDIO_LIMITS.fontName} chars).`);
  }
  const d = STUDIO_LIMITS.durationMs;
  const m = t.motion;
  if ([m.smallMs, m.mediumMs, m.largeMs].some(v => !Number.isInteger(v) || v < d.lo || v > d.hi)) out.push(`Durations must be between ${d.lo} and ${d.hi} ms.`);
  else if (!(m.smallMs < m.mediumMs && m.mediumMs < m.largeMs)) out.push('Durations must satisfy small < medium < large.');
  return out;
}
