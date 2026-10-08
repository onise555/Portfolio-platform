import { Observable, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { TaxonomyApi, Usage } from './taxonomy-api';
import { AdminEnums } from '../shared/enums';

/**
 * What differs between the four vocabularies, said once, so the one table and the one form can
 * serve all four. A technology and a tool have a category and a presentation (a site and an icon
 * key); a tag has only a name and an optional address; a practice (the API's discipline) has an
 * order, which the table changes with Up and Down rather than a typed number.
 */

export type KindKey = 'technologies' | 'tools' | 'tags' | 'disciplines';
export const KIND_KEYS: readonly KindKey[] = ['technologies', 'tools', 'tags', 'disciplines'];

/** One entry as the table shows it - every vocabulary mapped onto the same shape. */
export interface Row {
  id: string;
  name: string;
  slug: string | null;
  category: string | null;
  order: number | null;
  /** Null for the kinds without a presentation (tags, practices). */
  icon: string | null;
  websiteUrl: string | null;
  markId: string | null;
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
  markId: string | null;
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
  /** True when an empty slug is allowed and the API derives it from the name. */
  slugOptional: boolean;
  list(): Observable<Row[]>;
  get(id: string): Observable<Row>;
  create(d: Draft): Observable<string>;
  update(id: string, d: Draft): Observable<void>;
  present: ((id: string, d: Draft) => Observable<void>) | null;
  remove(id: string): Observable<void>;
  usages(id: string): Observable<Usage[]>;
  merge(id: string, intoId: string): Observable<void>;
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

/** The keys folio-brand draws, from the design library itself so the picker never offers one it cannot. */
export { BRAND_KEYS, isKnownBrandKey } from 'design';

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

/** How many places an in-use refusal counted, or null when it is not one. */
export function inUseCount(e: unknown): number | null {
  const p = e as Partial<ApiProblem>;
  if (!p?.code?.endsWith('in_use')) return null;
  const n = Number(/(\d+)/.exec(p.detail ?? '')?.[1]);
  return Number.isFinite(n) && n > 0 ? n : 0;
}

/**
 * True when the API answered "no such route" rather than "no such entry": a 404 or 405 with no
 * problem code. The server has not been updated with that route yet.
 */
export function routeMissing(e: unknown): boolean {
  const p = e as Partial<ApiProblem>;
  return (p?.status === 404 || p?.status === 405) && !p.code;
}

/** A refusal as a sentence: an in-use count reads as where it is used, anything else as the API said it. */
export function problemText(e: unknown): string {
  const n = inUseCount(e);
  if (n !== null) return n > 0 ? `Still used in ${n} ${n === 1 ? 'place' : 'places'}.` : 'Still used somewhere.';
  if (routeMissing(e)) return 'This needs a server update that is not installed yet.';
  const p = e as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}

export function toFieldProblem(e: unknown): FieldProblem {
  const code = (e as Partial<ApiProblem>).code ?? '';
  return { field: fieldOf(code), text: problemText(e) };
}

/** Where in the admin a usage is edited, by the kind of thing the API says it is; null when there is no screen for it. */
export function usageLink(u: Usage): string[] | null {
  switch (u.kind.toLowerCase().replace(/[^a-z]/g, '')) {
    case 'work': case 'workitem': case 'piece': case 'facet': return ['/admin/work', u.id];
    case 'page': return ['/admin/pages', u.id];
    case 'thread': case 'throughline': return ['/admin/threads', u.id];
    case 'section': return ['/admin/site/sections'];
    case 'profession': case 'face': case 'portfolio': case 'skill': return ['/admin/profile'];
    case 'sharelink': return ['/admin/share-links', u.id];
    case 'experience': return ['/admin/history/experience'];
    default: return null;
  }
}

/** What a usage is, in a word the owner uses. */
export function usageKind(u: Usage): string {
  const k = u.kind.toLowerCase().replace(/[^a-z]/g, '');
  const words: Record<string, string> = {
    work: 'Piece', workitem: 'Piece', piece: 'Piece', facet: 'Piece', page: 'Page', thread: 'Throughline', throughline: 'Throughline',
    section: 'Section', profession: 'Face', face: 'Face', portfolio: 'Profile', skill: 'Skill', sharelink: 'Share link', experience: 'Experience'
  };
  return words[k] ?? u.kind.replace(/([a-z])([A-Z])/g, '$1 $2');
}

const nullIfBlank = (s: string): string | null => (s.trim() ? s.trim() : null);

/**
 * `enums` answers the domain's own category lists once `/public/enums` has been read, so a
 * category added to the domain is offered here without an edit to this file.
 */
export function kindSpec(api: TaxonomyApi, key: KindKey, enums?: AdminEnums): KindSpec {
  const values = <T extends string>(name: string, fallback: readonly T[]) => enums?.values(name, fallback) ?? fallback;
  const shared = { usages: (id: string) => api.usages(key, id), merge: (id: string, intoId: string) => api.merge(key, id, intoId) };
  switch (key) {
    case 'technologies':
      return {
        key, label: 'Technologies', singular: 'technology', ...shared,
        lead: 'What the work is built with: languages, frameworks, databases. The icon and the website are facts about the technology, so they live here once.',
        nameMax: 60, categories: values('TechCategory', TECH_CATEGORIES), hasOrder: true,
        hasPresentation: true, slugOptional: false,
        list: () => api.technologies().pipe(map(xs => [...xs].sort((a, b) => (a.order ?? 0) - (b.order ?? 0)).map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: t.order ?? 0, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null, markId: t.markId ?? null
        })))),
        get: id => api.technology(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: t.order ?? 0, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null, markId: t.markId ?? null
        }))),
        create: d => api.createTechnology({ name: d.name.trim(), slug: d.slug, category: d.category }),
        update: (id, d) => api.updateTechnology(id, { name: d.name.trim(), slug: d.slug, category: d.category, order: d.order }),
        present: (id, d) => api.setTechnologyPresentation(id, { websiteUrl: nullIfBlank(d.websiteUrl), icon: nullIfBlank(d.icon), markId: d.markId }),
        remove: id => api.deleteTechnology(id)
      };
    case 'tools':
      return {
        key, label: 'Tools', singular: 'tool', ...shared,
        lead: 'What the work is made with rather than built on: an editor, a renderer, a generator.',
        nameMax: 60, categories: values('ToolCategory', TOOL_CATEGORIES), hasOrder: true,
        hasPresentation: true, slugOptional: false,
        list: () => api.tools().pipe(map(xs => [...xs].sort((a, b) => (a.order ?? 0) - (b.order ?? 0)).map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: t.order ?? 0, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null, markId: t.markId ?? null
        })))),
        get: id => api.tool(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug ?? null, category: t.category, order: t.order ?? 0, icon: t.icon ?? null, websiteUrl: t.websiteUrl ?? null, markId: t.markId ?? null
        }))),
        create: d => api.createTool({ name: d.name.trim(), slug: d.slug, category: d.category }),
        update: (id, d) => api.updateTool(id, { name: d.name.trim(), slug: d.slug, category: d.category, order: d.order }),
        present: (id, d) => api.setToolPresentation(id, { websiteUrl: nullIfBlank(d.websiteUrl), icon: nullIfBlank(d.icon), markId: d.markId }),
        remove: id => api.deleteTool(id)
      };
    case 'tags':
      return {
        key, label: 'Tags', singular: 'tag', ...shared,
        lead: 'Topical labels a visitor can filter the work by. The address is what a filter link is built from: /work?tag=performance.',
        nameMax: 40, categories: null, hasOrder: true,
        hasPresentation: false, slugOptional: true,
        list: () => api.tags().pipe(map(xs => [...xs].sort((a, b) => (a.order ?? 0) - (b.order ?? 0)).map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: t.order ?? 0, icon: null, websiteUrl: null, markId: null
        })))),
        get: id => api.tag(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: t.order ?? 0, icon: null, websiteUrl: null, markId: null
        }))),
        create: d => api.createTag({ name: d.name.trim(), slug: nullIfBlank(d.slug) }),
        update: (id, d) => api.updateTag(id, { name: d.name.trim(), slug: nullIfBlank(d.slug), order: d.order }),
        present: null,
        remove: id => api.deleteTag(id)
      };
    case 'disciplines':
      return {
        key, label: 'Practices', singular: 'practice', ...shared,
        lead: 'Your fields of practice - backend, film, games. Their order here is how they line up wherever they are listed together.',
        nameMax: 60, categories: null, hasOrder: true,
        hasPresentation: false, slugOptional: false,
        list: () => api.disciplines().pipe(map(xs => [...xs].sort((a, b) => a.order - b.order).map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: t.order, icon: null, websiteUrl: null, markId: null
        })))),
        get: id => api.discipline(id).pipe(map(t => ({
          id: t.id, name: t.name, slug: t.slug, category: null, order: t.order, icon: null, websiteUrl: null, markId: null
        }))),
        create: d => api.createDiscipline({ name: d.name.trim(), slug: d.slug, order: d.order }),
        update: (id, d) => api.updateDiscipline(id, { name: d.name.trim(), slug: d.slug, order: d.order }),
        present: null,
        remove: id => api.deleteDiscipline(id)
      };
  }
}
