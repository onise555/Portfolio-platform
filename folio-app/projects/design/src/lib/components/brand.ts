import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  siAngular, siBehance, siBlender, siCisco, siCodecademy, siCoursera, siCss, siDavinciresolve, siDocker, siDotnet,
  siEdx, siEpicgames, siFigma, siFreecodecamp, siGit, siGithub, siGodotengine, siGoogle, siHackerrank, siHtml5,
  siJavascript, siJetbrains, siKaggle, siLeetcode, siMeta, siNodedotjs, siNvidia, siPluralsight, siPostgresql,
  siPython, siRedis, siSololearn, siSqlite, siTelegram, siTypescript, siUdemy, siUnity, siUnrealengine, siUpwork,
  siX, siYoutube, type SimpleIcon
} from 'simple-icons';

/**
 * A technology's mark: the brand glyph when the set has one, the first letter on a tile when
 * it does not.
 *
 * The key comes from the API - `TechnologyDto.icon`, an owner-set name such as "dotnet" - and
 * the domain is explicit that which icon set resolves it is a presentation decision. This is
 * that decision: Simple Icons (CC0), imported one glyph at a time so only the brands this
 * portfolio names ship. A key the set does not know - "csharp" is one; the mark was withdrawn
 * from the set at the brand's request - falls back to the letter, the same tile the history
 * rows use for a company without a logo, so the list never has a hole where a brand should be.
 *
 * Each glyph in its brand colour - the set carries the hex - on the page's own surface tile,
 * in both themes. A mark that is near-black (GitHub, Unity) would vanish on the dark surface,
 * so under the dark scheme a glyph whose luminance is low is drawn in the page's ink instead;
 * the blues and purples stay theirs. The tile keeps the colours contained: a 28px square of
 * colour reads as a badge, not as a second palette on the page.
 */
@Component({
  selector: 'folio-brand',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.brand--letter]': '!glyph()',
    '[attr.title]': 'name()',
    '[style.--brand-ink]': 'ink()',
    '[style.--brand-ink-dark]': 'inkDark()'
  },
  template: `
    @if (glyph(); as g) {
      <svg viewBox="0 0 24 24" aria-hidden="true"><path [attr.d]="g.path" /></svg>
    } @else {
      <span aria-hidden="true">{{ letter() }}</span>
    }
  `,
  styles: `
    :host {
      display: inline-grid;
      place-items: center;
      inline-size: var(--brand-size, 28px);
      block-size: var(--brand-size, 28px);
      border-radius: var(--folio-radius-1);
      border: 1px solid color-mix(in oklab, var(--brand-ink, var(--folio-text-muted)) 28%, var(--folio-border));
      background: color-mix(in oklab, var(--brand-ink, var(--folio-text-muted)) 12%, var(--folio-surface));
      color: var(--brand-ink, var(--folio-text));
      flex-shrink: 0;
      overflow: hidden;
    }
    svg { inline-size: 58%; block-size: 58%; fill: currentColor; display: block; }
    @media (prefers-color-scheme: dark) {
      :host {
        color: var(--brand-ink-dark, var(--folio-text));
        border-color: color-mix(in oklab, var(--brand-ink, var(--folio-text-muted)) 32%, var(--folio-border));
        background: color-mix(in oklab, var(--brand-ink, var(--folio-text-muted)) 14%, var(--folio-surface));
      }
    }
    :host(.brand--letter) span {
      font-family: var(--folio-font-display);
      font-weight: 600;
      font-size: calc(var(--brand-size, 28px) * 0.42);
      letter-spacing: -0.02em;
      line-height: 1;
      color: var(--brand-ink, var(--folio-text-muted));
    }
    @media (prefers-color-scheme: dark) { :host(.brand--letter) span { color: var(--brand-ink-dark, var(--folio-text-muted)); } }
  `
})
export class Brand {
  /** The API's icon key, or null for a technology without one. */
  readonly icon = input<string | null>(null);
  /** The technology's name - the tooltip, and the letter when there is no glyph. */
  readonly name = input.required<string>();

  readonly glyph = computed(() => {
    const key = this.icon();
    return key ? GLYPHS[key.toLowerCase()] ?? null : null;
  });

  /** The brand's colour when the set has no glyph but the colour is known - "C#" in its purple. */
  private readonly tint = computed(() => {
    const key = this.icon();
    return key ? COLORS[key.toLowerCase()] ?? null : null;
  });

  /** A short name is its own mark - "C#" - a longer one gives its first letter. */
  readonly letter = computed(() => {
    const key = this.icon()?.toLowerCase();
    if (key && LETTERS[key]) return LETTERS[key];
    const n = this.name().trim();
    return n.length <= 3 ? n : (n[0] ?? '').toUpperCase();
  });

  /** The brand's own colour, as CSS. */
  readonly ink = computed(() => { const g = this.glyph(); return g ? '#' + g.hex : this.tint() ? '#' + this.tint() : null; });

  /** The same, unless it would sink into a dark surface: then the page's ink. */
  readonly inkDark = computed(() => {
    const hex = this.glyph()?.hex ?? this.tint();
    if (!hex) return null;
    const n = parseInt(hex, 16);
    const lum = (0.2126 * (n >> 16 & 255) + 0.7152 * (n >> 8 & 255) + 0.0722 * (n & 255)) / 255;
    return lum < 0.2 ? 'var(--folio-text)' : '#' + hex;
  });
}

/** Brands the set has withdrawn, kept by colour alone: the letters on the tile take it. */
const COLORS: Record<string, string> = {
  csharp: '512BD4',
  sqlserver: 'CC2927',
  microsoft: '0078D4',
  linkedin: '0A66C2'
};

/**
 * A name as a key: "Tbilisi State University" gives "tbilisistateuniversity", which the set does
 * not know and the tile shows the letter for; "Google" gives "google" and gets its mark. For an
 * issuer or an employer whose name is a brand, the mark follows without the owner naming a key.
 */
export function brandKeyOf(name: string): string {
  return name.toLowerCase().replace(/[^a-z0-9]/g, '');
}

/** The letters a withdrawn brand is known by, when its name's first letter is not them. */
const LETTERS: Record<string, string> = { linkedin: 'in', csharp: 'C#' };

/** The keys an owner can set, mapped to the glyphs this build ships. Extend when the stack does. */
const GLYPHS: Record<string, SimpleIcon> = {
  angular: siAngular,
  behance: siBehance,
  blender: siBlender,
  cisco: siCisco,
  codecademy: siCodecademy,
  coursera: siCoursera,
  edx: siEdx,
  epicgames: siEpicgames,
  freecodecamp: siFreecodecamp,
  google: siGoogle,
  hackerrank: siHackerrank,
  jetbrains: siJetbrains,
  kaggle: siKaggle,
  leetcode: siLeetcode,
  meta: siMeta,
  nvidia: siNvidia,
  pluralsight: siPluralsight,
  sololearn: siSololearn,
  udemy: siUdemy,
  css: siCss,
  davinciresolve: siDavinciresolve,
  docker: siDocker,
  dotnet: siDotnet,
  figma: siFigma,
  git: siGit,
  github: siGithub,
  godotengine: siGodotengine,
  html5: siHtml5,
  javascript: siJavascript,
  nodedotjs: siNodedotjs,
  postgresql: siPostgresql,
  python: siPython,
  redis: siRedis,
  sqlite: siSqlite,
  telegram: siTelegram,
  typescript: siTypescript,
  unity: siUnity,
  unrealengine: siUnrealengine,
  upwork: siUpwork,
  x: siX,
  youtube: siYoutube
};
