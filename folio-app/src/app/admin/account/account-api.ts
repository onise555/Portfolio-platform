import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type SetPassword = Schemas['SetPasswordRequest'];
export type CeremonyStart = Schemas['CeremonyStartDto'];
export type PasskeyItem = Schemas['PasskeyDto'];
export type PasskeyRegistration = Schemas['PasskeyRegistrationRequest'];
export type PasskeyAssertion = Schemas['PasskeyAssertionRequest'];
export type UserPreferences = Schemas['UserPreferencesRequest'];
export type UserRecord = Schemas['UserDto'];
export type RegisterUser = Schemas['RegisterUserRequest'];
export type UpdateUser = Schemas['UpdateUserRequest'];
export type SuspendUser = Schemas['SuspendUserRequest'];
export type SignedInUser = Schemas['CurrentUserDto'];
export type Account = Schemas['AccountDto'];
export type RecoveryCodes = Schemas['RecoveryCodesDto'];
export type SignInSession = Schemas['SignInSessionDto'];
/** The password, or a code from the app or a recovery code: either one confirms it is you. */
export type Confirmation = Schemas['TwoFactorConfirmationRequest'];

/**
 * The account's routes: the signed-in person's own credentials and preferences, and - for an
 * administrator - everybody else's account.
 *
 * Credentials live under `/auth`, people under `/users`, because that is how the API splits
 * them. Every credential change rotates the security stamp on the server and re-issues this
 * session's cookie in the same response, so nothing here has to sign anybody back in.
 */
@Injectable({ providedIn: 'root' })
export class AccountApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- who you are ----------------------------------------------------------------------------

  /** Your own account: role and status, whether the authenticator app is on, a password, your preferences. */
  me(): Observable<Account> {
    return this.http.get<Account>(`${this.base}/users/me`).pipe(catchError(toProblem));
  }

  /** Your own display name; the cookie is re-issued so the session says it too. */
  updateMe(displayName: string): Observable<void> {
    return this.http.put<void>(`${this.base}/users/me`, { displayName }).pipe(catchError(toProblem));
  }

  /**
   * Asks to move the account to `email`, on the current password. A link goes there and nothing
   * moves until it is opened (`/confirm-email`); a new request replaces the last one.
   */
  changeEmail(email: string, password: string): Observable<void> {
    return this.http.put<void>(`${this.base}/users/me/email`, { email, password }).pipe(catchError(toProblem));
  }

  /** A link to the address the account already has, to confirm that it reaches you. */
  confirmMyEmail(): Observable<void> {
    return this.http.post<void>(`${this.base}/users/me/email/confirmation`, {}).pipe(catchError(toProblem));
  }

  /** Takes back a move that is waiting for its link; the link stops working. */
  cancelEmailChange(): Observable<void> {
    return this.http.delete<void>(`${this.base}/users/me/email/pending`).pipe(catchError(toProblem));
  }

  // --- password -------------------------------------------------------------------------------

  /** Your own (with the current one), or - as an administrator - somebody else's by `userId`. */
  setPassword(body: SetPassword): Observable<void> {
    return this.http.post<void>(`${this.base}/auth/password`, body).pipe(catchError(toProblem));
  }

  // --- authenticator app ------------------------------------------------------------------------

  /**
   * The secret and a code the app shows for it, checked by the server before anything is stored
   * (`user.totp_code` when it does not match). Refused as `user.totp_enrolled` when one is set up.
   * Answers ten recovery codes, shown this once.
   */
  enableTwoFactor(secret: string, code: string): Observable<RecoveryCodes> {
    return this.http.post<RecoveryCodes>(`${this.base}/auth/two-factor`, { secret, code }).pipe(catchError(toProblem));
  }

  /**
   * Confirmed by the password or a code (`auth.confirmation_required` when neither is right; a
   * wrong one counts as a failed sign-in). Refused as `user.totp_absent` when none is set up.
   */
  disableTwoFactor(confirm: Confirmation): Observable<void> {
    return this.http.request<void>('DELETE', `${this.base}/auth/two-factor`, { body: confirm }).pipe(catchError(toProblem));
  }

  /** Ten new codes, shown once; the old set stops working. Confirmed like turning the app off. */
  regenerateRecoveryCodes(confirm: Confirmation): Observable<RecoveryCodes> {
    return this.http.post<RecoveryCodes>(`${this.base}/auth/two-factor/recovery-codes`, confirm).pipe(catchError(toProblem));
  }

  // --- sessions ---------------------------------------------------------------------------------

  /** Where this account is signed in: the sessions that could still be used, this one first. */
  sessions(): Observable<SignInSession[]> {
    return this.http.get<SignInSession[]>(`${this.base}/auth/sessions`).pipe(catchError(toProblem));
  }

  /**
   * Signs one session out; that browser is refused on its next request and the others carry on.
   * Ending the one this browser rides on signs this browser out.
   */
  endSession(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/auth/sessions/${encodeURIComponent(id)}`).pipe(catchError(toProblem));
  }

  /** Every session of this account ends, this one included. */
  signOutEverywhere(): Observable<void> {
    return this.http.post<void>(`${this.base}/auth/sign-out-everywhere`, {}).pipe(catchError(toProblem));
  }

  // --- passkeys ---------------------------------------------------------------------------------

  passkeys(): Observable<PasskeyItem[]> {
    return this.http.get<PasskeyItem[]>(`${this.base}/auth/passkeys`).pipe(catchError(toProblem));
  }

  /** The id is standard base64, so it is escaped: a `/` in it would otherwise split the route. */
  removePasskey(credentialId: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/auth/passkeys/${encodeURIComponent(credentialId)}`).pipe(catchError(toProblem));
  }

  /** A name is a note on the list: no session ends over it. Up to 60 characters; empty means "Passkey". */
  renamePasskey(credentialId: string, name: string | null): Observable<void> {
    return this.http.put<void>(`${this.base}/auth/passkeys/${encodeURIComponent(credentialId)}`, { name }).pipe(catchError(toProblem));
  }

  beginPasskeyRegistration(): Observable<CeremonyStart> {
    return this.http.post<CeremonyStart>(`${this.base}/auth/passkeys/register/begin`, {}).pipe(catchError(toProblem));
  }

  completePasskeyRegistration(body: PasskeyRegistration): Observable<void> {
    return this.http.post<void>(`${this.base}/auth/passkeys/register/complete`, body).pipe(catchError(toProblem));
  }

  beginPasskeySignIn(): Observable<CeremonyStart> {
    return this.http.post<CeremonyStart>(`${this.base}/auth/passkeys/login/begin`, {}).pipe(catchError(toProblem));
  }

  completePasskeySignIn(body: PasskeyAssertion): Observable<SignedInUser> {
    return this.http.post<SignedInUser>(`${this.base}/auth/passkeys/login/complete`, body).pipe(catchError(toProblem));
  }

  // --- preferences ------------------------------------------------------------------------------

  setPreferences(body: UserPreferences): Observable<void> {
    return this.http.put<void>(`${this.base}/users/me/preferences`, body).pipe(catchError(toProblem));
  }

  // --- people (administrators only) -------------------------------------------------------------

  users(): Observable<UserRecord[]> {
    return this.http.get<UserRecord[]>(`${this.base}/users`).pipe(catchError(toProblem));
  }

  user(id: string): Observable<UserRecord> {
    return this.http.get<UserRecord>(`${this.base}/users/${id}`).pipe(catchError(toProblem));
  }

  /** Answers the new account's id. */
  createUser(body: RegisterUser): Observable<string> {
    return this.http.post<string>(`${this.base}/users`, body).pipe(catchError(toProblem));
  }

  updateUser(id: string, body: UpdateUser): Observable<void> {
    return this.http.put<void>(`${this.base}/users/${id}`, body).pipe(catchError(toProblem));
  }

  suspendUser(id: string, body: SuspendUser): Observable<void> {
    return this.http.post<void>(`${this.base}/users/${id}/suspend`, body).pipe(catchError(toProblem));
  }

  reactivateUser(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/users/${id}/reactivate`, {}).pipe(catchError(toProblem));
  }

  unlockUser(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/users/${id}/unlock`, {}).pipe(catchError(toProblem));
  }

  /**
   * Erases the person and keeps the id for the history: address, name and every credential go.
   * Refused for yourself (`user.self_delete`) and for anyone who still owns a portfolio
   * (`user.owns_portfolio`).
   */
  deleteUser(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/users/${id}`).pipe(catchError(toProblem));
  }
}
