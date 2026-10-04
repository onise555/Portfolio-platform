import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { API_ORIGIN } from '../core/api/api-origin';
import { ApiProblem, Block, Page, Profession, WorkItem, WorkItemSummary } from '../core/api/models';
import type { components } from '../core/api/schema';

type Schemas = components['schemas'];
export type CurrentUser = Schemas['CurrentUserDto'];
export type SignIn = Schemas['SignInRequest'];
export type PortfolioSummary = Schemas['PortfolioSummaryDto'];
export type PortfolioAdmin = Schemas['PortfolioAdminDto'];
export type CreateWork = Schemas['CreateWorkItemRequest'];
export type WorkBasics = Schemas['UpdateWorkBasicsRequest'];
export type MediaAsset = Schemas['MediaAssetDto'];
export type UpdateProfile = Schemas['UpdateProfileRequest'];
export type Discipline = Schemas['DisciplineDto'];
export type CopilotInsights = Schemas['CopilotInsightsDto'];
export type VisitSummary = Schemas['VisitSummaryDto'];
export type FeedbackAdmin = Schemas['FeedbackAdminDto'];

/**
 * The owner's side of the API - the routes behind the cookie.
 *
 * One method per owner route the admin uses, in the order the owner's day runs: sign in, see
 * the portfolio, list the work, open a piece, change it, give it a cover, publish it. The cookie
 * rides on the same origin (the dev proxy and the production reverse proxy both put the API
 * there), and the antiforgery token the API sets in `XSRF-TOKEN` goes back in `X-XSRF-TOKEN` by
 * Angular's own interceptor, which uses those exact names by default. Errors are the same
 * `ApiProblem` the public side uses: the stable `code` is what the screens branch on.
 */
@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- who ------------------------------------------------------------------------------------

  signIn(body: SignIn): Observable<CurrentUser> {
    return this.http.post<CurrentUser>(`${this.base}/auth/login`, body).pipe(catchError(toProblem));
  }

  me(): Observable<CurrentUser> {
    return this.http.get<CurrentUser>(`${this.base}/auth/me`).pipe(catchError(toProblem));
  }

  signOut(): Observable<void> {
    return this.http.post<void>(`${this.base}/auth/logout`, {}).pipe(catchError(toProblem));
  }

  // --- the portfolio --------------------------------------------------------------------------

  portfolios(): Observable<PortfolioSummary[]> {
    return this.http.get<PortfolioSummary[]>(`${this.base}/portfolios`).pipe(catchError(toProblem));
  }

  portfolio(id: string): Observable<PortfolioAdmin> {
    return this.http.get<PortfolioAdmin>(`${this.base}/portfolios/${id}`).pipe(catchError(toProblem));
  }

  updateProfile(id: string, body: UpdateProfile): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${id}/profile`, body).pipe(catchError(toProblem));
  }

  updateProfessions(id: string, entries: Profession[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${id}/professions`, { entries }).pipe(catchError(toProblem));
  }

  disciplines(): Observable<Discipline[]> {
    return this.http.get<Discipline[]>(`${this.base}/disciplines`).pipe(catchError(toProblem));
  }

  // --- the overview ---------------------------------------------------------------------------

  /** SPEC 16.3: this week against last, and what is worth attention. */
  insights(portfolioId: string, days?: number): Observable<CopilotInsights> {
    const params = days ? new HttpParams().set('days', days) : undefined;
    return this.http.get<CopilotInsights>(`${this.base}/portfolios/${portfolioId}/copilot/insights`, { params }).pipe(catchError(toProblem));
  }

  /** The last `days` from the daily rollups: totals, top lists, a per-day series. */
  visitSummary(portfolioId: string, days = 7): Observable<VisitSummary> {
    const params = new HttpParams().set('days', days);
    return this.http.get<VisitSummary>(`${this.base}/portfolios/${portfolioId}/visits/summary`, { params }).pipe(catchError(toProblem));
  }

  /** The moderation queue is `status=Pending`; one row is enough to learn the count. */
  feedback(portfolioId: string, status: string, page = 1, size = 20): Observable<Page<FeedbackAdmin>> {
    const params = new HttpParams().set('status', status).set('page', page).set('size', size);
    return this.http.get<Page<FeedbackAdmin>>(`${this.base}/portfolios/${portfolioId}/feedback`, { params }).pipe(catchError(toProblem));
  }

  // --- the work -------------------------------------------------------------------------------

  work(portfolioId: string, page = 1, size = 50): Observable<Page<WorkItemSummary>> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.http.get<Page<WorkItemSummary>>(`${this.base}/portfolios/${portfolioId}/work`, { params }).pipe(catchError(toProblem));
  }

  workItem(id: string): Observable<WorkItem> {
    return this.http.get<WorkItem>(`${this.base}/work/${id}`).pipe(catchError(toProblem));
  }

  createWork(portfolioId: string, body: CreateWork): Observable<WorkItem> {
    return this.http.post<WorkItem>(`${this.base}/portfolios/${portfolioId}/work`, body).pipe(catchError(toProblem));
  }

  updateBasics(id: string, body: WorkBasics): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${id}`, body).pipe(catchError(toProblem));
  }

  setDisciplines(id: string, disciplineIds: string[]): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${id}/disciplines`, { disciplineIds }).pipe(catchError(toProblem));
  }

  /** Order comes from array position, so reordering is a re-send. Returns the block count. */
  replaceBlocks(id: string, blocks: Block[]): Observable<number> {
    return this.http.put<number>(`${this.base}/work/${id}/blocks`, { blocks }).pipe(catchError(toProblem));
  }

  setCover(id: string, mediaId: string): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${id}/cover`, { mediaId }).pipe(catchError(toProblem));
  }

  publish(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/publish`, {}).pipe(catchError(toProblem));
  }

  unpublish(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/unpublish`, {}).pipe(catchError(toProblem));
  }

  archive(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/archive`, {}).pipe(catchError(toProblem));
  }

  // --- media ----------------------------------------------------------------------------------

  /** The type is read from the file's own bytes on the server, never from its name. */
  upload(file: File, altText: string): Observable<MediaAsset> {
    const form = new FormData();
    form.append('file', file, file.name);
    if (altText) form.append('altText', altText);
    return this.http.post<MediaAsset>(`${this.base}/media/upload`, form).pipe(catchError(toProblem));
  }

  media(page = 1, size = 60): Observable<Page<MediaAsset>> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.http.get<Page<MediaAsset>>(`${this.base}/media`, { params }).pipe(catchError(toProblem));
  }

  /** The alt text is the one thing an image cannot be without; this is where it is corrected. */
  updateMedia(id: string, altText: string): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${id}`, { altText }).pipe(catchError(toProblem));
  }

  /** Where the subject is, 0..1 each way, so a crop keeps it. */
  setFraming(id: string, focalX: number, focalY: number): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${id}/framing`, { focalX, focalY }).pipe(catchError(toProblem));
  }

  /** A proposed sentence for the owner to correct. Empty when no model is configured. */
  suggestAlt(id: string): Observable<{ text?: string | null }> {
    return this.http.get<{ text?: string | null }>(`${this.base}/media/${id}/alt-text/suggestion`).pipe(catchError(toProblem));
  }

  /** Refused with a count while anything still refers to it (409). */
  deleteMedia(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/media/${id}`).pipe(catchError(toProblem));
  }

  /** An asset's address, from its storage key. */
  mediaUrl(storageKey: string): string {
    return storageKey.startsWith('/') ? storageKey : `/media/${storageKey}`;
  }
}

function toProblem(error: HttpErrorResponse) {
  const body = (error.error ?? {}) as Partial<ApiProblem> & { title?: string };
  const problem: ApiProblem = {
    status: error.status,
    title: body.title ?? error.statusText ?? 'Request failed',
    detail: body.detail ?? null,
    code: body.code ?? (error.status === 0 ? 'network.unavailable' : error.status === 401 ? 'auth.required' : `http.${error.status}`),
    traceId: body.traceId
  };
  return throwError(() => problem);
}
