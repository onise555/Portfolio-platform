import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, switchMap } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem } from '../../core/api/models';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type Theme = Schemas['ThemeDto'];
export type ThemePayload = Schemas['ThemePayload'];
export type ThemePalette = Schemas['PaletteDto'];
export type ThemeFont = Schemas['FontDto'];
export type MotionTokens = Schemas['MotionTokensDto'];
export type CreateTheme = Schemas['CreateThemeRequest'];
export type UpdateTheme = Schemas['UpdateThemeRequest'];
export type Snapshot = Schemas['ContentSnapshotDto'];
export type Conversation = Schemas['ConversationDto'];
export type ConversationSummary = Schemas['ConversationSummaryDto'];
export type ConversationTurn = Schemas['ConversationTurnDto'];
export type PendingAction = Schemas['PendingActionDto'];
export type ToolOutcome = Schemas['ToolOutcomeDto'];
export type CopilotInsights = Schemas['CopilotInsightsDto'];
export type InterviewPrepRequest = Schemas['InterviewPrepRequest'];
export type InterviewPrep = Schemas['InterviewPrepDto'];
export type CvDraft = Schemas['CvImportDraftDto'];
export type CvConfirm = Schemas['ConfirmCvImportRequest'];
export type CvResult = Schemas['CvImportResultDto'];
export type Experience = Schemas['ExperienceDto'];
export type Education = Schemas['EducationDto'];
export type CvSkill = Schemas['CvSkillDraftDto'];
type SiteSettings = Schemas['SiteSettingsDto'];
type SiteSettingsBody = Schemas['SiteSettingsRequest'];

/** The domain's enums and limits, so the forms refuse what the API would. */
export const FONT_FALLBACKS = ['Sans', 'Serif', 'Mono', 'Display'] as const;
export const EASINGS = ['Linear', 'Standard', 'Emphasized'] as const;
export const INTENSITIES = ['Minimal', 'Standard', 'Expressive'] as const;
export const SCHEMES = ['Light', 'Dark', 'System'] as const;
export const FILLS = ['Ink', 'Accent'] as const;
export const EMPLOYMENT_TYPES = ['FullTime', 'PartTime', 'Freelance', 'Contract', 'Internship', 'SelfEmployed'] as const;
export const SKILL_TIERS = ['Primary', 'Secondary'] as const;
export const SKILL_LEVELS = ['Learning', 'Familiar', 'Proficient', 'Advanced', 'Expert'] as const;
export const STUDIO_LIMITS = {
  themeName: 60, fontName: 60,
  typeScale: { min: 5, max: 10, lo: 10, hi: 120 },
  spacing: { min: 4, max: 12, lo: 0, hi: 200 },
  radius: { min: 3, max: 8, lo: 0, hi: 999 },
  durationMs: { lo: 16, hi: 60_000 },
  snapshotLabel: 80,
  message: 8_000,
  sessionKey: 100,
  insightDays: { lo: 7, hi: 90, fallback: 14 },
  prepDays: { lo: 1, hi: 365, fallback: 30 },
  prepLabel: 80
} as const;

/** One server-sent event from the streaming answer, already parsed from its `data:` line. */
export type StreamEvent =
  | { event: 'answer'; data: { text: string } }
  | { event: 'citations'; data: string[] }
  | { event: 'proposal'; data: PendingAction }
  | { event: 'outcome'; data: ToolOutcome }
  | { event: 'done'; data: { conversationId: string; turns: number } };

/**
 * The studio's side of the API: themes and what applies one, the revision histories, the
 * assistant's owner face, the copilot, and the CV import.
 *
 * Every write the API answers with 204 is a `void` here, and the screens re-read afterwards
 * rather than guessing what changed. The one call that is not HttpClient is the streaming
 * answer: it is a POST that answers `text/event-stream`, which EventSource cannot send, so it
 * goes by `fetch` with the cookie and the antiforgery header put on by hand - the same two
 * things Angular's interceptor would have added.
 */
@Injectable({ providedIn: 'root' })
export class StudioApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- themes ---------------------------------------------------------------------------------

  themes(portfolioId: string): Observable<Theme[]> {
    return this.http.get<Theme[]>(`${this.base}/portfolios/${portfolioId}/themes`).pipe(catchError(toProblem));
  }

  /** Refused unless every palette clears WCAG AA. Answers the new id. */
  createTheme(portfolioId: string, body: CreateTheme): Observable<string> {
    return this.http.post<string>(`${this.base}/portfolios/${portfolioId}/themes`, body).pipe(catchError(toProblem));
  }

  theme(id: string): Observable<Theme> {
    return this.http.get<Theme>(`${this.base}/themes/${id}`).pipe(catchError(toProblem));
  }

  updateTheme(id: string, body: UpdateTheme): Observable<void> {
    return this.http.put<void>(`${this.base}/themes/${id}`, body).pipe(catchError(toProblem));
  }

  /** Detaches itself from the portfolio first. */
  deleteTheme(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/themes/${id}`).pipe(catchError(toProblem));
  }

  /** `null` clears it, and the built-in default takes over. */
  applyTheme(portfolioId: string, themeId: string | null): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/theme`, { themeId }).pipe(catchError(toProblem));
  }

  themeRevisions(id: string): Observable<Snapshot[]> {
    return this.http.get<Snapshot[]>(`${this.base}/themes/${id}/revisions`).pipe(catchError(toProblem));
  }

  restoreThemeRevision(id: string, snapshotId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/themes/${id}/revisions/${snapshotId}/restore`, {}).pipe(catchError(toProblem));
  }

  // --- revisions ------------------------------------------------------------------------------

  portfolioRevisions(portfolioId: string): Observable<Snapshot[]> {
    return this.http.get<Snapshot[]>(`${this.base}/portfolios/${portfolioId}/revisions`).pipe(catchError(toProblem));
  }

  /** Content only: the slug, the publication state and the theme are not undone. */
  restorePortfolioRevision(portfolioId: string, snapshotId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/portfolios/${portfolioId}/revisions/${snapshotId}/restore`, {}).pipe(catchError(toProblem));
  }

  labelPortfolioRevision(portfolioId: string, snapshotId: string, label: string | null): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/revisions/${snapshotId}/label`, { label }).pipe(catchError(toProblem));
  }

  workRevisions(workItemId: string): Observable<Snapshot[]> {
    return this.http.get<Snapshot[]>(`${this.base}/work/${workItemId}/revisions`).pipe(catchError(toProblem));
  }

  /** Content only: the slug, the state and the publication date are not undone. */
  restoreWorkRevision(workItemId: string, snapshotId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${workItemId}/revisions/${snapshotId}/restore`, {}).pipe(catchError(toProblem));
  }

  labelWorkRevision(workItemId: string, snapshotId: string, label: string | null): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${workItemId}/revisions/${snapshotId}/label`, { label }).pipe(catchError(toProblem));
  }

  // --- the assistant --------------------------------------------------------------------------

  /** Whether visitors are offered the assistant - the site settings' switch, read on its own. */
  assistantEnabled(portfolioId: string): Observable<boolean> {
    return this.http.get<SiteSettings>(`${this.base}/portfolios/${portfolioId}/site`).pipe(
      map(s => s.assistantEnabled), catchError(toProblem));
  }

  /**
   * Turns the assistant on or off for visitors. The site settings are one document written
   * whole, so they are read first and sent back as they were with only the switch changed -
   * nothing the Site settings screen holds is overwritten with a default.
   */
  setAssistantEnabled(portfolioId: string, on: boolean): Observable<void> {
    const url = `${this.base}/portfolios/${portfolioId}/site`;
    return this.http.get<SiteSettings>(url).pipe(
      switchMap(s => {
        const body: SiteSettingsBody = {
          siteName: s.siteName, defaultMetaTitle: s.defaultMetaTitle ?? null, defaultMetaDescription: s.defaultMetaDescription ?? null,
          defaultOgImageId: s.defaultOgImageId ?? null, faviconId: s.faviconId ?? null, robots: s.robots,
          indexingEnabled: s.indexingEnabled, canonicalHost: s.canonicalHost ?? null, timeZone: s.timeZone,
          assistantEnabled: on
        };
        return this.http.put<void>(url, body);
      }),
      catchError(toProblem));
  }

  /** Every conversation on the portfolio, visitors' and the owner's, newest activity first; `take` is 1..200. */
  conversations(portfolioId: string, take = 50): Observable<ConversationSummary[]> {
    const params = new HttpParams().set('take', take);
    return this.http.get<ConversationSummary[]>(`${this.base}/portfolios/${portfolioId}/assistant/conversations`, { params }).pipe(catchError(toProblem));
  }

  /** One transcript, whole, read as the owner - no session key needed, and nothing can be sent. */
  readConversation(portfolioId: string, id: string): Observable<Conversation> {
    return this.http.get<Conversation>(`${this.base}/portfolios/${portfolioId}/assistant/conversations/${id}`).pipe(catchError(toProblem));
  }

  /** The face is decided by the cookie: the owner of the portfolio gets the owner's copilot. */
  startConversation(portfolioSlug: string, sessionKey: string): Observable<Conversation> {
    return this.http.post<Conversation>(`${this.base}/assistant/conversations`, { portfolioSlug, sessionKey }).pipe(catchError(toProblem));
  }

  /** The live conversation, by the key it was started with; a wrong key answers not-found. */
  conversation(id: string, sessionKey: string): Observable<Conversation> {
    const params = new HttpParams().set('sessionKey', sessionKey);
    return this.http.get<Conversation>(`${this.base}/assistant/conversations/${id}`, { params }).pipe(catchError(toProblem));
  }

  /** Deletes the transcript rather than archiving it. */
  endConversation(id: string, sessionKey: string): Observable<void> {
    const params = new HttpParams().set('sessionKey', sessionKey);
    return this.http.delete<void>(`${this.base}/assistant/conversations/${id}`, { params }).pipe(catchError(toProblem));
  }

  sendMessage(id: string, sessionKey: string, text: string): Observable<Conversation> {
    return this.http.post<Conversation>(`${this.base}/assistant/conversations/${id}/messages`, { sessionKey, text }).pipe(catchError(toProblem));
  }

  /** Runs the waiting action through its ordinary handler and answers it with its outcome. */
  confirm(id: string, sessionKey: string): Observable<PendingAction> {
    return this.http.post<PendingAction>(`${this.base}/assistant/conversations/${id}/confirm`, { sessionKey }).pipe(catchError(toProblem));
  }

  reject(id: string, sessionKey: string): Observable<void> {
    return this.http.post<void>(`${this.base}/assistant/conversations/${id}/reject`, { sessionKey }).pipe(catchError(toProblem));
  }

  /**
   * The same exchange as `sendMessage`, answered as server-sent events: `answer` once per
   * sentence, then `citations`, then `proposal` or `outcome`, then `done`. A refusal arrives
   * before the stream starts, as an ordinary problem body, and is thrown as an `ApiProblem`.
   */
  async *stream(id: string, sessionKey: string, text: string, signal?: AbortSignal): AsyncGenerator<StreamEvent> {
    const headers: Record<string, string> = { 'Content-Type': 'application/json', Accept: 'text/event-stream' };
    const xsrf = readCookie('XSRF-TOKEN');
    if (xsrf) headers['X-XSRF-TOKEN'] = xsrf;

    let response: Response;
    try {
      response = await fetch(`${this.base}/assistant/conversations/${id}/messages/stream`, {
        method: 'POST', credentials: 'include', headers, body: JSON.stringify({ sessionKey, text }), signal
      });
    } catch {
      throw problem(0, 'The API could not be reached.', null, 'network.unavailable');
    }

    if (!response.ok || !response.body) {
      let body: Partial<ApiProblem> = {};
      try { body = (await response.json()) as Partial<ApiProblem>; } catch { /* not JSON */ }
      throw problem(response.status, body.title ?? response.statusText ?? 'Request failed', body.detail ?? null,
        body.code ?? (response.status === 401 ? 'auth.required' : `http.${response.status}`), body.traceId);
    }

    const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
    let buffer = '';
    for (;;) {
      const { value, done } = await reader.read();
      if (value) buffer += value.replace(/\r\n/g, '\n');
      let cut: number;
      while ((cut = buffer.indexOf('\n\n')) >= 0) {
        const block = buffer.slice(0, cut);
        buffer = buffer.slice(cut + 2);
        const parsed = parseEvent(block);
        if (parsed) yield parsed;
      }
      if (done) break;
    }
    const tail = parseEvent(buffer);
    if (tail) yield tail;
  }

  // --- copilot --------------------------------------------------------------------------------

  /** `days` is the window the insights read, clamped by the API to 7..90. */
  insights(portfolioId: string, days: number | null): Observable<CopilotInsights> {
    const params = days ? new HttpParams().set('days', days) : undefined;
    return this.http.get<CopilotInsights>(`${this.base}/portfolios/${portfolioId}/copilot/insights`, { params }).pipe(catchError(toProblem));
  }

  /** `create: false` previews the matches without minting a share link. */
  interviewPrep(portfolioId: string, body: InterviewPrepRequest): Observable<InterviewPrep> {
    return this.http.post<InterviewPrep>(`${this.base}/portfolios/${portfolioId}/copilot/interview-prep`, body).pipe(catchError(toProblem));
  }

  // --- CV import ------------------------------------------------------------------------------

  /** A form post with one `file` part, as a browser sends a file. Nothing is written yet. */
  importCv(portfolioId: string, file: File): Observable<CvDraft> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<CvDraft>(`${this.base}/portfolios/${portfolioId}/cv/import`, form).pipe(catchError(toProblem));
  }

  /** Writes the draft, corrected or not; each selected list replaces the current one whole. */
  confirmCv(portfolioId: string, body: CvConfirm): Observable<CvResult> {
    return this.http.post<CvResult>(`${this.base}/portfolios/${portfolioId}/cv/import/confirm`, body).pipe(catchError(toProblem));
  }
}

/** What a failed call says, for the line beside the control that made it. */
export function problemText(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  return p?.detail || p?.title || 'That did not go through.';
}

function problem(status: number, title: string, detail: string | null, code: string, traceId?: string): ApiProblem {
  return { status, title, detail, code, traceId };
}

function readCookie(name: string): string | null {
  if (typeof document === 'undefined') return null;
  const hit = document.cookie.split(';').map(c => c.trim()).find(c => c.startsWith(`${name}=`));
  return hit ? decodeURIComponent(hit.slice(name.length + 1)) : null;
}

function parseEvent(block: string): StreamEvent | null {
  let event = 'message';
  const data: string[] = [];
  for (const line of block.split('\n')) {
    if (line.startsWith('event:')) event = line.slice(6).trim();
    else if (line.startsWith('data:')) data.push(line.slice(5).replace(/^ /, ''));
  }
  if (!data.length) return null;
  try {
    return { event, data: JSON.parse(data.join('\n')) } as StreamEvent;
  } catch {
    return null;
  }
}
