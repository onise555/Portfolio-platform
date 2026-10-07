import { Observable, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { TaxonomyApi } from './taxonomy-api';
import { AdminEnums } from '../shared/enums';

/**
 * What differs between the four vocabularies, said once, so the one table and the one form can
 * serve all four. A technology and a tool have a category and a presentation (a site and an icon
 * key); a tag has only a name and an optional address; a discipline has an order. What the API
 * sends back differs too, and the screen has to be honest about it: a technology's and a tool's
 * slug are not in their DTOs, and a tool's site and icon are not either, so the form proposes
 * those rather than pretending to show the stored value.
 */

export type KindKey = 'technologies' | 'tools' | 'tags' | 'disciplines';
export const KIND_KEYS: readonly KindKey[] = ['technologies', 'tools', 'tags', 'disciplines'];

/** One entry as the table shows it - every vocabulary mapped onto the same shape. */
export interface Row {
  id: string;
  name: string;
  /** Null where the API does not return it (technologies, tools). */
  slug: string | null;
  category: string | null;
  order: number | null;
  /** Null where the API does not return it (tools). */
  icon: string | null;
  websiteUrl: string | null;
}

/** The form's working copy. `slugTouched` stops the address following the name once edited by hand. */
export interface Draft {
  name: string;
  slug: string;
  slugTouched: boolean;
  category: string;
  order: number;
  icon: string;
  websiteUrl: string;
  /** For a tool, whose stored presentation is not readable: only send it when the owner changed it. */
  presentationTouched: boolean;
}

export interface KindSpec {
  key: KindKey;
  label: string;
  singular: string;
  lead: string;
  nameMax: number;
  /** The enum the API parses (case-insensitive), or null when the kind has none. */
  categories: readonly string[] | null;
  hasOrder: boolean;
  hasPresentation: boolean;
  /** True when the list carries icon and websiteUrl. */
  presentationReadable: boolean;
  /** True when the list carries the slug. */
  slugReadable: boolean;
  /** True when an empty slug is allowed and the API derives it from the name. */
  slugOptional: boolean;
  list(): Observable<Row[]>;
  get(id: string): Observable<Row>;
  create(d: Draft): Observable<string>;
  update(id: string, d: Draft): Observable<void>;
  present: ((id: string, d: Draft) => Observable<void>) | null;
  remove(id: string): Observable<void>;
}

/** Folio.Domain.Taxonomy.TechCategory as the build knows it; `/public/enums` is the authority (see kindSpec). */
export const TECH_CATEGORIES = ['Language', 'Framework', 'Database', 'Cloud', 'DevOps', 'Testing', 'Ai', 'Other'] as const;
/** Folio.Domain.Taxonomy.ToolCategory as the build knows it; `/public/enums` is the authority (see kindSpec). */
export const TOOL_CATEGORIES = ['AiVideo', 'AiImage', 'VideoEditing', 'Design', 'Audio', 'Other'] as const;

const CATEGORY_LABELS: Record<string, string> = {
  Ai: 'AI', DevOps: 'DevOps', AiVideo: 'AI video', AiImage: 'AI image', VideoEditing: 'Video editing'
};
export function categoryLabel(value: string | null): string {
  if (!value) return '—';
  return CATEGORY_LABELS[value] ?? value.replace(/([a-z])([A-Z])/g, '$1 $2');
}

/**
 * The keys folio-brand resolves, as in projects/design/src/lib/components/brand.ts: `glyphs` are
 * drawn as the brand's mark, `tints` as the brand's letters in its colour. Kept in step by hand
 * because the design library does not export its tables.
 */
export const BRAND_KEYS = {
  glyphs: [
    'angular', 'behance', 'blender', 'cisco', 'codecademy', 'coursera', 'css', 'davinciresolve', 'docker', 'dotnet',
    'edx', 'epicgames', 'figma', 'freecodecamp', 'git', 'github', 'godotengine', 'google', 'hackerrank', 'html5',
    'javascript', 'jetbrains', 'kaggle', 'leetcode', 'meta', 'nodedotjs', 'nvidia', 'pluralsight', 'postgresql',
    'python', 'redis', 'sololearn', 'sqlite', 'telegram', 'typescript', 'udemy', 'unity', 'unrealengine', 'upwork',
    'x', 'youtube'
  ],
  tints: ['csharp', 'linkedin', 'microsoft', 'sqlserver']
} as const;

const KNOWN_KEYS = new Set<string>([...BRAND_KEYS.glyphs, ...BRAND_KEYS.tints]);
export function isKnownBrandKey(key: string): boolean { return KNOWN_KEYS.has(key.trim().toLowerCase()); }

export const SLUG_MIN = 3;
export const SLUG_MAX = 80;
export const ICON_MAX = 40;

/** The same normalisation Folio.Domain.Common.Slug applies, so what the field shows is what is stored. */
export function slugify(raw: string): string {
  return raw.trim().toLowerCase()
    .replace(/[\s_]+/g, '-')
    .replace(/[^a-z0-9-]/g, '')
    .replace(/-{2,}/g, '-')
    .replace(/^-+|-+$/g, '');
}

/** Which form control a refusal belongs to, read from its stable code. */
export type FieldKey = 'name' | 'slug' | 'category' | 'order' | 'icon' | 'websiteUrl' | 'form';
export interface FieldProblem { field: FieldKey; text: string }

export function fieldOf(code: string): FieldKey {
  if (code === 'taxonomy.name' || code === 'tag.name' || code === 'taxonomy.name_taken') return 'name';
  if (code.startsWith('slug.') || code === 'taxonomy.slug_taken') return 'slug';
  if (code === 'taxonomy.category') return 'category';
  if (code === 'taxonomy.order') return 'order';
  if (code === 'taxonomy.icon') return 'icon';
  if (code.startsWith('url.')) return 'websiteUrl';
  return 'form';
}

/** A refusal as a sentence: an in-use count reads as where it is used, anything else as the API said it. */
export function problemText(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  if (p.code?.endsWith('in_use')) {
    const n = Number(/(\d+)/.exec(p.detail ?? '')?.[1]);
    if (Number.isFinite(n) && n > 0) return `Used in ${n} ${n === 1 ? 'place' : 'places'}; remove it there first.`;
  }
  return p.detail || p.title || 'That did not go through.';
}

export function toFieldProblem(e: unknown): FieldProblem {
  const code = (e as Partial<ApiProblem>).code ?? '';
  return { field: fieldOf(code), text: problemText(e) };
}

const nullIfBlank = (s: string): string | null => (s.trim() ? s.trim() : null);

/**
 * `enums` answers the domain's own category lists once `/public/enums` has been read, so a
 * category added to the domain is offered here without an edit to this file.
 */
export function kindSpec(api: TaxonomyApi, key: KindKey, enums?: AdminEnums): KindSpec {
  const values = <T extends string>(name: string, fallback: readonly T[]) => enums?.values(name, fallback) ?? fallback;
  switch (key) {
    case 'technologies':
      return {
        key, label: 'Technologies', singular: 'technology',
        lead: 'What the work is built with. The site and the icon key are facts about the technology, so they live here once.',
        nameMax: 60, categories: values('TechCategory', TECH_CATEGORIES), hasOrder: false,
        hasPresentation: true, presentationReadable: true, slugReadable: true, slugOptional: false,
        list: () => api.technologies().pipe(map(xs => xs.map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: null, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null
        })))),
        get: id => api.technology(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: null, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null
        }))),
        create: d => api.createTechnology({ name: d.name.trim(), slug: d.slug, category: d.category }),
        update: (id, d) => api.updateTechnology(id, { name: d.name.trim(), slug: d.slug, category: d.category }),
        present: (id, d) => api.setTechnologyPresentation(id, { websiteUrl: nullIfBlank(d.websiteUrl), icon: nullIfBlank(d.icon) }),
        remove: id => api.deleteTechnology(id)
      };
    case 'tools':
      return {
        key, label: 'Tools', singular: 'tool',
        lead: 'What the work is made with rather than built on: an editor, a renderer, a generator.',
        nameMax: 60, categories: values('ToolCategory', TOOL_CATEGORIES), hasOrder: false,
        hasPresentation: true, presentationReadable: true, slugReadable: true, slugOptional: false,
        list: () => api.tools().pipe(map(xs => xs.map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: null, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null
        })))),
        get: id => api.tool(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: null, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null
        }))),
        create: d => api.createTool({ name: d.name.trim(), slug: d.slug, category: d.category }),
        update: (id, d) => api.updateTool(id, { name: d.name.trim(), slug: d.slug, category: d.category }),
        present: (id, d) => api.setToolPresentation(id, { websiteUrl: nullIfBlank(d.websiteUrl), icon: nullIfBlank(d.icon) }),
        remove: id => api.deleteTool(id)
      };
    case 'tags':
      return {
        key, label: 'Tags', singular: 'tag',
        lead: 'Topical labels. The address is what a filter link is built from: /work?tag=performance.',
        nameMax: 40, categories: null, hasOrder: false,
        hasPresentation: false, presentationReadable: false, slugReadable: true, slugOptional: true,
        list: () => api.tags().pipe(map(xs => xs.map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: null, icon: null, websiteUrl: null
        })))),
        get: id => api.tag(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: null, icon: null, websiteUrl: null
        }))),
        create: d => api.createTag({ name: d.name.trim(), slug: nullIfBlank(d.slug) }),
        update: (id, d) => api.updateTag(id, { name: d.name.trim(), slug: nullIfBlank(d.slug) }),
        present: null,
        remove: id => api.deleteTag(id)
      };
    case 'disciplines':
      return {
        key, label: 'Disciplines', singular: 'discipline',
        lead: 'Fields of practice. The order is the vocabulary\'s own: it decides how they line up wherever they are listed together.',
        nameMax: 60, categories: null, hasOrder: true,
        hasPresentation: false, presentationReadable: false, slugReadable: true, slugOptional: false,
        list: () => api.disciplines().pipe(map(xs => [...xs].sort((a, b) => a.order - b.order).map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: t.order, icon: null, websiteUrl: null
        })))),
        get: id => api.discipline(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: t.order, icon: null, websiteUrl: null
        }))),
        create: d => api.createDiscipline({ name: d.name.trim(), slug: d.slug, order: d.order }),
        update: (id, d) => api.updateDiscipline(id, { name: d.name.trim(), slug: d.slug, order: d.order }),
        present: null,
        remove: id => api.deleteDiscipline(id)
      };
  }
}
