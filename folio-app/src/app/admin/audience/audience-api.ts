import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type ShareLink = Schemas['ShareLinkDto'];
export type ShareLinkCreated = Schemas['ShareLinkCreatedDto'];
export type ShareLinkView = Schemas['ShareLinkViewDto'];
export type CreateShareLink = Schemas['CreateShareLinkRequest'];
export type UpdateShareLink = Schemas['UpdateShareLinkRequest'];
export type Tag = Schemas['TagDto'];
export type VisitSummary = Schemas['VisitSummaryDto'];
export type VisitSession = Schemas['VisitSessionDto'];
export type VisitDay = Schemas['VisitDayDto'];
export type RollupEntry = Schemas['RollupEntryDto'];

/**
 * One `visit` event from the live stream. Not in schema.ts, because the stream is
 * `text/event-stream` and OpenAPI describes no body for it; the shape is the backend's
 * `VisitPulse` record, serialised with the API's camel-case options.
 */
export interface VisitPulse {
  portfolioId: string;
  path: string;
  country?: string | null;
  device: string;
  score: number;
  highIntent: boolean;
  at: string;
}

/** What the live stream is doing, so the dashboard can say so instead of going quiet. */
export type StreamState = 'connecting' | 'open' | 'retrying' | 'closed';

/** The domain's own limits, mirrored so a form refuses what the API would refuse. */
export const SHARE_LIMITS = {
  label: 80,
  intro: 500,
  privateNote: 500,
  headline: 120,
  bio: 2000,
  highlighted: 10,
  filterTerms: 12,
  viewsMax: 500,
  sessionsMax: 200,
  daysMax: 365
} as const;

/** `AudienceLens` on the server. */
export const LENSES = ['None', 'Recruiter', 'Engineer', 'Client'] as const;

/** `FacetKind` on the server: the kinds of evidence a work item can carry. */
export const FACETS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'] as const;

/**
 * The audience side of the owner's API: the links sent to named people, what they opened, and
 * who came to the public site.
 *
 * Same conventions as `AdminApi` - cookie on the same origin, antiforgery by Angular's own
 * interceptor, every failure turned into an `ApiProblem` - plus one thing it does not have: the
 * live visit feed, which is a server-sent event stream rather than a request, so it is wrapped
 * as an Observable that opens the `EventSource` on subscribe and closes it on unsubscribe.
 */
@Injectable({ providedIn: 'root' })
export class AudienceApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- share links ----------------------------------------------------------------------------

  shareLinks(portfolioId: string): Observable<ShareLink[]> {
    return this.http.get<ShareLink[]>(`${this.base}/portfolios/${portfolioId}/share-links`).pipe(catchError(toProblem));
  }

  /** The only response that ever carries the token. */
  createShareLink(portfolioId: string, body: CreateShareLink): Observable<ShareLinkCreated> {
    return this.http.post<ShareLinkCreated>(`${this.base}/portfolios/${portfolioId}/share-links`, body).pipe(catchError(toProblem));
  }

  shareLink(id: string): Observable<ShareLink> {
    return this.http.get<ShareLink>(`${this.base}/share-links/${id}`).pipe(catchError(toProblem));
  }

  /** Keeps the token. Headline and bio sent as null leave the pitch alone; sent as strings, they replace it. */
  updateShareLink(id: string, body: UpdateShareLink): Observable<void> {
    return this.http.put<void>(`${this.base}/share-links/${id}`, body).pipe(catchError(toProblem));
  }

  revokeShareLink(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/share-links/${id}/revoke`, {}).pipe(catchError(toProblem));
  }

  deleteShareLink(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/share-links/${id}`).pipe(catchError(toProblem));
  }

  /** Newest first, capped rather than paged (server clamps `take` to 1..500, default 200). */
  shareLinkViews(id: string, take: number): Observable<ShareLinkView[]> {
    const params = new HttpParams().set('take', take);
    return this.http.get<ShareLinkView[]>(`${this.base}/share-links/${id}/views`, { params }).pipe(catchError(toProblem));
  }

  /** For the create form's tag filter. */
  tags(): Observable<Tag[]> {
    return this.http.get<Tag[]>(`${this.base}/tags`).pipe(catchError(toProblem));
  }

  // --- visits ---------------------------------------------------------------------------------

  /** From the daily rollups; `days` is clamped to 1..365 on the server, default 30. */
  visitSummary(portfolioId: string, days: number): Observable<VisitSummary> {
    const params = new HttpParams().set('days', days);
    return this.http.get<VisitSummary>(`${this.base}/portfolios/${portfolioId}/visits/summary`, { params }).pipe(catchError(toProblem));
  }

  /**
   * The most recent sessions, or - with `before` - the ones that started before that moment,
   * so the log pages back past the first screen. `take` is clamped to 1..200 on the server.
   */
  visitSessions(portfolioId: string, take: number, before: string | null = null): Observable<VisitSession[]> {
    let params = new HttpParams().set('take', take);
    if (before) params = params.set('before', before);
    return this.http.get<VisitSession[]>(`${this.base}/portfolios/${portfolioId}/visits/sessions`, { params }).pipe(catchError(toProblem));
  }

  /**
   * The live feed: one `visit` event per ingested batch, comment heartbeats in between. The
   * browser reconnects on its own after a drop; `state` reports each turn so the screen can say
   * whether it is live. Unsubscribing closes the connection, which ends the server's loop.
   */
  visitStream(portfolioId: string, state: (s: StreamState) => void): Observable<VisitPulse> {
    const url = `${this.base}/portfolios/${portfolioId}/visits/stream`;
    return new Observable<VisitPulse>(subscriber => {
      if (typeof EventSource === 'undefined') {
        state('closed');
        subscriber.complete();
        return;
      }
      state('connecting');
      const source = new EventSource(url, { withCredentials: true });
      const onVisit = (e: MessageEvent<string>) => {
        try { subscriber.next(JSON.parse(e.data) as VisitPulse); } catch { /* a malformed frame is skipped, not fatal */ }
      };
      source.addEventListener('visit', onVisit);
      source.onopen = () => state('open');
      source.onerror = () => state(source.readyState === EventSource.CLOSED ? 'closed' : 'retrying');
      return () => {
        source.removeEventListener('visit', onVisit);
        source.close();
        state('closed');
      };
    });
  }
}
