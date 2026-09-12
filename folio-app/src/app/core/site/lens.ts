import { AudienceLens, WorkItemSummary } from '../api/models';

/**
 * FRONTEND-DESIGN §7, the work order, in one place: the hero's fan and the work section agree
 * on which piece leads because they call the same function.
 *
 * Showcase first - that is what the owner picked it for. Then by lens: a recruiter sees the
 * most recent with a cover; an engineer the Code facets first; a client the film and the
 * playable first.
 */
export function rankWork(item: WorkItemSummary, showcase: readonly string[], lens: AudienceLens): number {
  let score = 0;
  const pinned = showcase.indexOf(item.id);
  if (pinned >= 0) score += 100 - pinned;
  if (item.coverImage) score += 5;
  switch (lens) {
    case 'Engineer':
      if (item.facets.includes('Code')) score += 20;
      break;
    case 'Client':
      if (item.facets.includes('Film') || item.facets.includes('Game')) score += 20;
      break;
    default:
      score += item.publishedAt ? Date.parse(item.publishedAt) / 1e13 : 0;
  }
  return score;
}

/** The items, the lead first. */
export function leadFirst(items: readonly WorkItemSummary[], showcase: readonly string[], lens: AudienceLens): WorkItemSummary[] {
  return [...items].sort((a, b) => rankWork(b, showcase, lens) - rankWork(a, showcase, lens));
}
