import { firstValueFrom } from 'rxjs';
import type { ApiProblem } from '../../core/api/models';
import type { AdminApi } from '../admin-api';
import { normaliseSlug, type SiteApi } from '../site/site-api';
import { Drafts, kindOf, toPayload } from './facets/facets-editor';
import { FacetsApi, payloadKey } from './facets/facets-api';
import type { WorkApi } from './work-api';

/**
 * A new draft made from an existing piece: its basics and practices, its cover, its blocks, its
 * kinds of work, its tags, its layout and its search text - everything that describes the work,
 * so a second piece of the same shape starts filled in. Its awards, translations, revisions and
 * place on the front page are not copied: those belong to the piece they were given to.
 *
 * The API has no copy route, so this is the calls the editor makes, in order. The address is the
 * original's with "-copy", numbered if that is taken. Answers the new piece's id and what could
 * not be copied, if anything did not go through after the piece itself was made.
 */
export async function duplicateWork(
  apis: { admin: AdminApi; work: WorkApi; facets: FacetsApi; site: SiteApi },
  portfolioId: string,
  sourceId: string
): Promise<{ id: string; missed: string[] }> {
  const { value: w } = await firstValueFrom(apis.work.item(sourceId));
  const base = normaliseSlug(`${w.slug}-copy`).slice(0, 72);
  let created: { id: string } | null = null;
  for (let n = 1; !created && n <= 9; n++) {
    try {
      created = await firstValueFrom(apis.admin.createWork(portfolioId, {
        title: `${w.title} (copy)`.slice(0, 120), summary: w.summary, slug: n === 1 ? base : `${base}-${n}`,
        start: w.start.slice(0, 10), end: w.end?.slice(0, 10) ?? null, disciplineIds: w.disciplineIds
      }));
    } catch (e) {
      if ((e as ApiProblem).code !== 'work.slug_taken') throw e;
    }
  }
  if (!created) throw { title: 'Every "-copy" address for this piece is taken. Rename one of the copies first.' };
  const id = created.id;
  const missed: string[] = [];
  const attempt = async (what: string, call: () => Promise<unknown>) => { try { await call(); } catch { missed.push(what); } };

  if (w.blocks.length) await attempt('the content', () => firstValueFrom(apis.admin.replaceBlocks(id, w.blocks.map(b => { const c = { ...b }; delete c.id; return c; }))));
  if (w.coverImageId) await attempt('the cover', () => firstValueFrom(apis.admin.setCover(id, w.coverImageId as string)));
  if (w.tagIds.length) await attempt('the tags', () => firstValueFrom(apis.work.setTags(id, w.tagIds)));
  for (const f of w.facets) {
    const k = kindOf(f.type);
    if (!k) continue;
    const built = toPayload(k, structuredClone(f[payloadKey(k)]) as NonNullable<Drafts[typeof k]>);
    if ('facet' in built) await attempt(`the ${k.toLowerCase()} details`, () => firstValueFrom(apis.facets.set(id, built.facet)));
  }
  if (w.customLayout) await attempt('the layout', () => firstValueFrom(apis.work.setLayout(id, w.customLayout ?? null)));
  if (w.seo.metaTitle || w.seo.metaDescription || w.seo.ogImageId) {
    await attempt('the search text', () => firstValueFrom(apis.site.workSeo(id, { metaTitle: w.seo.metaTitle ?? null, metaDescription: w.seo.metaDescription ?? null, ogImageId: w.seo.ogImageId ?? null })));
  }
  return { id, missed };
}
