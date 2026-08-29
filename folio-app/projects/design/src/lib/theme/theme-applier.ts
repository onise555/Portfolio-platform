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

export interface ThemeTokens {
  light: Palette;
  dark: Palette | null;
  typeScale: number[];
  spacing: number[];
  radius: number[];
  motion: { smallMs: number; mediumMs: number; largeMs: number };
}

/**
 * Writes a PresentationProfile into CSS custom properties.
 *
 * This is the payoff for keeping a theme as data: nothing is rebuilt, no class names change, and
 * the admin preview re-themes live because it renders the same components against the same
 * variables. The palette already clears WCAG AA — the domain refused to save it otherwise — so
 * there is no contrast check to repeat here.
 */
@Injectable({ providedIn: 'root' })
export class ThemeApplier {
  private readonly document = inject(DOCUMENT);

  apply(tokens: ThemeTokens): void {
    const root = this.document.documentElement;
    const prefersDark = this.document.defaultView?.matchMedia('(prefers-color-scheme: dark)').matches;
    const palette = prefersDark && tokens.dark ? tokens.dark : tokens.light;

    root.style.setProperty('--folio-bg', palette.background);
    root.style.setProperty('--folio-surface', palette.surface);
    root.style.setProperty('--folio-text', palette.text);
    root.style.setProperty('--folio-text-muted', palette.mutedText);
    root.style.setProperty('--folio-accent', palette.accent);
    root.style.setProperty('--folio-border', palette.border);

    // Sizes arrive as pixels and are written back as rem, so the reader's own browser font size
    // still applies — a pixel value would silently break that.
    tokens.typeScale.forEach((px, i) => root.style.setProperty(`--folio-step-${i}`, `${px / 16}rem`));
    tokens.spacing.forEach((px, i) => root.style.setProperty(`--folio-space-${i + 1}`, `${px / 16}rem`));
    tokens.radius.forEach((px, i) => root.style.setProperty(`--folio-radius-${i}`, `${px}px`));

    root.style.setProperty('--folio-duration-small', `${tokens.motion.smallMs}ms`);
    root.style.setProperty('--folio-duration-medium', `${tokens.motion.mediumMs}ms`);
    root.style.setProperty('--folio-duration-large', `${tokens.motion.largeMs}ms`);
  }
}
