import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, firstValueFrom, map } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi, toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type SiteSettings = Schemas['SiteSettingsDto'];
export type SiteSettingsBody = Schemas['SiteSettingsRequest'];
export type PortfolioSeoBody = Schemas['PortfolioSeoRequest'];
export type WorkSeoBody = Schemas['SeoRequest'];
export type Section = Schemas['SectionDto'];
export type LayoutSpec = Schemas['LayoutSpecDto'];
export type MotionSpec = Schemas['MotionSpecDto'];
export type StyleSpec = Schemas['StyleSpecDto'];
export type CardSpec = Schemas['CardSpecDto'];
export type Redirect = Schemas['RedirectDto'];
/** A redirect a rename wrote: a piece's address (`WorkItem`, paths) or the portfolio's (`Portfolio`, slugs). */
export type SystemRedirect = Schemas['SystemRedirectDto'];
export type RedirectBody = Schemas['RedirectRequest'];
export type SpecPreset = Schemas['SpecPresetDto'];
export type SpecPresetBody = Schemas['SpecPresetRequest'];
export type Tag = Schemas['TagDto'];
/** One piece's address and search snippet, as the overview reads them. */
export interface WorkSnippet { id: string; slug: string; seo: Schemas['SeoDto']; }

/**
 * The owner's routes for the site as a whole: what it is called and what search engines are
 * told, its address, whether it is published, the order of its sections, the pieces Home leads
 * with, the redirects the owner wrote, the saved composition presets, and each piece's own
 * address and search snippet.
 *
 * Same shape as the admin's own client: one method per route, the cookie and the antiforgery
 * header left to Angular, every failure turned into the `ApiProblem` the screens read.
 */
@Injectable({ providedIn: 'root' })
export class SiteApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- settings -------------------------------------------------------------------------------

  /** Answers with defaults before anything has been saved, never 404. */
  settings(portfolioId: string): Observable<SiteSettings> {
    return this.http.get<SiteSettings>(`${this.base}/portfolios/${portfolioId}/site`).pipe(catchError(toProblem));
  }

  saveSettings(portfolioId: string, body: SiteSettingsBody): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/site`, body).pipe(catchError(toProblem));
  }

  // --- the portfolio --------------------------------------------------------------------------

  saveSeo(portfolioId: string, body: PortfolioSeoBody): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/seo`, body).pipe(catchError(toProblem));
  }

  /** A published portfolio's old slug is kept as a 301 to the new one; a draft's is not. */
  changeSlug(portfolioId: string, slug: string): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/slug`, { slug }).pipe(catchError(toProblem));
  }

  /** Replaced whole. A section sent without layout, motion, style or lens keeps the ones it had. */
  replaceSections(portfolioId: string, sections: Section[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/sections`, { sections }).pipe(catchError(toProblem));
  }
  /**
   * Takes one part of a section's composition off - layout, motion, style, lens or card - and the
   * section falls back to its kind's own. A whole-list save keeps a part it is not sent, so this
   * is the one way to remove one.
   */
  clearSectionPart(portfolioId: string, key: string, part: 'layout' | 'motion' | 'style' | 'lens' | 'card'): Observable<void> {
    return this.http.delete<void>(`${this.base}/portfolios/${portfolioId}/sections/${encodeURIComponent(key)}/${part}`).pipe(catchError(toProblem));
  }

  /** Copies a preset into the part of the section its kind names, checked as a section save is. */
  applyPreset(portfolioId: string, key: string, presetId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/portfolios/${portfolioId}/sections/${encodeURIComponent(key)}/preset`, { presetId }).pipe(catchError(toProblem));
  }


  /** At most four, no repeats; order is position. */
  setShowcase(portfolioId: string, workItemIds: string[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/showcase`, { workItemIds }).pipe(catchError(toProblem));
  }

  publish(portfolioId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/portfolios/${portfolioId}/publish`, {}).pipe(catchError(toProblem));
  }

  unpublish(portfolioId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/portfolios/${portfolioId}/unpublish`, {}).pipe(catchError(toProblem));
  }

  /** The tag names a Work section's filter can be narrowed by. */
  tags(): Observable<Tag[]> {
    return this.http.get<Tag[]>(`${this.base}/tags`).pipe(catchError(toProblem));
  }

  // --- redirects ------------------------------------------------------------------------------

  /** Least used first: the list exists to be pruned. */
  redirects(portfolioId: string): Observable<Redirect[]> {
    return this.http.get<Redirect[]>(`${this.base}/portfolios/${portfolioId}/redirects`).pipe(catchError(toProblem));
  }

  /** The redirects renames left behind - a piece's or the portfolio's address - read-only, newest first. */
  systemRedirects(portfolioId: string): Observable<SystemRedirect[]> {
    return this.http.get<SystemRedirect[]>(`${this.base}/portfolios/${portfolioId}/redirects/system`).pipe(catchError(toProblem));
  }

  createRedirect(portfolioId: string, body: RedirectBody): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/redirects`, body).pipe(catchError(toProblem));
  }

  /** The source path is fixed; only the destination and the status change. */
  updateRedirect(id: string, body: RedirectBody): Observable<void> {
    return this.http.put<void>(`${this.base}/redirects/${id}`, body).pipe(catchError(toProblem));
  }

  deleteRedirect(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/redirects/${id}`).pipe(catchError(toProblem));
  }

  // --- presets --------------------------------------------------------------------------------

  presets(portfolioId: string): Observable<SpecPreset[]> {
    return this.http.get<SpecPreset[]>(`${this.base}/portfolios/${portfolioId}/presets`).pipe(catchError(toProblem));
  }

  createPreset(portfolioId: string, body: SpecPresetBody): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/presets`, body).pipe(catchError(toProblem));
  }

  /** The kind is fixed once created; the name and the spec change. */
  updatePreset(id: string, body: SpecPresetBody): Observable<void> {
    return this.http.put<void>(`${this.base}/presets/${id}`, body).pipe(catchError(toProblem));
  }

  deletePreset(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/presets/${id}`).pipe(catchError(toProblem));
  }

  // --- a piece's own address and snippet ------------------------------------------------------

  /**
   * Every piece's slug and search snippet in one read. The work list does not carry a piece's
   * SEO and the API has no list that does, so this takes the work out of the portfolio's export -
   * one request instead of one per piece. When the API lists snippets itself, only this changes.
   */
  workSnippets(portfolioId: string): Observable<WorkSnippet[]> {
    return this.http.get<Schemas['PortfolioExportDto']>(`${this.base}/portfolios/${portfolioId}/export`).pipe(
      map(x => x.work.map(w => ({ id: w.id, slug: w.slug, seo: w.seo }))),
      catchError(toProblem)
    );
  }

  workSeo(workItemId: string, body: WorkSeoBody): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${workItemId}/seo`, body).pipe(catchError(toProblem));
  }

  /** A published piece's old slug answers 301 to the new one; a draft's is not kept. */
  workSlug(workItemId: string, slug: string): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${workItemId}/slug`, { slug }).pipe(catchError(toProblem));
  }
}

/** What a failed call says, for the line beside the control that made it. */
export function problemText(e: unknown): string {
  const p = (e ?? {}) as { detail?: string | null; title?: string };
  return p.detail || p.title || 'That did not go through.';
}

/** The domain's limits, so a form refuses what the API would. */
export const LIMITS = {
  siteName: 80,
  metaTitle: 70,
  metaDescription: 160,
  slugMin: 3,
  slugMax: 80,
  redirectPath: 300,
  presetName: 60,
  presetSpec: 20_000,
  showcase: 4,
  timeZone: 60
} as const;

/** The slug rule the API applies, so the owner sees the address it will actually store. */
export function normaliseSlug(raw: string): string {
  return raw.trim().toLowerCase()
    .replace(/[\s_]+/g, '-')
    .replace(/[^a-z0-9-]/g, '')
    .replace(/-{2,}/g, '-')
    .replace(/^-+|-+$/g, '');
}

/** Every piece the owner has, page after page: a picker that showed the first fifty would lie. */
export async function allWork(api: AdminApi, portfolioId: string): Promise<WorkItemSummary[]> {
  const items: WorkItemSummary[] = [];
  for (let page = 1; ; page++) {
    const p = await firstValueFrom(api.work(portfolioId, page, 50));
    items.push(...p.items);
    if (!p.hasNext || p.items.length === 0) return items;
  }
}
