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

/** The domain's vocabularies and limits for the forms in this folder. */
export const SOCIAL_KINDS = ['GitHub', 'LinkedIn', 'Upwork', 'Behance', 'YouTube', 'Telegram', 'X', 'Website', 'Other'] as const;
/** `Translation.Supported`: the languages a portfolio can be written in. */
export const LOCALES = [{ code: 'en', name: 'English' }, { code: 'ka', name: 'ქართული (Georgian)' }] as const;
export const PORTFOLIO_LIMITS = { socialLabel: 40, slugMin: 3, slugMax: 80, phoneDigitsMin: 7, phoneDigitsMax: 15 } as const;

/**
 * The portfolio's own record beyond the profile - how to reach the owner, the language it is
 * written in, creating the first one and deleting it - and the two signed-out password routes.
 *
 * The password routes take no cookie: they are how somebody who cannot sign in gets back in.
 * The forgot route always answers 204, whether the address exists or not, so it cannot be used
 * to find out who has an account; the screen says the same thing either way.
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
  export(id: string): Observable<unknown> {
    return this.http.get<unknown>(`${this.base}/portfolios/${id}/export`).pipe(catchError(toProblem));
  }

  /** Cascades to work, feedback, share links and themes. */
  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/portfolios/${id}`).pipe(catchError(toProblem));
  }

  forgotPassword(email: string): Observable<void> {
    return this.http.post<void>(`${this.base}/auth/forgot-password`, { email }).pipe(catchError(toProblem));
  }

  /** Single use: the token is spent the moment it succeeds. */
  resetPassword(email: string, token: string, newPassword: string): Observable<void> {
    return this.http.post<void>(`${this.base}/auth/reset-password`, { email, token, newPassword }).pipe(catchError(toProblem));
  }
}

/** The digits rule `PhoneNumber` applies: 7 to 15, an optional leading +, spaces and dashes ignored. */
export function phoneProblem(raw: string): string | null {
  const s = raw.replace(/[\s\-()]/g, '');
  if (!s) return null;
  const digits = s.startsWith('+') ? s.slice(1) : s;
  return /^\d{7,15}$/.test(digits) ? null : 'A phone number is 7 to 15 digits, with an optional + in front.';
}
