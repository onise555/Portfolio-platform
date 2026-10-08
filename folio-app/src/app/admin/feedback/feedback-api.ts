import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type FeedbackAdmin = Schemas['FeedbackAdminDto'];
export type FeedbackPage = Schemas['FeedbackAdminDtoPage'];
export type ImportTestimonial = Schemas['ImportTestimonialRequest'];
export type ModerateFeedback = Schemas['ModerateFeedbackRequest'];
export type ReplyDraft = Schemas['ReplyDraftDto'];
export type FeedbackAuthorExport = Schemas['FeedbackAuthorExportDto'];
export type FeedbackPolicy = Schemas['FeedbackPolicyRequest'];

export type FeedbackAuthorEntry = Schemas['FeedbackAuthorEntryDto'];
export type FeedbackAuthor = Schemas['FeedbackAuthorDto'];

/** The moderation states the list filters by. Withdrawal lands in Rejected, with its reason. */
export const FEEDBACK_STATUSES = ['Pending', 'Published', 'Handled', 'Rejected'] as const;
export const FEEDBACK_KINDS = ['Testimonial', 'Question', 'PrivateNote'] as const;

/** The domain's limits, so the forms refuse what the API would. */
export const FEEDBACK_LIMITS = { bodyMin: 10, bodyMax: 2000, authorName: 80, authorContext: 120, reply: 2000, answer: 5000 } as const;

/**
 * The owner's side of feedback: the inbox, one item, what can be decided about it, and the two
 * rights the person who wrote it has over what is held about them.
 *
 * Every write that the API answers with 204 is a `void` here; the screens re-read the item
 * afterwards rather than guessing what changed, because a moderation can be refused for a
 * reason the screen did not anticipate (a testimonial without consent, an item no longer
 * pending) and the record is the only honest account of where it ended up.
 */
@Injectable({ providedIn: 'root' })
export class FeedbackApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- the inbox ------------------------------------------------------------------------------

  /** `status` empty is everything; `Pending` is the moderation queue. `kind` narrows on the server. */
  list(portfolioId: string, status: string | null, page = 1, size = 20, kind: string | null = null): Observable<FeedbackPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (status) params = params.set('status', status);
    if (kind) params = params.set('kind', kind);
    return this.http.get<FeedbackPage>(`${this.base}/portfolios/${portfolioId}/feedback`, { params }).pipe(catchError(toProblem));
  }

  /** Published straight away and flagged Imported. Answers the new id. */
  importTestimonial(portfolioId: string, body: ImportTestimonial): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/feedback/import`, body).pipe(catchError(toProblem));
  }

  updatePolicy(portfolioId: string, body: FeedbackPolicy): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/feedback-policy`, body).pipe(catchError(toProblem));
  }

  // --- the author's rights --------------------------------------------------------------------

  /** Everyone who left an address: email, latest name, how many, when last. Newest first. */
  authors(portfolioId: string): Observable<FeedbackAuthor[]> {
    return this.http.get<FeedbackAuthor[]>(`${this.base}/portfolios/${portfolioId}/feedback/authors`).pipe(catchError(toProblem));
  }

  /** Holding nothing is a successful answer with a count of 0, not a 404. */
  exportAuthor(portfolioId: string, email: string): Observable<FeedbackAuthorExport> {
    return this.http
      .get<FeedbackAuthorExport>(`${this.base}/portfolios/${portfolioId}/feedback/authors/${encodeURIComponent(email)}/export`)
      .pipe(catchError(toProblem));
  }

  /** Erasure: the records go. Answers how many. */
  eraseAuthor(portfolioId: string, email: string): Observable<number> {
    return this.http
      .delete<number>(`${this.base}/portfolios/${portfolioId}/feedback/authors/${encodeURIComponent(email)}`)
      .pipe(catchError(toProblem));
  }

  // --- one item -------------------------------------------------------------------------------

  get(id: string): Observable<FeedbackAdmin> {
    return this.http.get<FeedbackAdmin>(`${this.base}/feedback/${id}`).pipe(catchError(toProblem));
  }

  moderate(id: string, body: ModerateFeedback): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/moderate`, body).pipe(catchError(toProblem));
  }

  /** Once per pending item; refused with `moderation.unavailable` when no model is configured. */
  screen(id: string): Observable<FeedbackAdmin> {
    return this.http.post<FeedbackAdmin>(`${this.base}/feedback/${id}/screen`, {}).pipe(catchError(toProblem));
  }

  /** A proposal to edit; nothing is posted. */
  replyDraft(id: string): Observable<ReplyDraft> {
    return this.http.get<ReplyDraft>(`${this.base}/feedback/${id}/reply-draft`).pipe(catchError(toProblem));
  }

  reply(id: string, text: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/reply`, { text }).pipe(catchError(toProblem));
  }

  /** Recorded once; the date cannot be moved afterwards. */
  recordConsent(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/consent`, {}).pipe(catchError(toProblem));
  }

  /** A private note or a question dealt with: out of the open queue, nothing made public. */
  handled(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/handled`, {}).pipe(catchError(toProblem));
  }

  /** Back into the open queue; an answer already sent stays on the record. */
  reopen(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/reopen`, {}).pipe(catchError(toProblem));
  }

  /**
   * The answer queued for the site's own mail, to the address the author gave; `answeredAt` is
   * recorded with it. Refused when the server has no email configured, so nothing claims to
   * have gone that never will.
   */
  answer(id: string, body: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/answer`, { body }).pipe(catchError(toProblem));
  }

  withdraw(id: string, reason: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/withdraw`, { reason }).pipe(catchError(toProblem));
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/feedback/${id}`).pipe(catchError(toProblem));
  }
}

/** "PrivateNote" reads as "Private note". */
export function kindLabel(kind: string): string {
  return kind === 'PrivateNote' ? 'Private note' : kind;
}

/**
 * Where an item stands, in one word that every feedback screen uses: a published item taken
 * back off the site is "Withdrawn", a private note set aside is "Closed" (it was never going to
 * be published, so it was not "rejected"), and the queue is "Waiting".
 */
export function statusLabel(f: Pick<FeedbackAdmin, 'status' | 'withdrawn'> & { content: { kind: string } }): string {
  if (f.withdrawn) return 'Withdrawn';
  switch (f.status) {
    case 'Pending': return 'Waiting';
    case 'Rejected': return f.content.kind === 'PrivateNote' ? 'Closed' : 'Rejected';
    case 'Handled': return 'Handled';
    default: return f.status;
  }
}

/** The state filter's options, worded as the rows are. */
export function statusFilterLabel(status: string): string {
  return status === 'Pending' ? 'Waiting' : status === 'Rejected' ? 'Rejected, withdrawn or closed' : status;
}

/** What the automatic check decided (`ScreeningOutcome`), as the owner would say it. */
export function screeningLabel(outcome: string | null | undefined): string {
  switch (outcome) {
    case 'Published': return 'Passed and published';
    case 'Rejected': return 'Turned down';
    case 'Escalated': return 'Left for you';
    case null: case undefined: case '': return 'Not checked';
    default: return outcome;
  }
}

/** How it arrived (`FeedbackSource`); the form on the site is the ordinary way and says nothing. */
export function sourceLabel(source: string): string {
  return source === 'Visitor' ? 'The form on the site'
    : source === 'Assistant' ? 'Passed on by the assistant'
    : source === 'Imported' ? 'Imported by you'
    : source;
}
