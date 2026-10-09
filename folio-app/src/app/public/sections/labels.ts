import type { IconName } from 'design';
import { brandKeyOf, isKnownBrandKey } from 'design';
import { AudienceLens, SectionKind } from '../../core/api/models';
import { copy, copyLanguage } from '../copy';

/**
 * The words for the contract's enumerations, in one place.
 *
 * The API sends `OpenToBoth` and `FullTime`; a page says "Open to work and freelance" and
 * "Full-time". Kept as tables rather than pipes so the translation files, when they come, key
 * off the same strings the server sends and nothing else.
 */

export const SECTION_TITLES: Record<SectionKind, string> = {
  About: 'About',
  Skills: 'Skills',
  Work: 'Selected work',
  Experience: 'Experience',
  Education: 'Education',
  Testimonials: 'References',
  Contact: 'Contact',
  Languages: 'Languages',
  Certificates: 'Certificates',
  Awards: 'Awards'
};

/** One quiet glyph before each rail heading - the Lucide shape a reader already knows for the word. */
export const SECTION_ICONS: Record<SectionKind, IconName> = {
  About: 'user',
  Skills: 'wrench',
  Work: 'layers',
  Experience: 'briefcase',
  Education: 'graduation',
  Testimonials: 'quote',
  Contact: 'mail',
  Languages: 'languages',
  Certificates: 'certificate',
  Awards: 'award'
};

/** The work section's heading changes with the lens - FRONTEND-DESIGN §7. */
export const WORK_HEADINGS: Record<AudienceLens, string> = {
  Recruiter: 'Selected work',
  Engineer: 'How it was built',
  Client: 'What it looked like'
};

export const AVAILABILITY: Record<string, string> = {
  OpenToWork: 'Open to work',
  OpenToFreelance: 'Open to freelance',
  OpenToBoth: 'Open to work and freelance',
  Unavailable: 'Not available at the moment'
};

export const EMPLOYMENT: Record<string, string> = {
  FullTime: 'Full-time',
  PartTime: 'Part-time',
  Freelance: 'Freelance',
  Contract: 'Contract',
  Internship: 'Internship',
  SelfEmployed: 'Self-employed'
};

export const PROFICIENCY: Record<string, string> = {
  Basic: 'Basic',
  Conversational: 'Conversational',
  Professional: 'Professional',
  Fluent: 'Fluent',
  Native: 'Native'
};

export const SKILL_LEVEL: Record<string, string> = {
  Learning: 'Learning',
  Familiar: 'Familiar',
  Proficient: 'Proficient',
  Advanced: 'Advanced',
  Expert: 'Expert'
};

export const SKILL_TIER: Record<string, string> = {
  Primary: 'Core',
  Secondary: 'Also'
};

export const FACET: Record<string, string> = {
  Code: 'Code',
  Game: 'Game',
  Film: 'Film',
  Sequence: 'Storyboard',
  Gallery: 'Gallery',
  Design: 'Design',
  Provenance: 'Provenance',
  Boards: 'Boards'
};

export const FACET_ICON: Record<string, IconName> = {
  Code: 'code', Game: 'game', Film: 'film', Sequence: 'sequence', Gallery: 'gallery', Design: 'design', Provenance: 'provenance',
  Boards: 'folder'
};

export const SOCIAL_ICON: Record<string, IconName> = {
  GitHub: 'github', LinkedIn: 'linkedin', Upwork: 'upwork', Behance: 'behance', YouTube: 'youtube',
  Telegram: 'telegram', X: 'x', Website: 'website', Other: 'link'
};

/**
 * Sites the social kinds do not name, known by their host. The API's kinds are the nine the domain
 * has; a link filed under Website or Other to one of these still gets its mark and its name.
 */
const SOCIAL_HOSTS: readonly (readonly [host: string, key: string, name: string])[] = [
  ['vimeo.com', 'vimeo', 'Vimeo'], ['instagram.com', 'instagram', 'Instagram'], ['itch.io', 'itchdotio', 'itch.io'],
  ['artstation.com', 'artstation', 'ArtStation'], ['imdb.com', 'imdb', 'IMDb'], ['letterboxd.com', 'letterboxd', 'Letterboxd'],
  ['steampowered.com', 'steam', 'Steam'], ['steamcommunity.com', 'steam', 'Steam'], ['dribbble.com', 'dribbble', 'Dribbble'],
  ['medium.com', 'medium', 'Medium'], ['dev.to', 'devdotto', 'DEV'], ['hashnode.com', 'hashnode', 'Hashnode'],
  ['substack.com', 'substack', 'Substack'], ['stackoverflow.com', 'stackoverflow', 'Stack Overflow'],
  ['discord.gg', 'discord', 'Discord'], ['discord.com', 'discord', 'Discord'], ['tiktok.com', 'tiktok', 'TikTok'],
  ['facebook.com', 'facebook', 'Facebook'], ['threads.net', 'threads', 'Threads'], ['bsky.app', 'bluesky', 'Bluesky'],
  ['soundcloud.com', 'soundcloud', 'SoundCloud'], ['spotify.com', 'spotify', 'Spotify'], ['patreon.com', 'patreon', 'Patreon'],
  ['gitlab.com', 'gitlab', 'GitLab'], ['huggingface.co', 'huggingface', 'Hugging Face'], ['kaggle.com', 'kaggle', 'Kaggle'],
  ['leetcode.com', 'leetcode', 'LeetCode'], ['github.com', 'github', 'GitHub'], ['linkedin.com', 'linkedin', 'LinkedIn'],
  ['youtube.com', 'youtube', 'YouTube'], ['youtu.be', 'youtube', 'YouTube'], ['behance.net', 'behance', 'Behance'],
  ['x.com', 'x', 'X'], ['twitter.com', 'x', 'X'], ['t.me', 'telegram', 'Telegram'], ['upwork.com', 'upwork', 'Upwork']
];

function hostOf(url: string | null | undefined): string {
  try { return url ? new URL(url).hostname.toLowerCase().replace(/^www\./, '') : ''; } catch { return ''; }
}

function byHost(url: string | null | undefined) {
  const host = hostOf(url);
  return host ? SOCIAL_HOSTS.find(([h]) => host === h || host.endsWith('.' + h)) ?? null : null;
}

/**
 * The brand a social link is drawn with: the kind's own when it is a brand, else the one its
 * address names. Null keeps the line icon - a personal site, an unknown host.
 */
export function brandKey(kind: string, url?: string | null): string | null {
  const key = kind.toLowerCase();
  if (['github', 'linkedin', 'youtube', 'telegram', 'x', 'upwork', 'behance'].includes(key)) return key;
  return byHost(url)?.[1] ?? null;
}

/** A social link's name when the owner gave none: the kind's, or for Website and Other the site's. */
export function socialName(kind: string, url?: string | null): string {
  if (kind === 'Website' || kind === 'Other') {
    const hit = byHost(url);
    if (hit) return hit[2];
  }
  return label(SOCIAL, kind);
}

/**
 * What a piece is, in one word: its medium. Code underlies a game, a gallery shows a design, and
 * the boards and the provenance are evidence rather than kinds - so "Code, Game, Boards" is a
 * Game, "Gallery, Design" a Design, and "Film, Provenance, Boards" a Film.
 */
const KIND_ORDER = ['Film', 'Game', 'Design', 'Sequence', 'Gallery', 'Code'] as const;
/** The medium's key - "Film", "Game", "Code" - for a page that lays itself out by it. */
export function workKindKey(facets: readonly string[]): string | null {
  return KIND_ORDER.find(k => facets.includes(k)) ?? facets[0] ?? null;
}
export function workKind(facets: readonly string[]): string | null {
  const kind = KIND_ORDER.find(k => facets.includes(k)) ?? facets[0] ?? null;
  return kind ? label(FACET, kind) : null;
}

/** A length among a piece's facts - "11 min", "2 min", "15 minutes", "1:30", "48 h" - or null. */
export function workLength(facts: readonly string[] | null | undefined): string | null {
  return (facts ?? []).find(f => /^\d+(?:[.,]\d+)?\s?(?:s|sec|min|mins|minutes?|h|hrs?|hours?)\b/i.test(f.trim()) || /^\d{1,2}:\d{2}(?::\d{2})?$/.test(f.trim()))?.trim() ?? null;
}

/**
 * The v13 sheet's line over a piece's title: its kind, then its length when it has one (a film, a
 * game's session) or else its year and the practice it was made in - "Film · 11 min",
 * "Code · 2026 · Backend". Three parts at most, so it stays one line.
 */
export function workMeta(item: { facets: readonly string[]; facts?: readonly string[] | null; publishedAt?: string | null; start?: string | null }, practice?: string | null): string {
  const length = workLength(item.facts);
  const year = (item.publishedAt ?? item.start ?? '').slice(0, 4) || null;
  return [workKind(item.facets), length ?? year, length ? null : practice ?? null].filter((m): m is string => !!m).join(' · ');
}

/**
 * An employer, a school or an issuer as a tile: the brand's mark when its name is a brand the
 * site draws ("Microsoft", "Unity"), else its initials - "TSU", "TS", "LD" - never one letter
 * that says nothing.
 */
export function orgBrand(name: string | null | undefined): string | null {
  const key = brandKeyOf(name ?? '');
  return key && isKnownBrandKey(key) ? key : null;
}
export function orgLetters(name: string | null | undefined): string {
  const words = (name ?? '').replace(/[^\p{L}\p{N} ]/gu, ' ').split(/\s+/).filter(Boolean);
  const caps = words.filter(w => /^[\p{Lu}\p{N}]/u.test(w));
  const pick = caps.length > 1 ? caps : words;
  return (pick.length > 1 ? pick.slice(0, 3).map(w => w[0]).join('') : (pick[0] ?? '').slice(0, 2)).toUpperCase() || '·';
}

/** The kind of work beside the employer - not when the employer is that kind ("Freelance · Freelance"). */
export function employmentOf(type: string | null | undefined, company?: string | null): string | null {
  const kind = label(EMPLOYMENT, type);
  return kind && kind.toLowerCase() !== (company ?? '').trim().toLowerCase() ? kind : null;
}

/** A work item's facets as icon + label pairs, for a card's meta row. */
export function facetKinds(facets: readonly string[]): { icon: IconName; label: string }[] {
  return facets.map(f => ({ icon: FACET_ICON[f] ?? 'link', label: label(FACET, f) }));
}

export const SOCIAL: Record<string, string> = {
  GitHub: 'GitHub',
  LinkedIn: 'LinkedIn',
  Upwork: 'Upwork',
  Behance: 'Behance',
  YouTube: 'YouTube',
  Telegram: 'Telegram',
  X: 'X',
  Website: 'Website',
  Other: 'Link'
};

/** The table's word for the key, in the site's language; the key itself when the table has none. */
export function label(table: Record<string, string>, key: string | null | undefined): string {
  if (!key) return '';
  return copy(table[key] ?? key);
}

/** A language code as a reader says it: "ka" is "Georgian". The code itself when the runtime has no name for it. */
export function languageLabel(code: string | null | undefined): string {
  if (!code) return '';
  try {
    return new Intl.DisplayNames([copyLanguage.current === 'ka' ? 'ka' : 'en'], { type: 'language' }).of(code) ?? code;
  } catch {
    return code;
  }
}

/** "2023 – 2025", "2024 – now", or "2024" when the end is the start. */
export function period(start: string | null | undefined, end: string | null | undefined): string {
  const from = start ? start.slice(0, 4) : '';
  const to = end ? end.slice(0, 4) : copy('now');
  if (!from) return '';
  // The sheet's range: "2023 — now", "2016 — 2020".
  return from === to ? from : `${from} — ${to}`;
}

/** Paragraphs from plain text with blank lines between them. */
export function paragraphs(text: string | null | undefined): string[] {
  return (text ?? '')
    .split(/\n\s*\n/)
    .map(p => p.trim())
    .filter(p => p.length > 0);
}
