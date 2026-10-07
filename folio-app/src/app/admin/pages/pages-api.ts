import { HttpClient, HttpHeaders } from '@angular/common/http';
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
export type ProfileTranslationRead = Schemas['ProfileTranslationDto'];
export type PageTranslationRead = Schemas['PageTranslationDto'];
export type ThreadTranslationRead = Schemas['ThreadTranslationDto'];
export type WorkTranslationRead = Schemas['WorkTranslationDto'];

/** A read whose version a later write must name. */
export interface Versioned<T> { value: T; etag: string | null; }

/** Everything the owner's pages, threads and translations screens read, from one call. */
export interface OwnerContent {
  portfolio: PortfolioAdmin;
  pages: OwnerPage[];
  threads: Thread[];
  work: OwnerWork[];
}

/**
 * What each page kind is called on screen. The kinds themselves are the domain's, read from
 * `/public/enums` (`AdminEnums.values('PageKind', …)`); this only names them. Fixed at creation:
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
 * Pages and throughlines are read through their owner routes, drafts included: the list, and
 * one at a time. A page's read answers its version in the ETag and `updatePage` sends it back as
 * `If-Match`, so a save made over somebody else's newer one is refused rather than overwriting
 * it. What is already written in another language is read from each item's own translations
 * route. `content()` - the portfolio export - remains for the one screen that shows everything
 * at once, the translations overview.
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

  /** Every page, drafts included, in the owner's order. */
  pages(portfolioId: string): Observable<OwnerPage[]> {
    return this.http.get<OwnerPage[]>(`${this.base}/portfolios/${portfolioId}/pages`).pipe(catchError(toProblem));
  }

  /** One page and its version, which `updatePage` sends back. */
  page(id: string): Observable<Versioned<OwnerPage>> {
    return this.http.get<OwnerPage>(`${this.base}/pages/${id}`, { observe: 'response' }).pipe(
      map(r => ({ value: r.body as OwnerPage, etag: r.headers.get('ETag') })),
      catchError(toProblem)
    );
  }

  pageTranslations(id: string): Observable<PageTranslationRead[]> {
    return this.http.get<PageTranslationRead[]>(`${this.base}/pages/${id}/translations`).pipe(catchError(toProblem));
  }

  /** Answers the new page's id. */
  createPage(portfolioId: string, body: CreatePage): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/pages`, body).pipe(catchError(toProblem));
  }

  /** Refused with a precondition failure when the page changed since `etag` was read. */
  updatePage(id: string, body: UpdatePage, etag: string | null): Observable<void> {
    const headers = new HttpHeaders({ 'If-Match': etag ?? '*' });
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

  /** Every throughline, its evidence as cards, drafts included. */
  threads(portfolioId: string): Observable<Thread[]> {
    return this.http.get<Thread[]>(`${this.base}/portfolios/${portfolioId}/threads`).pipe(catchError(toProblem));
  }

  thread(id: string): Observable<Thread> {
    return this.http.get<Thread>(`${this.base}/threads/${id}`).pipe(catchError(toProblem));
  }

  threadTranslations(id: string): Observable<ThreadTranslationRead[]> {
    return this.http.get<ThreadTranslationRead[]>(`${this.base}/threads/${id}/translations`).pipe(catchError(toProblem));
  }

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

  profileTranslations(portfolioId: string): Observable<ProfileTranslationRead[]> {
    return this.http.get<ProfileTranslationRead[]>(`${this.base}/portfolios/${portfolioId}/translations`).pipe(catchError(toProblem));
  }

  workTranslations(workItemId: string): Observable<WorkTranslationRead[]> {
    return this.http.get<WorkTranslationRead[]>(`${this.base}/work/${workItemId}/translations`).pipe(catchError(toProblem));
  }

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
