import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { tap } from 'rxjs';
import { SessionExpiry } from './session-expiry';

/**
 * A session that ended while the owner was working - the cookie ran out, a password change on
 * another device rotated the stamp, an administrator suspended the account - answers 401 to the
 * next call, whatever screen made it. Until now each screen showed that as its own red line
 * ("This action requires an authenticated owner") and the owner was left on a page that could no
 * longer save anything.
 *
 * The API answers 401 for exactly one reason, `auth.required` (ApiResults.StatusFor): a wrong
 * password or code is a 400. So any 401 from the API is reported, and the session decides what
 * it means - nothing, unless somebody was signed in.
 */
export const authExpiryInterceptor: HttpInterceptorFn = (req, next) => {
  const injector = inject(Injector);
  return next(req).pipe(
    tap({
      error: (e: unknown) => {
        if (e instanceof HttpErrorResponse && e.status === 401 && req.url.includes('/api/v1/')) {
          injector.get(SessionExpiry).notify();
        }
      }
    })
  );
};
