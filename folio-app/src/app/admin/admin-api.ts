import { HttpClient, HttpParams } from '@angular/common/http';
import { tooManyForOwner } from '../core/api/retry-after';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, from, throwError } from 'rxjs';
import { firstValueFrom } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { API_ORIGIN } from '../core/api/api-origin';
import { ApiProblem, Block, Page, Profession, WorkItem, WorkItemSummary } from '../core/api/models';
import type { components } from '../core/api/schema';

type Schemas = components['schemas'];
export type CurrentUser = Schemas['CurrentUserDto'];
export type SignIn = Schemas['SignInRequest'];
export type PortfolioSummary = Schemas['PortfolioSummaryDto'];
export type PortfolioAdmin = Schemas['PortfolioAdminDto'];
export type CvSettings = Schemas['CvSettingsDto'];
export type CvLensSettings = Schemas['CvLensSettingsRequest'];
export type CvSectionSetting = Schemas['CvSectionSettingDto'];
type MediaUploadReceipt = Schemas['MediaUploadDto'];
export type CreateWork = Schemas['CreateWorkItemRequest'];
export type WorkBasics = Schemas['UpdateWorkBasicsRequest'];
export type MediaAsset = Schemas['MediaAssetDto'];
export type UpdateProfile = Schemas['UpdateProfileRequest'];
export type Discipline = Schemas['DisciplineDto'];
export type OwnerCounts = Schemas['OwnerCountsDto'];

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

  /** Every lens's CV, shaped or default, so the screen has no empty tab. */
  cvSettings(id: string): Observable<CvSettings> {
    return this.http.get<CvSettings>(`${this.base}/portfolios/${id}/cv-settings`).pipe(catchError(toProblem));
  }

  /** One lens's CV: headline, the parts in print order, the pieces put forward (picked, never typed), the PDF on the first answer. */
  updateCvSettings(id: string, lens: string, body: CvLensSettings): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${id}/cv-settings/${lens}`, body).pipe(catchError(toProblem));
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

  /** The numbers beside the sidebar's entries, in one read: pieces, files, pages, waiting feedback, live links, parked deliveries (null unless an administrator asks). */
  counts(portfolioId: string): Observable<OwnerCounts> {
    return this.http.get<OwnerCounts>(`${this.base}/portfolios/${portfolioId}/counts`).pipe(catchError(toProblem));
  }

  // --- the work -------------------------------------------------------------------------------

  /**
   * Every piece, drafts included, narrowed when asked: one `state` (Draft, Published, Archived),
   * words the title or summary contains (`q`), and facet kinds.
   */
  work(portfolioId: string, page = 1, size = 50, filter: { state?: string | null; q?: string | null; facets?: readonly string[] | null } = {}): Observable<Page<WorkItemSummary>> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter.state) params = params.set('state', filter.state);
    if (filter.q?.trim()) params = params.set('q', filter.q.trim());
    if (filter.facets?.length) params = params.set('facets', filter.facets.join(','));
    return this.http.get<Page<WorkItemSummary>>(`${this.base}/portfolios/${portfolioId}/work`, { params }).pipe(catchError(toProblem));
  }

  workItem(id: string): Observable<WorkItem> {
    return this.http.get<WorkItem>(`${this.base}/work/${id}`).pipe(catchError(toProblem));
  }

  /** Answers the new piece's id (201, Location /api/v1/work/{id}); the piece itself is read after. */
  createWork(portfolioId: string, body: CreateWork): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/work`, body).pipe(catchError(toProblem));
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

  /** docs/ROLES.md: a draft handed over to the owner ("ready to publish"), and taken back. */
  markReady(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/ready`, {}).pipe(catchError(toProblem));
  }

  clearReady(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/work/${id}/ready`).pipe(catchError(toProblem));
  }

  unpublish(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/unpublish`, {}).pipe(catchError(toProblem));
  }

  archive(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/archive`, {}).pipe(catchError(toProblem));
  }

  // --- media ----------------------------------------------------------------------------------

  /**
   * The type is read from the file's own bytes on the server, never from its name. A file over
   * 20 MB goes up in parts - one request carries 25 MB at most - and is assembled on the server
   * through the same door; `onProgress` hears each part land.
   */
  upload(file: File, altText: string, onProgress?: (done: number, total: number) => void): Observable<MediaAsset> {
    if (file.size > 20 * 1024 * 1024) return from(this.uploadInParts(file, altText, onProgress));
    const form = new FormData();
    form.append('file', file, file.name);
    if (altText) form.append('altText', altText);
    return this.http.post<MediaAsset>(`${this.base}/media/upload`, form).pipe(catchError(toProblem));
  }

  private async uploadInParts(file: File, altText: string, onProgress?: (done: number, total: number) => void): Promise<MediaAsset> {
    const receipt = await firstValueFrom(this.http.post<MediaUploadReceipt>(`${this.base}/media/uploads`,
      { fileName: file.name, totalBytes: file.size, partBytes: null }).pipe(catchError(toProblem)));
    const url = `${this.base}/media/uploads/${receipt.id}`;
    const send = (index: number) => firstValueFrom(this.http.put<MediaUploadReceipt>(`${url}/parts/${index}`,
      file.slice(index * receipt.partBytes, Math.min(file.size, (index + 1) * receipt.partBytes)),
      { headers: { 'Content-Type': 'application/octet-stream' } }).pipe(catchError(toProblem)));
    try {
      let done = 0;
      for (let index = 0; index < receipt.partCount; index++) {
        await this.withRetry(() => send(index));
        onProgress?.(++done, receipt.partCount);
      }
      // A part the server did not keep (a dropped connection that still answered) is sent again:
      // the receipt says which parts arrived, so the upload resumes rather than starting over.
      for (let round = 0; round < 2; round++) {
        const held = await firstValueFrom(this.http.get<MediaUploadReceipt>(url).pipe(catchError(toProblem)));
        const missing = Array.from({ length: receipt.partCount }, (_, i) => i).filter(i => !held.received.includes(i));
        if (!missing.length) break;
        for (const index of missing) await this.withRetry(() => send(index));
      }
      return await firstValueFrom(this.http.post<MediaAsset>(`${url}/complete`, { altText: altText || null })
        .pipe(catchError(toProblem)));
    } catch (e) {
      // Nothing on this page can resume an upload once this call gives up, so its parts are
      // discarded now rather than held for a day; a refusal of the whole is still the caller's.
      firstValueFrom(this.http.delete<void>(url).pipe(catchError(toProblem))).catch(() => { /* it expires on its own */ });
      throw e;
    }
  }

  /** One part, tried up to three times, a second apart: a dropped connection is usually brief. */
  private async withRetry<T>(call: () => Promise<T>): Promise<T> {
    for (let attempt = 1; ; attempt++) {
      try { return await call(); } catch (e) {
        const status = (e as { status?: number }).status ?? 0;
        if (attempt >= 3 || (status >= 400 && status < 500 && status !== 408 && status !== 429)) throw e;
        await new Promise(r => setTimeout(r, 1000 * attempt));
      }
    }
  }

  /** The library, narrowed by kind (Image, Video, Model) and by words in the alt text, title or file name. */
  media(page = 1, size = 60, filter: { kind?: string | null; q?: string | null } = {}): Observable<Page<MediaAsset>> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter.kind) params = params.set('kind', filter.kind);
    if (filter.q?.trim()) params = params.set('q', filter.q.trim());
    return this.http.get<Page<MediaAsset>>(`${this.base}/media`, { params }).pipe(catchError(toProblem));
  }

  /**
   * The alt text is the one thing an image cannot be without; this is where it is corrected.
   * The route writes the dimensions too, and an absent one is stored as unknown - so the asset's
   * own width and height go back with it, or correcting a sentence would forget the picture's size.
   */
  updateMedia(asset: Pick<MediaAsset, 'id' | 'width' | 'height'>, altText: string): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${asset.id}`, { altText, width: asset.width ?? null, height: asset.height ?? null })
      .pipe(catchError(toProblem));
  }

  /**
   * Where the subject is, 0..1 each way, so a crop keeps it. The route also sets the low-quality
   * placeholder and stores an absent one as none, so the asset's own goes back with the point.
   */
  setFraming(asset: Pick<MediaAsset, 'id' | 'placeholder'>, focalX: number, focalY: number): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${asset.id}/framing`, { focalX, focalY, placeholder: asset.placeholder ?? null })
      .pipe(catchError(toProblem));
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

export function toProblem(error: HttpErrorResponse) {
  const body = (error.error ?? {}) as Partial<ApiProblem> & { title?: string };
  const limited = error.status === 429;
  const problem: ApiProblem = {
    status: error.status,
    title: limited ? 'Too many tries' : body.title ?? error.statusText ?? 'Request failed',
    // The limiter's own sentence is for a developer; the wait it means is in Retry-After.
    detail: limited ? tooManyForOwner(error) : body.detail ?? null,
    code: body.code ?? (error.status === 0 ? 'network.unavailable' : error.status === 401 ? 'auth.required' : `http.${error.status}`),
    traceId: body.traceId
  };
  return throwError(() => problem);
}
