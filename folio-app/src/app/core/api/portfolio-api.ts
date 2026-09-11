import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { API_ORIGIN } from './api-origin';
import { ApiProblem, AudienceLens, Page, PublicPortfolio, WorkItemSummary } from './models';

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
 */
@Injectable({ providedIn: 'root' })
export class PortfolioApi {
  private readonly http = inject(HttpClient);
  // /api/v1, not /api. Every route this file calls is versioned, and the version was missing
  // here - so the first request the application ever made answered 404, and would have gone on
  // answering 404 for every page. Found by running it rather than by reading it.
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1/public/portfolios`;

  portfolio(slug: string): Observable<PublicPortfolio> {
    return this.http.get<PublicPortfolio>(`${this.base}/${slug}`).pipe(catchError(toProblem));
  }

  work(slug: string, filter = 'All', page = 1, size = 12): Observable<Page<WorkItemSummary>> {
    const params = new HttpParams().set('filter', filter).set('page', page).set('size', size);

    return this.http
      .get<Page<WorkItemSummary>>(`${this.base}/${slug}/work`, { params })
      .pipe(catchError(toProblem));
  }

  cv(slug: string, lens: AudienceLens): Observable<unknown> {
    return this.http
      .get(`${this.base}/${slug}/cv`, { params: new HttpParams().set('lens', lens) })
      .pipe(catchError(toProblem));
  }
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
