import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { API_ORIGIN } from './api-origin';
import {
  ApiProblem, Architecture, AudienceLens, Cv, CvRequest, CursorPage, Feedback, FeedbackSubmission, OwnerPage,
  Page, PageSummary, Panel, Playable, PortfolioAward, PublicPortfolio, Redirect, RelatedWork, SearchHit,
  ShareLinkOpened, SystemNote, Thread, Vocabulary, WorkItem, WorkItemSummary
} from './models';

/**
 * The only place that knows the API exists.
 *
 * The origin is resolved here rather than in an HTTP interceptor. One indirection fewer, and all
 * of the behaviour visible in three lines: the browser gets a relative path — which is what lets
 * the SameSite=Strict auth cookie reach the API — and the server gets an absolute one, because a
 * server-side render has no origin to be relative to.
 *
 * Errors are normalised into ApiProblem so no component ever inspects an HTTP status. The
 * server's stable `code` is what the UI branches on and what translation files key off, so
 * `portfolio.not_found` reads correctly in both languages without a second mapping.
 *
 * One method per public route the pages consume. FRONTEND-DESIGN §18 control 2 (route coverage)
 * reads this file: a public route with no method here is a route no page can reach.
 */
@Injectable({ providedIn: 'root' })
export class PortfolioApi {
  private readonly http = inject(HttpClient);
  // /api/v1, not /api. Every route this file calls is versioned, and the version was missing
  // here - so the first request the application ever made answered 404, and would have gone on
  // answering 404 for every page. Found by running it rather than by reading it.
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1/public/portfolios`;

  portfolio(slug: string): Observable<PublicPortfolio> {
    return this.get<PublicPortfolio>(`${this.base}/${slug}`);
  }

  // --- share links: the whole portfolio, tailored for whoever was sent the token ------------------

  /**
   * The API's share routes live under `/api/v1/public/share/{token}`, beside every other public
   * read, so the browser reaches them through the same `/api` the rest of the site uses and no
   * proxy has to rewrite anything. `/s/{token}` is the page, the address the owner sends. (The
   * API still answers `/s/{token}` with JSON for links sent before the page existed; nothing
   * here calls it.)
   */
  private readonly share = `${this.origin}/api/v1/public/share`;

  /** Opens the link: records a view, says which lens and which pieces it leads with. 410 when gone. */
  shareOpen(token: string): Observable<ShareLinkOpened> {
    return this.get<ShareLinkOpened>(`${this.share}/${token}`);
  }

  /** The same DTO as Home, with the link's lens and filter applied and its own headline and bio. */
  sharePortfolio(token: string): Observable<PublicPortfolio> {
    return this.get<PublicPortfolio>(`${this.share}/${token}/portfolio`);
  }

  /** What this link may reach - drafts included only when it says so. */
  shareWork(token: string): Observable<WorkItemSummary[]> {
    return this.get<WorkItemSummary[]>(`${this.share}/${token}/work`);
  }

  shareWorkItem(token: string, workSlug: string): Observable<WorkItem> {
    return this.get<WorkItem>(`${this.share}/${token}/work/${workSlug}`);
  }

  /** The backend describing itself: layers, enforced rules, the suites and their counts. */
  architecture(): Observable<Architecture> {
    return this.get<Architecture>(`${this.origin}/api/v1/public/architecture`);
  }

  /** Disciplines, technologies, tools and tags by id - the names behind every `*Ids` field. */
  vocabulary(): Observable<Vocabulary> {
    return this.get<Vocabulary>(`${this.origin}/api/v1/public/vocabulary`);
  }

  /**
   * The list, filtered the way a section's `filter` or the index's chips ask. Comma-joined ids
   * and facet names, as the route reads them. The first version of this sent `filter=All`, a
   * parameter the route does not have; query strings are not refused the way JSON members are,
   * so it was ignored for as long as it existed.
   */
  work(slug: string, filter: WorkQuery = {}, page = 1, size = 12): Observable<Page<WorkItemSummary>> {
    const params = withFilter(new HttpParams().set('page', page).set('size', size), filter);
    return this.get<Page<WorkItemSummary>>(`${this.base}/${slug}/work`, params);
  }

  workAfter(slug: string, cursor: string | null, filter: WorkQuery = {}, size = 12): Observable<CursorPage<WorkItemSummary>> {
    let params = withFilter(new HttpParams().set('size', size), filter);
    if (cursor) params = params.set('cursor', cursor);
    return this.get<CursorPage<WorkItemSummary>>(`${this.base}/${slug}/work/cursor`, params);
  }

  workItem(slug: string, workSlug: string, language?: string): Observable<WorkItem> {
    const params = language ? new HttpParams().set('lang', language) : undefined;
    return this.get<WorkItem>(`${this.base}/${slug}/work/${workSlug}`, params);
  }

  related(slug: string, workSlug: string, limit = 3): Observable<RelatedWork[]> {
    return this.get<RelatedWork[]>(`${this.base}/${slug}/work/${workSlug}/related`, new HttpParams().set('limit', limit));
  }

  panels(slug: string, workSlug: string, page = 1, size = 24): Observable<Page<Panel>> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.get<Page<Panel>>(`${this.base}/${slug}/work/${workSlug}/panels`, params);
  }

  systems(slug: string, workSlug: string): Observable<SystemNote[]> {
    return this.get<SystemNote[]>(`${this.base}/${slug}/work/${workSlug}/systems`);
  }

  play(slug: string, workSlug: string): Observable<Playable> {
    return this.get<Playable>(`${this.base}/${slug}/work/${workSlug}/play`);
  }

  awards(slug: string): Observable<PortfolioAward[]> {
    return this.get<PortfolioAward[]>(`${this.base}/${slug}/awards`);
  }

  feedback(slug: string, page = 1, size = 20): Observable<Page<Feedback>> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.get<Page<Feedback>>(`${this.base}/${slug}/feedback`, params);
  }

  pages(slug: string): Observable<PageSummary[]> {
    return this.get<PageSummary[]>(`${this.base}/${slug}/pages`);
  }

  page(slug: string, pageSlug: string): Observable<OwnerPage> {
    return this.get<OwnerPage>(`${this.base}/${slug}/pages/${pageSlug}`);
  }

  threads(slug: string): Observable<Thread[]> {
    return this.get<Thread[]>(`${this.base}/${slug}/threads`);
  }

  thread(slug: string, threadSlug: string): Observable<Thread> {
    return this.get<Thread>(`${this.base}/${slug}/threads/${threadSlug}`);
  }

  cv(slug: string, lens: AudienceLens, focus?: string): Observable<Cv> {
    let params = new HttpParams().set('lens', lens);
    if (focus) params = params.set('focus', focus);
    return this.get<Cv>(`${this.base}/${slug}/cv`, params);
  }

  search(slug: string, query: string, page = 1, size = 10): Observable<Page<SearchHit>> {
    const params = new HttpParams().set('q', query).set('page', page).set('size', size);
    return this.get<Page<SearchHit>>(`${this.base}/${slug}/search`, params);
  }

  /**
   * Asked on a miss: where the owner said an old address should now go. Counts the hit, so it is
   * asked once per miss - by the server render when there is one, which turns the answer into a
   * real 301 or 302.
   */
  resolveRedirect(slug: string, from: string): Observable<Redirect> {
    return this.get<Redirect>(`${this.base}/${slug}/redirects/resolve`, new HttpParams().set('from', from));
  }

  /**
   * The schema.org graph - the person and the published work - as the JSON-LD the head carries.
   * Text rather than JSON: it goes into a script element as it came, after one origin swap.
   */
  structuredData(slug: string): Observable<string> {
    // Not through the transfer cache: only the server render asks, and the browser would otherwise
    // be sent the whole graph a second time inside the page's state.
    return this.http.get(`${this.base}/${slug}/structured-data.json`, { responseType: 'text', transferCache: false })
      .pipe(catchError(toProblem));
  }

  /**
   * An address a browser can fetch. Always relative: the bytes are fetched by the visitor's
   * browser, never by the render, and the API sends Cross-Origin-Resource-Policy: same-origin -
   * so the first version, which prefixed the server's origin during SSR, produced HTML whose
   * every picture the browser refused to load.
   */
  mediaUrl(path: string): string {
    return path;
  }

  /** A reader's note or testimonial. 201; the owner's policy decides whether it is ever shown. */
  submitFeedback(portfolioId: string, body: FeedbackSubmission): Observable<void> {
    return this.http.post<void>(`${this.base}/${portfolioId}/feedback`, body).pipe(catchError(toProblem));
  }

  /** "Send me the CV": 202, the document goes by mail once the owner's side has produced it. */
  requestCv(slug: string, body: CvRequest): Observable<void> {
    return this.http.post<void>(`${this.base}/${slug}/cv/request`, body).pipe(catchError(toProblem));
  }

  private get<T>(url: string, params?: HttpParams): Observable<T> {
    return this.http.get<T>(url, { params }).pipe(catchError(toProblem));
  }
}

/** What `/work` can be narrowed by. Mirrors `WorkFilterDto` on a section. */
export interface WorkQuery {
  facets?: readonly string[] | null;
  disciplineIds?: readonly string[] | null;
  tagIds?: readonly string[] | null;
}

function withFilter(params: HttpParams, filter: WorkQuery): HttpParams {
  if (filter.facets?.length) params = params.set('facets', filter.facets.join(','));
  if (filter.disciplineIds?.length) params = params.set('disciplines', filter.disciplineIds.join(','));
  if (filter.tagIds?.length) params = params.set('tags', filter.tagIds.join(','));
  return params;
}

function toProblem(error: HttpErrorResponse) {
  const problem: ApiProblem = {
    status: error.status,
    title: error.error?.title ?? 'Request failed',
    detail: error.error?.detail ?? error.message ?? null,
    code: error.error?.code ?? 'network.unavailable',
    traceId: error.error?.traceId
  };

  return throwError(() => problem);
}
