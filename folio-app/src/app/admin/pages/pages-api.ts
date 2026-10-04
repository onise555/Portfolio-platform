import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type Block = Schemas['BlockDto'];
export type Metric = Schemas['MetricDto'];
export type OwnerPage = Schemas['PageDto'];
export type CreatePage = Schemas['PageRequest'];
export type UpdatePage = Schemas['UpdatePageRequest'];
export type Thread = Schemas['ThreadDto'];
export type ThreadEvidence = Schemas['ThreadEvidenceDto'];
export type ThreadWrite = Schemas['ThreadRequest'];
export type OwnerWork = Schemas['WorkItemDto'];
export type PortfolioAdmin = Schemas['PortfolioAdminDto'];
export type PublicPortfolio = Schemas['PortfolioPublicDto'];
export type ProfileTranslation = Schemas['ProfileTranslationRequest'];
export type PageTranslation = Schemas['PageTranslationRequest'];
export type ThreadTranslation = Schemas['ThreadTranslationRequest'];
export type WorkTranslation = Schemas['TranslationRequest'];

/** Everything the owner's pages, threads and translations screens read, from one call. */
export interface OwnerContent {
  portfolio: PortfolioAdmin;
  pages: OwnerPage[];
  threads: Thread[];
  work: OwnerWork[];
}

/**
 * The languages a translation may be written in, mirroring `Translation.Supported` in the
 * domain. The API exposes no list of them, so this is the one place the client repeats it; the
 * server still refuses anything else with `translation.language`.
 */
export const SUPPORTED_LANGUAGES: readonly { code: string; name: string }[] = [
  { code: 'en', name: 'English' },
  { code: 'ka', name: 'Georgian' }
];

/**
 * The kinds a page can be created as, mirroring `PageKind` in the domain. Fixed at creation:
 * the update request has no kind, so a privacy notice stays a privacy notice.
 */
export const PAGE_KINDS: readonly { value: string; name: string }[] = [
  { value: 'Custom', name: 'Custom page' },
  { value: 'Privacy', name: 'Privacy notice' },
  { value: 'Imprint', name: 'Imprint' },
  { value: 'Uses', name: 'Uses' },
  { value: 'Now', name: 'Now' }
];

/**
 * The owner's standing pages, throughlines and translations - the content that is not a piece
 * of work.
 *
 * The API has no owner-side list or read for pages or threads: the only owner route that
 * returns drafts is the portfolio export, so `content()` reads that and keeps the four parts the
 * screens need. The public reads below are used for one thing only - to show a translation that
 * already exists, because no owner route returns one either.
 *
 * `updatePage` sends `If-Match: *`. The route demands a version and no owner read of a page
 * emits one, so the wildcard is the only value a client can send; it is the documented
 * "overwrite whatever is there" opt-out, and it stays until the API offers a page read with an
 * ETag.
 */
@Injectable({ providedIn: 'root' })
export class PagesApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- reading ---------------------------------------------------------------------------------

  content(portfolioId: string): Observable<OwnerContent> {
    return this.http.get<Schemas['PortfolioExportDto']>(`${this.base}/portfolios/${portfolioId}/export`).pipe(
      map(x => ({ portfolio: x.portfolio, pages: x.pages, threads: x.threads, work: x.work })),
      catchError(toProblem)
    );
  }

  // --- pages -----------------------------------------------------------------------------------

  /** Answers the new page's id. */
  createPage(portfolioId: string, body: CreatePage): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/pages`, body).pipe(catchError(toProblem));
  }

  updatePage(id: string, body: UpdatePage): Observable<void> {
    const headers = new HttpHeaders({ 'If-Match': '*' });
    return this.http.put<void>(`${this.base}/pages/${id}`, body, { headers }).pipe(catchError(toProblem));
  }

  /** The whole body, in order. Answers the block count. */
  replacePageBlocks(id: string, blocks: Block[]): Observable<number> {
    return this.http.put<number>(`${this.base}/pages/${id}/blocks`, { blocks }).pipe(catchError(toProblem));
  }

  publishPage(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/pages/${id}/publish`, {}).pipe(catchError(toProblem));
  }

  unpublishPage(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/pages/${id}/unpublish`, {}).pipe(catchError(toProblem));
  }

  deletePage(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/pages/${id}`).pipe(catchError(toProblem));
  }

  // --- threads ---------------------------------------------------------------------------------

  /** Answers the new thread's id. Refused as thread.single_discipline under two practices. */
  createThread(portfolioId: string, body: ThreadWrite): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/threads`, body).pipe(catchError(toProblem));
  }

  /** The whole thread, evidence included. */
  updateThread(id: string, body: ThreadWrite): Observable<void> {
    return this.http.put<void>(`${this.base}/threads/${id}`, body).pipe(catchError(toProblem));
  }

  deleteThread(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/threads/${id}`).pipe(catchError(toProblem));
  }

  // --- translations ----------------------------------------------------------------------------

  setProfileTranslation(portfolioId: string, language: string, body: ProfileTranslation): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/translations/${language}`, body).pipe(catchError(toProblem));
  }

  removeProfileTranslation(portfolioId: string, language: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/portfolios/${portfolioId}/translations/${language}`).pipe(catchError(toProblem));
  }

  setPageTranslation(pageId: string, language: string, body: PageTranslation): Observable<void> {
    return this.http.put<void>(`${this.base}/pages/${pageId}/translations/${language}`, body).pipe(catchError(toProblem));
  }

  removePageTranslation(pageId: string, language: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/pages/${pageId}/translations/${language}`).pipe(catchError(toProblem));
  }

  setThreadTranslation(threadId: string, language: string, body: ThreadTranslation): Observable<void> {
    return this.http.put<void>(`${this.base}/threads/${threadId}/translations/${language}`, body).pipe(catchError(toProblem));
  }

  removeThreadTranslation(threadId: string, language: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/threads/${threadId}/translations/${language}`).pipe(catchError(toProblem));
  }

  setWorkTranslation(workItemId: string, language: string, body: WorkTranslation): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${workItemId}/translations/${language}`, body).pipe(catchError(toProblem));
  }

  removeWorkTranslation(workItemId: string, language: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/work/${workItemId}/translations/${language}`).pipe(catchError(toProblem));
  }

  // --- what the public site shows in a language (published content only) ----------------------

  publicPortfolio(slug: string, lang: string): Observable<PublicPortfolio> {
    return this.http.get<PublicPortfolio>(`${this.base}/public/portfolios/${slug}`, { params: this.lang(lang) }).pipe(catchError(toProblem));
  }

  publicPage(portfolioSlug: string, pageSlug: string, lang: string): Observable<OwnerPage> {
    return this.http.get<OwnerPage>(`${this.base}/public/portfolios/${portfolioSlug}/pages/${pageSlug}`, { params: this.lang(lang) }).pipe(catchError(toProblem));
  }

  publicThread(portfolioSlug: string, threadSlug: string, lang: string): Observable<Thread> {
    return this.http.get<Thread>(`${this.base}/public/portfolios/${portfolioSlug}/threads/${threadSlug}`, { params: this.lang(lang) }).pipe(catchError(toProblem));
  }

  publicWork(portfolioSlug: string, workSlug: string, lang: string): Observable<OwnerWork> {
    return this.http.get<OwnerWork>(`${this.base}/public/portfolios/${portfolioSlug}/work/${workSlug}`, { params: this.lang(lang) }).pipe(catchError(toProblem));
  }

  private lang(lang: string): HttpParams {
    return new HttpParams().set('lang', lang);
  }
}

/** A short line naming a block, for lists and pickers: its kind and its first words. */
export function blockGist(b: Block): string {
  const kind = kindName(b.type);
  const text = b.markdown ?? b.title ?? b.caption ?? b.code ?? b.url ?? (b.steps ?? [])[0] ?? '';
  const words = text.replace(/[#*_`>\[\]()]/g, '').replace(/\s+/g, ' ').trim();
  return words ? `${kind}: ${words.length > 60 ? words.slice(0, 60) + '…' : words}` : kind;
}

const KIND_NAMES: Record<string, string> = {
  richtext: 'Text', media: 'Picture or film', code: 'Code', metrics: 'Numbers', decision: 'Decision',
  embed: 'Embed', diagram: 'Diagram', comparison: 'Before and after'
};

export function kindName(type: string): string {
  return KIND_NAMES[type.toLowerCase()] ?? type;
}
