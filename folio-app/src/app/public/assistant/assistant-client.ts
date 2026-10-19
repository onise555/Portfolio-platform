import { DOCUMENT } from '@angular/common';
import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem } from '../../core/api/models';
import { tooManyForVisitor } from '../../core/api/retry-after';
import type { components } from '../../core/api/schema';

type Schemas = components['schemas'];
export type Conversation = Schemas['ConversationDto'];
export type PendingAction = Schemas['PendingActionDto'];
export type ToolOutcome = Schemas['ToolOutcomeDto'];
export type Handoff = Schemas['HandoffRequest'];

/** What a streamed answer delivers, in the order the API sends it. */
export interface AnswerStream {
  answer(sentence: string): void;
  citations(paths: string[]): void;
  proposal(action: PendingAction): void;
  outcome(outcome: ToolOutcome): void;
}

/** A refusal with no body - the rate limiter's - still reads as a sentence with a remedy. */
const REFUSED: ApiProblem = {
  status: 0,
  code: 'assistant.unavailable',
  title: 'The assistant is not answering just now.',
  detail: 'The assistant is not answering just now; wait a minute and ask again.'
};

/**
 * The visitor's side of the assistant: `/api/v1/assistant/conversations`, anonymous, every call
 * carrying the session key the browser minted. The key is the whole authorization - a
 * conversation id alone reads nothing - so it is random, lives in this tab, and goes nowhere else.
 *
 * Questions go to the streamed route and are read as server-sent events: `answer` a sentence at a
 * time, then `citations`, then a `proposal` or an `outcome`, then `done`. `EventSource` cannot
 * POST, so the stream is read off `fetch` by hand. Everything else is an ordinary request.
 */
@Injectable({ providedIn: 'root' })
export class AssistantClient {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1/assistant/conversations`;

  /**
   * Up to four questions this portfolio can actually answer, derived from what it holds (the
   * latest role, the latest piece, the availability, a second face). No model, cached like any
   * public read.
   */
  suggestions(portfolioSlug: string, language = 'en'): Observable<{ questions: string[] }> {
    const origin = this.base.replace(/\/api\/v1\/assistant\/conversations$/, '');
    return this.http.get<{ questions: string[] }>(`${origin}/api/v1/public/portfolios/${encodeURIComponent(portfolioSlug)}/assistant/suggestions`, { params: new HttpParams().set('lang', language) })
      .pipe(catchError(problem));
  }

  start(portfolioSlug: string, sessionKey: string): Observable<Conversation> {
    return this.http.post<Conversation>(this.base, { portfolioSlug, sessionKey }).pipe(catchError(problem));
  }

  read(id: string, sessionKey: string): Observable<Conversation> {
    return this.http.get<Conversation>(`${this.base}/${id}`, { params: new HttpParams().set('sessionKey', sessionKey) })
      .pipe(catchError(problem));
  }

  confirm(id: string, sessionKey: string): Observable<PendingAction> {
    return this.http.post<PendingAction>(`${this.base}/${id}/confirm`, { sessionKey }).pipe(catchError(problem));
  }

  reject(id: string, sessionKey: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${id}/reject`, { sessionKey }).pipe(catchError(problem));
  }

  handoff(id: string, body: Handoff): Observable<string> {
    return this.http.post<string>(`${this.base}/${id}/handoff`, body).pipe(catchError(problem));
  }

  /** Asks, and calls `on` as each event arrives. Rejects with an `ApiProblem`. */
  async ask(id: string, sessionKey: string, text: string, on: AnswerStream, signal?: AbortSignal): Promise<void> {
    const headers: Record<string, string> = { 'Content-Type': 'application/json', Accept: 'text/event-stream' };
    // A visitor has no session and is never asked for a token; the owner browsing their own site
    // is, and HttpClient's interceptor does not see a fetch.
    const xsrf = this.cookie('XSRF-TOKEN');
    if (xsrf) headers['X-XSRF-TOKEN'] = xsrf;

    let response: Response;
    try {
      response = await fetch(`${this.base}/${id}/messages/stream`, {
        method: 'POST', headers, body: JSON.stringify({ sessionKey, text }), credentials: 'same-origin', signal
      });
    } catch {
      throw { ...REFUSED, code: 'network.unavailable', detail: 'The site could not be reached; check the connection and ask again.' } satisfies ApiProblem;
    }
    if (!response.ok || !response.body) throw await problemOf(response);

    const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
    let buffer = '';
    for (;;) {
      const { value, done } = await reader.read();
      if (done) break;
      buffer += value.replace(/\r\n/g, '\n');
      let cut: number;
      while ((cut = buffer.indexOf('\n\n')) >= 0) {
        dispatch(buffer.slice(0, cut), on);
        buffer = buffer.slice(cut + 2);
      }
    }
    if (buffer.trim()) dispatch(buffer, on);
  }

  private cookie(name: string): string | null {
    const match = this.document.cookie.split('; ').find(c => c.startsWith(`${name}=`));
    return match ? decodeURIComponent(match.slice(name.length + 1)) : null;
  }
}

/** One server-sent event: `event:` names it, `data:` lines carry its JSON. */
function dispatch(raw: string, on: AnswerStream): void {
  let name = 'message';
  const data: string[] = [];
  for (const line of raw.split('\n')) {
    if (line.startsWith('event:')) name = line.slice(6).trim();
    else if (line.startsWith('data:')) data.push(line.slice(5).trimStart());
  }
  if (!data.length) return;

  let body: unknown;
  try { body = JSON.parse(data.join('\n')); } catch { return; }

  switch (name) {
    case 'answer': on.answer((body as { text?: string }).text ?? ''); break;
    case 'citations': on.citations(Array.isArray(body) ? body.filter((c): c is string => typeof c === 'string') : []); break;
    case 'proposal': on.proposal(body as PendingAction); break;
    case 'outcome': on.outcome(body as ToolOutcome); break;
    default: break;
  }
}

async function problemOf(response: Response): Promise<ApiProblem> {
  try {
    const body = await response.json() as Partial<ApiProblem>;
    if (body.code) return { status: response.status, title: body.title ?? REFUSED.title, detail: body.detail ?? null, code: body.code };
  } catch { /* no body: the limiter */ }
  return { ...REFUSED, status: response.status };
}

function problem(error: HttpErrorResponse): Observable<never> {
  const body = error.error as Partial<ApiProblem> | null;
  if (error.status === 429) {
    // The limiter's own code, as portfolio-api keeps it; only the sentence is the visitor's.
    return throwError(() => ({ status: 429, code: body?.code ?? 'http.rate_limited', ...tooManyForVisitor(error) }) satisfies ApiProblem);
  }
  return throwError(() => (body?.code
    ? { status: error.status, title: body.title ?? REFUSED.title, detail: body.detail ?? null, code: body.code }
    : { ...REFUSED, status: error.status }) satisfies ApiProblem);
}
