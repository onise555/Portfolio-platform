import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type CreatePortfolio = Schemas['CreatePortfolioRequest'];
export type UpdateContact = Schemas['UpdateContactRequest'];
export type SocialLink = Schemas['SocialLinkDto'];
export type Contact = Schemas['ContactDto'];
export type PortfolioExport = Schemas['PortfolioExportDto'];

/** The domain's vocabularies and limits for the forms in this folder. */
export const SOCIAL_KINDS = ['GitHub', 'LinkedIn', 'Upwork', 'Behance', 'YouTube', 'Telegram', 'X', 'Website', 'Other'] as const;
export const PORTFOLIO_LIMITS = { socialLabel: 40, slugMin: 3, slugMax: 80, phoneDigitsMin: 7, phoneDigitsMax: 15 } as const;

/**
 * The portfolio's own record beyond the profile - how to reach the owner, the language it is
 * written in, creating the first one, backing it up and deleting it. The signed-out password
 * routes that used to live here are in `admin/auth/auth-api.ts`, beside the screens that use them.
 */
@Injectable({ providedIn: 'root' })
export class PortfolioApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  /** Answers the new portfolio's id. */
  create(body: CreatePortfolio): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios`, body).pipe(catchError(toProblem));
  }

  updateContact(id: string, body: UpdateContact): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${id}/contact`, body).pipe(catchError(toProblem));
  }

  /** The language the portfolio is written in. Existing work keeps its own. */
  setLocale(id: string, locale: string): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${id}/locale`, { locale }).pipe(catchError(toProblem));
  }

  /** Everything held for the portfolio, as one JSON document to keep. */
  export(id: string): Observable<PortfolioExport> {
    return this.http.get<PortfolioExport>(`${this.base}/portfolios/${id}/export`).pipe(catchError(toProblem));
  }

  /**
   * Cascades (PortfolioCascade.Erase): work and the bin, feedback, share links and their opens,
   * themes, throughlines, pages, redirects, presets, site and notification settings, assistant
   * conversations, visits. The media library is the account's and stays.
   */
  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/portfolios/${id}`).pipe(catchError(toProblem));
  }

}

/** The digits rule `PhoneNumber` applies: 7 to 15, an optional leading +, spaces and dashes ignored. */
export function phoneProblem(raw: string): string | null {
  const s = raw.replace(/[\s\-()]/g, '');
  if (!s) return null;
  const digits = s.startsWith('+') ? s.slice(1) : s;
  return /^\d{7,15}$/.test(digits) ? null : 'A phone number is 7 to 15 digits, with an optional + in front.';
}
