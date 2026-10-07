import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { toProblem } from '../admin-api';

/**
 * The two signed-out password routes: how somebody who cannot sign in gets back in.
 *
 * They take no cookie. The forgot route always answers 204, whether the address exists or not,
 * so it cannot be used to find out who has an account; the screen says the same thing either
 * way. Both are rate limited with the sign-in form (five tries in five minutes from one address),
 * and a refusal from the limiter is a bare 429.
 */
@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1/auth`;

  forgotPassword(email: string): Observable<void> {
    return this.http.post<void>(`${this.base}/forgot-password`, { email }).pipe(catchError(toProblem));
  }

  /** Single use: the token is spent the moment it succeeds. */
  resetPassword(email: string, token: string, newPassword: string): Observable<void> {
    return this.http.post<void>(`${this.base}/reset-password`, { email, token, newPassword }).pipe(catchError(toProblem));
  }
}

/** The sign-in limiter's refusal, in words. It has no body, so the status is all there is. */
export const TOO_MANY = 'Too many tries from this connection. Wait a few minutes, then try again.';
