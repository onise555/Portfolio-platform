import { PublicPortfolio, WorkItemSummary } from '../../core/api/models';

/** What a share link is, as far as what its reader sees: the create form's values, or a saved link's. */
export interface ShareSettings {
  lens: string;
  introMessage: string | null;
  headline: string | null;
  bio: string | null;
  expiresAt: string | null;
  includesDrafts: boolean;
  scopedTo: string | null;
  focus: string | null;
  highlighted: readonly string[];
  facets: readonly string[];
  disciplineIds: readonly string[];
  tagIds: readonly string[];
}

/**
 * The pieces a link's reader sees, in the order the share page shows them.
 *
 * A copy of the server's rules, kept in one place so it can be checked against them:
 * - `ShareVisibility.Reachable` (folio/src/Folio.Application/Sharing/Queries/PreviewQueries.cs):
 *   only the scoped piece when the link is scoped; drafts and archived pieces only when the link
 *   includes drafts; then `WorkFilter.Matches` (folio/src/Folio.Domain/Work/WorkFilter.cs) - within
 *   kinds, practices or tags the terms are alternatives, across them they narrow, empty is all.
 * - `WorkItemRepository.ListAll` orders by publication date, newest first, never-published last
 *   (SQL Server and SQLite both sort NULL lowest).
 * - `PreviewPortfolioHandler.Weighted`: with a focus, the focused practice's pieces first, then
 *   one representative of every other practice (each piece counting for its first new practice),
 *   then the rest.
 * - And the share page itself (public/pages/share.ts `work`): the pieces the owner put first, in
 *   that order, ahead of everything else, which keeps its order.
 * Pieces in the bin are not in the list the admin reads, as they are not in the server's.
 */
export function shareWork(all: readonly WorkItemSummary[], s: ShareSettings): WorkItemSummary[] {
  const reachable = all
    .filter(w => !w.deletedAt)
    .filter(w => !s.scopedTo || w.id === s.scopedTo)
    .filter(w => w.state === 'Published' || s.includesDrafts)
    .filter(w =>
      (s.facets.length === 0 || s.facets.some(f => w.facets.includes(f)))
      && (s.disciplineIds.length === 0 || s.disciplineIds.some(d => w.disciplineIds.includes(d)))
      && (s.tagIds.length === 0 || s.tagIds.some(t => (w.tagIds ?? []).includes(t))));

  const newestFirst = reachable
    .map((w, i) => ({ w, i }))
    .sort((a, b) => {
      const x = a.w.publishedAt ?? null, y = b.w.publishedAt ?? null;
      if (x === y) return a.i - b.i;
      if (x === null) return 1;
      if (y === null) return -1;
      return Date.parse(y) - Date.parse(x);
    })
    .map(e => e.w);

  const weighted = weigh(newestFirst, s.focus);
  const lead = s.highlighted;
  const rank = (w: WorkItemSummary) => { const i = lead.indexOf(w.id); return i < 0 ? lead.length : i; };
  return [...weighted].sort((a, b) => rank(a) - rank(b));
}

function weigh(items: WorkItemSummary[], focus: string | null): WorkItemSummary[] {
  if (!focus) return items;
  const focused = items.filter(w => w.disciplineIds.includes(focus));
  const rest = items.filter(w => !w.disciplineIds.includes(focus));
  const represented = new Set<string>();
  const representatives: WorkItemSummary[] = [];
  const remainder: WorkItemSummary[] = [];
  for (const item of rest) {
    // C#'s `Any(d => represented.Add(d))` stops at the first practice it adds.
    const fresh = item.disciplineIds.find(d => !represented.has(d));
    if (fresh !== undefined) { represented.add(fresh); representatives.push(item); }
    else remainder.push(item);
  }
  return [...focused, ...representatives, ...remainder];
}

/**
 * The person as the link presents them - `PreviewProfileHandler` in PreviewQueries.cs, applied to
 * the public read of the portfolio: the link's headline and bio in place of the owner's, each on
 * its own; with practices chosen, skills, experience, education and certificates kept only when
 * they name one of them (an entry naming none is dropped); each skill's evidence trimmed to
 * pieces the link reaches; the showcase likewise.
 */
export function shareProfile(p: PublicPortfolio, s: ShareSettings, reachable: readonly WorkItemSummary[]): PublicPortfolio {
  const ids = new Set(reachable.map(w => w.id));
  const admits = (d: readonly string[] | null | undefined) =>
    s.disciplineIds.length === 0 || (d ?? []).some(x => s.disciplineIds.includes(x));
  return {
    ...p,
    headline: s.headline ?? p.headline,
    bio: s.bio ?? p.bio,
    showcase: p.showcase.filter(id => ids.has(id)),
    skills: p.skills.filter(k => admits(k.disciplineIds)).map(k => ({ ...k, evidence: (k.evidence ?? []).filter(id => ids.has(id)) })),
    experience: p.experience.filter(e => admits(e.disciplineIds)),
    education: p.education.filter(e => admits(e.disciplineIds)),
    certificates: p.certificates.filter(c => admits(c.disciplineIds))
  };
}
