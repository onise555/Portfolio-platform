import { HttpClient, HttpErrorResponse, HttpParams, HttpXsrfTokenExtractor } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem, Page } from '../../core/api/models';
import type { components } from '../../core/api/schema';

type Schemas = components['schemas'];

// --- feedback ---------------------------------------------------------------------------------
/**
 * The owner's view of one piece of feedback. The three origin fields (`country`,
 * `referrerHost`, `page`) are on the running API and in its Swagger but not yet in the checked-in
 * `schema.ts`; they are added here until `npm run api:types` is run again.
 */
export type FeedbackAdmin = Schemas['FeedbackAdminDto'] & { country?: string | null; referrerHost?: string | null; page?: string | null };
export type FeedbackPublic = Schemas['FeedbackPublicDto'];
export type FeedbackStatus = 'Pending' | 'Published' | 'Rejected';
export type ReplyDraft = Schemas['ReplyDraftDto'];
export type FeedbackAuthorExport = Schemas['FeedbackAuthorExportDto'];
export type FeedbackAuthorEntry = Schemas['FeedbackAuthorEntryDto'];
export type ImportTestimonial = Schemas['ImportTestimonialRequest'];
export type FeedbackPolicy = Schemas['FeedbackPolicyDto'];
export type FeedbackPolicyRequest = Schemas['FeedbackPolicyRequest'];

// --- share links ------------------------------------------------------------------------------
export type ShareLink = Schemas['ShareLinkDto'];
export type ShareLinkCreated = Schemas['ShareLinkCreatedDto'];
export type ShareLinkView = Schemas['ShareLinkViewDto'];
export type CreateShareLink = Schemas['CreateShareLinkRequest'];
export type UpdateShareLink = Schemas['UpdateShareLinkRequest'];

// --- visits -----------------------------------------------------------------------------------
export type VisitSummary = Schemas['VisitSummaryDto'];
export type VisitDay = Schemas['VisitDayDto'];
export type RollupEntry = Schemas['RollupEntryDto'];
export type VisitSession = Schemas['VisitSessionDto'];
export type PageVisit = Schemas['PageVisitDto'];
/** One `visit` event on the live stream: the server's `VisitPulse` record, camel-cased by its JSON options. */
export interface VisitPulse { portfolioId: string; path: string; country?: string | null; device: string; score: number; highIntent: boolean; at: string }

// --- the assistant ----------------------------------------------------------------------------
export type ConversationSummary = Schemas['ConversationSummaryDto'];
export type Conversation = Schemas['ConversationDto'];
export type ConversationTurn = Schemas['ConversationTurnDto'];
export type PendingAction = Schemas['PendingActionDto'];
export type ToolOutcome = Schemas['ToolOutcomeDto'];

/**
 * The audience side of the owner's API: who wrote in, who was given a link, who came, and what
 * the assistant said to them. One method per route in OPERATIONS.txt. Same cookie, same
 * antiforgery interceptor and the same `ApiProblem` as `AdminApi`; this file exists so that one
 * stays about the work.
 */
@Injectable({ providedIn: 'root' })
export class AudienceApi {
  private readonly http = inject(HttpClient);
  private readonly xsrf = inject(HttpXsrfTokenExtractor);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- feedback -------------------------------------------------------------------------------

  feedback(portfolioId: string, status: FeedbackStatus, page = 1, size = 50): Observable<Page<FeedbackAdmin>> {
    const params = new HttpParams().set('status', status).set('page', page).set('size', size);
    return this.http.get<Page<FeedbackAdmin>>(`${this.base}/portfolios/${portfolioId}/feedback`, { params }).pipe(catchError(toProblem));
  }

  feedbackItem(id: string): Observable<FeedbackAdmin> {
    return this.http.get<FeedbackAdmin>(`${this.base}/feedback/${id}`).pipe(catchError(toProblem));
  }

  /** Approve moves Pending to Published; reject keeps the record with its reason. */
  moderate(id: string, approve: boolean, rejectionReason: string | null): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/moderate`, { approve, rejectionReason }).pipe(catchError(toProblem));
  }

  /** Takes a published item off the site; the record and the reason stay. */
  withdraw(id: string, reason: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/withdraw`, { reason }).pipe(catchError(toProblem));
  }

  /** A reply in the owner's voice to correct before posting. Nothing is posted here. */
  replyDraft(id: string): Observable<ReplyDraft> {
    return this.http.get<ReplyDraft>(`${this.base}/feedback/${id}/reply-draft`).pipe(catchError(toProblem));
  }

  /** Refused before approval: the domain only replies to what is published. */
  reply(id: string, text: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/reply`, { text }).pipe(catchError(toProblem));
  }

  /** For consent that arrived by other means. Recorded once; the date cannot be moved. */
  recordConsent(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/feedback/${id}/consent`, {}).pipe(catchError(toProblem));
  }

  /** Has the model read one pending item. Answers the item with its screening outcome and note. */
  screen(id: string): Observable<FeedbackAdmin> {
    return this.http.post<FeedbackAdmin>(`${this.base}/feedback/${id}/screen`, {}).pipe(catchError(toProblem));
  }

  deleteFeedback(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/feedback/${id}`).pipe(catchError(toProblem));
  }

  /** Everything one author wrote, for a data request. */
  exportAuthor(portfolioId: string, email: string): Observable<FeedbackAuthorExport> {
    return this.http.get<FeedbackAuthorExport>(`${this.base}/portfolios/${portfolioId}/feedback/authors/${encodeURIComponent(email)}/export`).pipe(catchError(toProblem));
  }

  /** Erases everything one author wrote. Answers the count erased. */
  eraseAuthor(portfolioId: string, email: string): Observable<number> {
    return this.http.delete<number>(`${this.base}/portfolios/${portfolioId}/feedback/authors/${encodeURIComponent(email)}`).pipe(catchError(toProblem));
  }

  /** A testimonial given elsewhere, brought in by the owner. Answers the new id. */
  importTestimonial(portfolioId: string, body: ImportTestimonial): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/feedback/import`, body).pipe(catchError(toProblem));
  }

  updateFeedbackPolicy(portfolioId: string, body: FeedbackPolicyRequest): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/feedback-policy`, body).pipe(catchError(toProblem));
  }

  // --- share links ----------------------------------------------------------------------------

  shareLinks(portfolioId: string): Observable<ShareLink[]> {
    return this.http.get<ShareLink[]>(`${this.base}/portfolios/${portfolioId}/share-links`).pipe(catchError(toProblem));
  }

  shareLink(id: string): Observable<ShareLink> {
    return this.http.get<ShareLink>(`${this.base}/share-links/${id}`).pipe(catchError(toProblem));
  }

  /** The token is shown once, in the answer; it is not stored in a form the API can read back. */
  createShareLink(portfolioId: string, body: CreateShareLink): Observable<ShareLinkCreated> {
    return this.http.post<ShareLinkCreated>(`${this.base}/portfolios/${portfolioId}/share-links`, body).pipe(catchError(toProblem));
  }

  updateShareLink(id: string, body: UpdateShareLink): Observable<void> {
    return this.http.put<void>(`${this.base}/share-links/${id}`, body).pipe(catchError(toProblem));
  }

  revokeShareLink(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/share-links/${id}/revoke`, {}).pipe(catchError(toProblem));
  }

  deleteShareLink(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/share-links/${id}`).pipe(catchError(toProblem));
  }

  shareLinkViews(id: string, take = 100): Observable<ShareLinkView[]> {
    const params = new HttpParams().set('take', take);
    return this.http.get<ShareLinkView[]>(`${this.base}/share-links/${id}/views`, { params }).pipe(catchError(toProblem));
  }

  // --- visits ---------------------------------------------------------------------------------

  visitSummary(portfolioId: string, days: number): Observable<VisitSummary> {
    const params = new HttpParams().set('days', days);
    return this.http.get<VisitSummary>(`${this.base}/portfolios/${portfolioId}/visits/summary`, { params }).pipe(catchError(toProblem));
  }

  visitSessions(portfolioId: string, take = 50): Observable<VisitSession[]> {
    const params = new HttpParams().set('take', take);
    return this.http.get<VisitSession[]>(`${this.base}/portfolios/${portfolioId}/visits/sessions`, { params }).pipe(catchError(toProblem));
  }

  /** The live feed's address, for an `EventSource` with credentials: one `visit` event per batch. */
  visitStreamUrl(portfolioId: string): string {
    return `${this.base}/portfolios/${portfolioId}/visits/stream`;
  }

  // --- the assistant, as the owner reads it ---------------------------------------------------

  conversations(portfolioId: string, take = 50): Observable<ConversationSummary[]> {
    const params = new HttpParams().set('take', take);
    return this.http.get<ConversationSummary[]>(`${this.base}/portfolios/${portfolioId}/assistant/conversations`, { params }).pipe(catchError(toProblem));
  }

  conversation(portfolioId: string, conversationId: string): Observable<Conversation> {
    return this.http.get<Conversation>(`${this.base}/portfolios/${portfolioId}/assistant/conversations/${conversationId}`).pipe(catchError(toProblem));
  }

  // --- the assistant, as a caller speaks to it --------------------------------------------------
  // The session key is the authorization: minted by the caller with the conversation and sent
  // on every later call. Signed in, the owner gets the copilot face; the API decides, not us.

  startConversation(portfolioSlug: string, sessionKey: string): Observable<Conversation> {
    return this.http.post<Conversation>(`${this.base}/assistant/conversations`, { portfolioSlug, sessionKey }).pipe(catchError(toProblem));
  }

  readConversation(conversationId: string, sessionKey: string): Observable<Conversation> {
    const params = new HttpParams().set('sessionKey', sessionKey);
    return this.http.get<Conversation>(`${this.base}/assistant/conversations/${conversationId}`, { params }).pipe(catchError(toProblem));
  }

  sendMessage(conversationId: string, sessionKey: string, text: string): Observable<Conversation> {
    return this.http.post<Conversation>(`${this.base}/assistant/conversations/${conversationId}/messages`, { sessionKey, text }).pipe(catchError(toProblem));
  }

  /**
   * The same exchange as `sendMessage`, answered as server-sent events on a POST: `answer` per
   * sentence, `citations`, `proposal` or `outcome`, then `done`. `EventSource` cannot POST, so
   * this reads the body with `fetch`, sending the cookie and the antiforgery header the
   * interceptor would have added. Each event reaches `onEvent` as it arrives; a refusal before
   * the stream opens is thrown as an `ApiProblem`.
   */
  async streamMessage(conversationId: string, sessionKey: string, text: string, onEvent: (name: string, data: string) => void, signal?: AbortSignal): Promise<void> {
    const headers: Record<string, string> = { 'Content-Type': 'application/json', Accept: 'text/event-stream' };
    const token = this.xsrf.getToken();
    if (token) headers['X-XSRF-TOKEN'] = token;
    let response: Response;
    try {
      response = await fetch(`${this.base}/assistant/conversations/${conversationId}/messages/stream`, {
        method: 'POST', headers, credentials: 'include', body: JSON.stringify({ sessionKey, text }), signal
      });
    } catch {
      throw { status: 0, title: 'The API could not be reached', detail: null, code: 'network.unavailable' } satisfies ApiProblem;
    }
    if (!response.ok) {
      const body = (await response.json().catch(() => ({}))) as Partial<ApiProblem> & { title?: string };
      throw { status: response.status, title: body.title ?? response.statusText, detail: body.detail ?? null, code: body.code ?? `http.${response.status}`, traceId: body.traceId } satisfies ApiProblem;
    }
    const reader = response.body?.getReader();
    if (!reader) return;
    const decoder = new TextDecoder();
    let buffer = '';
    for (;;) {
      const { value, done } = await reader.read();
      if (done) break;
      buffer += decoder.decode(value, { stream: true });
      let cut: number;
      while ((cut = buffer.indexOf('\n\n')) >= 0) {
        const chunk = buffer.slice(0, cut);
        buffer = buffer.slice(cut + 2);
        let name = 'message';
        const data: string[] = [];
        for (const line of chunk.split('\n')) {
          if (line.startsWith('event:')) name = line.slice(6).trim();
          else if (line.startsWith('data:')) data.push(line.slice(5).trimStart());
        }
        if (data.length) onEvent(name, data.join('\n'));
      }
    }
  }

  confirmAction(conversationId: string, sessionKey: string): Observable<PendingAction> {
    return this.http.post<PendingAction>(`${this.base}/assistant/conversations/${conversationId}/confirm`, { sessionKey }).pipe(catchError(toProblem));
  }

  rejectAction(conversationId: string, sessionKey: string): Observable<void> {
    return this.http.post<void>(`${this.base}/assistant/conversations/${conversationId}/reject`, { sessionKey }).pipe(catchError(toProblem));
  }

  /** "I'll pass this on": the message and the transcript's tail become a private note in the queue. Answers the feedback id. */
  handOff(conversationId: string, sessionKey: string, message: string, name: string | null, email: string | null): Observable<string> {
    return this.http.post<string>(`${this.base}/assistant/conversations/${conversationId}/handoff`, { sessionKey, message, name, email }).pipe(catchError(toProblem));
  }

  endConversation(conversationId: string, sessionKey: string): Observable<void> {
    const params = new HttpParams().set('sessionKey', sessionKey);
    return this.http.delete<void>(`${this.base}/assistant/conversations/${conversationId}`, { params }).pipe(catchError(toProblem));
  }
}

/** The same translation `AdminApi` makes, so every screen branches on one `code`. */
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
