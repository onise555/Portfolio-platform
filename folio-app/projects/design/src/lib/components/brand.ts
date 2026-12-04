import { ChangeDetectionStrategy, Component, PendingTasks, computed, effect, inject, input, signal } from '@angular/core';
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
    '[class.brand--letter]': '!glyph() && !mark()',
    '[attr.title]': 'name()',
    '[style.--brand-ink]': 'ink()',
    '[style.--brand-ink-dark]': 'inkDark()'
  },
  template: `
    @if (mark(); as m) {
      <img [src]="m" alt="" width="24" height="24" loading="lazy" decoding="async" />
    } @else if (glyph(); as g) {
      <svg viewBox="0 0 24 24" aria-hidden="true"><path [attr.d]="g.path" /></svg>
    } @else if (file(); as f) {
      <img [src]="f" alt="" width="24" height="24" loading="lazy" decoding="async" />
    } @else {
      <span aria-hidden="true">{{ letter() }}</span>
    }
  `,
  styles: `
    /* The tile: --brand-size square, the surface and the control edge in both themes - the glyph
       alone carries the brand's colour. The corner and the glyph step with the size as the sheet's
       .tile does - 40 is 10 round with a 22 glyph, 36 is 9 with 22, 32 is 8 with 18, 28 is 7 with
       16 - and the glyph is always a whole, even number of pixels (24 has 14), so its strokes stay
       sharp: four sevenths of the tile to the nearest 2px, at least the tile less 14, at most 22. */
    :host {
      display: inline-grid;
      place-items: center;
      inline-size: var(--brand-size, 28px);
      block-size: var(--brand-size, 28px);
      border-radius: var(--brand-radius, calc(var(--brand-size, 28px) / 4));
      border: 1px solid var(--folio-edge);
      background: var(--folio-surface);
      color: var(--brand-ink, var(--folio-text));
      flex-shrink: 0;
      overflow: hidden;
    }
    svg, img { inline-size: min(22px, max(56%, calc(var(--brand-size, 28px) - 14px))); block-size: auto; aspect-ratio: 1; display: block; }
    @supports (inline-size: round(nearest, 15px, 2px)) {
      svg, img { inline-size: min(22px, max(calc(var(--brand-size, 28px) - 14px), round(nearest, calc(var(--brand-size, 28px) * 4 / 7), 2px))); }
    }
    svg { fill: currentColor; }
    img { object-fit: contain; }
    :host-context([data-theme='dark']) { color: var(--brand-ink-dark, var(--folio-text)); }
    /* In a dark band (tokens.css) the tile is at night whatever the page is. */
    :host-context(.folio-band-dark), :host-context([data-band='dark']) { color: var(--brand-ink-dark, var(--folio-text)); }
    :host(.brand--letter) span {
      font-family: var(--folio-font-display);
      font-weight: 600;
      font-size: max(11px, calc(var(--brand-size, 28px) * 0.42));
      letter-spacing: -0.02em;
      line-height: 1;
      color: var(--brand-ink, var(--folio-text-muted));
    }
    :host-context([data-theme='dark']):host(.brand--letter) span { color: var(--brand-ink-dark, var(--folio-text-muted)); }
    :host-context(.folio-band-dark) span, :host-context([data-band='dark']) span { color: var(--brand-ink-dark, var(--folio-text-muted)); }
  `
})
export class Brand {
  /** The API's icon key, or null for a technology without one. */
  readonly icon = input<string | null>(null);
  /** The owner's own mark as a full address - drawn ahead of the key, for a brand no set carries. */
  readonly mark = input<string | null>(null);
  /** The technology's name - the tooltip, and the letter when there is no glyph. */
  readonly name = input.required<string>();

  readonly glyph = computed(() => {
    const key = this.icon()?.toLowerCase();
    if (!key) return null;
    return GLYPHS[key] ?? (EXTENDED.has(key) ? extended()?.[key as ExtendedBrandKey] ?? null : null);
  });

  constructor() {
    // A key from the wider set fetches it once for the whole page. The server render waits for it
    // (a pending task), so the mark is in the HTML rather than swapped in after hydration.
    const tasks = inject(PendingTasks);
    effect(() => {
      const key = this.icon()?.toLowerCase();
      if (key && !GLYPHS[key] && EXTENDED.has(key) && !extended()) loadExtended(tasks);
    });
  }

  /** The brand's colour when the set has no glyph but the colour is known - "C#" in its purple. */
  private readonly tint = computed(() => {
    const key = this.icon();
    return key ? COLORS[key.toLowerCase()] ?? null : null;
  });

  /**
   * The brand's own full-colour mark as a file, for the brands the glyph set no longer carries
   * (C#, LinkedIn, SQL Server, AWS, the Adobe tools…): drawn as the real logo, never a letter.
   */
  readonly file = computed(() => {
    const key = this.icon()?.toLowerCase();
    return key && !this.glyph() && FILES.has(key) ? `/brands/${key}.svg` : null;
  });

  /** A short name is its own mark - "C#" - a longer one gives its first letter. */
  readonly letter = computed(() => {
    const key = this.icon()?.toLowerCase();
    if (key && LETTERS[key]) return LETTERS[key];
    const n = this.name().trim();
    return n.length <= 3 ? n : (n[0] ?? '').toUpperCase();
  });

  /** The brand's hex: the set's, unless the mark is better known in another (Angular's red). */
  private readonly hex = computed(() => {
    const key = this.icon()?.toLowerCase();
    if (!key) return null;
    return OVERRIDES[key] ?? this.glyph()?.hex ?? this.tint() ?? null;
  });

  /**
   * The brand's own colour, as CSS - unless it would vanish on the paper (Unity's white): then the
   * ink. A mark with no colour of its own - GitHub's near-black, Unity's white - is the ink in both
   * themes, as the sheet draws it ("GitHub/Unity follow the ink").
   */
  readonly ink = computed(() => {
    const hex = this.hex();
    if (!hex) return null;
    return achromatic(hex) || luminance(hex) > 0.92 ? 'var(--folio-text-title)' : '#' + hex;
  });

  /**
   * The same at night, unless it would sink into the dark surface - under 2:1 against it, a navy
   * or a near-black: then the night's ink. Angular's red (0.16) and C#'s purple stay their own
   * colour; the old line at 0.2 turned them white.
   */
  readonly inkDark = computed(() => {
    const hex = this.hex();
    if (!hex) return null;
    return achromatic(hex) || luminance(hex) < 0.07 ? 'var(--folio-text-title)' : '#' + hex;
  });
}

/** Black, white or a grey: a mark whose channels sit within a few steps of each other. */
function achromatic(hex: string): boolean {
  const n = parseInt(hex, 16);
  const c = [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  return Math.max(...c) - Math.min(...c) < 16;
}

/** A mark's relative luminance, 0 to 1, from its hex. */
function luminance(hex: string): number {
  const n = parseInt(hex, 16);
  return (0.2126 * (n >> 16 & 255) + 0.7152 * (n >> 8 & 255) + 0.0722 * (n & 255)) / 255;
}

/**
 * Colours the set no longer carries the way the brand is known: Angular's mark is drawn in the
 * red the framework wore for a decade, not the 2023 logo's black.
 */
const OVERRIDES: Record<string, string> = { angular: 'DD0031' };

/** Brands the set has withdrawn, kept by colour alone: the letters on the tile take it. */
const COLORS: Record<string, string> = {
  csharp: '512BD4',
  sqlserver: 'CC2927',
  microsoft: '0078D4',
  linkedin: '0A66C2',
  java: 'ED8B00',
  aws: 'FF9900',
  azure: '0078D4',
  windows: '0078D4',
  visualstudio: '5C2D91',
  vscode: '007ACC',
  entityframework: '512BD4',
  playwright: '2EAD33',
  slack: '4A154B',
  photoshop: '31A8FF',
  premierepro: '9999FF',
  aftereffects: '9999FF',
  illustrator: 'FF9A00',
  substance: 'F04E23',
  canva: '00C4CC',
  openai: '10A37F',
  midjourney: '6E6E73',
  runway: '6E6E73',
  xbox: '107C10'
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
const LETTERS: Record<string, string> = {
  linkedin: 'in', csharp: 'C#', sqlserver: 'SQL', aws: 'aws', azure: 'Az', vscode: 'VS', visualstudio: 'VS',
  entityframework: 'EF', photoshop: 'Ps', premierepro: 'Pr', aftereffects: 'Ae', illustrator: 'Ai', substance: 'Pt'
};

/**
 * The wider set's keys. The glyphs themselves are in brand-extended.ts and arrive with the first
 * page that draws one of these; the list is here so the check costs nothing.
 */
export const EXTENDED_BRAND_KEYS = [
  'android', 'ansible', 'anthropic', 'apachekafka', 'apple', 'artstation', 'autodeskmaya', 'bitbucket',
  'blackmagicdesign', 'bluesky', 'bootstrap', 'bun', 'c', 'cinema4d', 'claude', 'cloudflare',
  'confluence', 'cplusplus', 'cypress', 'dart', 'deno', 'devdotto', 'digitalocean', 'discord',
  'django', 'dribbble', 'elasticsearch', 'elevenlabs', 'express', 'facebook', 'fastapi', 'firebase',
  'flask', 'flutter', 'fmod', 'framer', 'gamemaker', 'gimp', 'githubactions', 'gitlab', 'gmail', 'go',
  'googlecloud', 'googlegemini', 'grafana', 'graphql', 'hashnode', 'houdini', 'huggingface', 'imdb',
  'inkscape', 'instagram', 'itchdotio', 'jenkins', 'jest', 'jira', 'jupyter', 'kdenlive', 'kotlin',
  'krita', 'kubernetes', 'langchain', 'laravel', 'letterboxd', 'linear', 'linux', 'lua', 'mariadb',
  'mastodon', 'medium', 'mongodb', 'mysql', 'neovim', 'nestjs', 'netlify', 'nextdotjs', 'nginx',
  'notion', 'npm', 'nuget', 'nuxt', 'obsstudio', 'oculus', 'ollama', 'opencv', 'openjdk', 'patreon',
  'php', 'playstation', 'pnpm', 'postman', 'prisma', 'prometheus', 'pytorch', 'rabbitmq', 'react',
  'rider', 'ruby', 'rubyonrails', 'rust', 'sass', 'selenium', 'sentry', 'sketch', 'soundcloud',
  'spotify', 'stackoverflow', 'steam', 'substack', 'supabase', 'svelte', 'swagger', 'swift',
  'tailwindcss', 'tensorflow', 'terraform', 'threads', 'tiktok', 'trello', 'ubuntu', 'vercel', 'vimeo',
  'vite', 'vitest', 'vuedotjs', 'webpack', 'whatsapp', 'wwise', 'xcode', 'yarn'
] as const;
export type ExtendedBrandKey = (typeof EXTENDED_BRAND_KEYS)[number];
const EXTENDED = new Set<string>(EXTENDED_BRAND_KEYS);

const extended = signal<Readonly<Record<ExtendedBrandKey, SimpleIcon>> | null>(null);
let extendedLoading: Promise<void> | null = null;

function loadExtended(tasks: PendingTasks): void {
  if (extendedLoading) return;
  const done = tasks.add();
  extendedLoading = import('./brand-extended')
    .then(m => extended.set(m.EXTENDED_GLYPHS))
    .catch(() => { extendedLoading = null; }) // the letter stays; the next page asks again
    .finally(done);
}

/**
 * Every key an owner can set, for an editor's picker: `glyphs` are drawn as the brand's mark,
 * `tints` as the brand's letters in its colour. Anything else draws the name's first letter.
 */
export const BRAND_KEYS: { readonly glyphs: readonly string[]; readonly tints: readonly string[] } = {
  get glyphs() { return [...Object.keys(GLYPHS), ...EXTENDED_BRAND_KEYS, ...FILES].sort(); },
  get tints() { return Object.keys(COLORS).filter(k => !GLYPHS[k] && !FILES.has(k)).sort(); }
};

/** Whether the site draws something for the key beyond the name's first letter. */
export function isKnownBrandKey(key: string): boolean {
  const k = key.trim().toLowerCase();
  return !!GLYPHS[k] || EXTENDED.has(k) || FILES.has(k) || !!COLORS[k];
}

/**
 * Marks shipped as files in /brands (from Devicon, MIT): the brands Simple Icons withdrew at the
 * owners' request, kept here in their own colours because a portfolio names the tools it was made
 * with, and a letter on a tile does not say "C#" the way the hexagon does.
 */
const FILES = new Set<string>([
  'csharp', 'linkedin', 'sqlserver', 'aws', 'azure', 'java', 'vscode', 'visualstudio',
  'photoshop', 'premierepro', 'aftereffects', 'illustrator', 'slack', 'windows', 'canva', 'playwright', 'microsoft'
]);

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
