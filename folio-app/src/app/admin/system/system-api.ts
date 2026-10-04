import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, throwError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem, Page } from '../../core/api/models';
import type { components } from '../../core/api/schema';

type Schemas = components['schemas'];

// --- notifications ----------------------------------------------------------------------------
export type NotificationSettings = Schemas['NotificationSettingsDto'];
export type NotificationPreference = Schemas['NotificationPreferenceDto'];
export type NotificationPreferenceRequest = Schemas['NotificationPreferenceRequest'];
export type PushSubscription = Schemas['PushSubscriptionDto'];
export type Suppression = Schemas['SuppressionDto'];
export type SuppressionRequest = Schemas['SuppressionRequest'];

// --- copilot and the assistant ----------------------------------------------------------------
export type CopilotInsights = Schemas['CopilotInsightsDto'];
export type Insight = Schemas['InsightDto'];
export type InterviewPrepRequest = Schemas['InterviewPrepRequest'];
export type InterviewPrep = Schemas['InterviewPrepDto'];
export type Conversation = Schemas['ConversationDto'];
export type ConversationTurn = Schemas['ConversationTurnDto'];
export type PendingAction = Schemas['PendingActionDto'];
export type ToolOutcome = Schemas['ToolOutcomeDto'];
export type ConversationSummary = Schemas['ConversationSummaryDto'];
export type FeedbackAuthorExport = Schemas['FeedbackAuthorExportDto'];

// --- imports ----------------------------------------------------------------------------------
export type CvDraft = Schemas['CvImportDraftDto'];
export type CvExperience = Schemas['ExperienceDto'];
export type CvEducation = Schemas['EducationDto'];
export type CvSkill = Schemas['CvSkillDraftDto'];
export type CvImportResult = Schemas['CvImportResultDto'];
export type RepositoryDraft = Schemas['RepositoryDraftDto'];
export type RepositoryImportResult = Schemas['RepositoryImportResultDto'];
export type Discipline = Schemas['DisciplineDto'];

// --- revisions, audit, outbox -----------------------------------------------------------------
export type Snapshot = Schemas['ContentSnapshotDto'];
export type AuditEntry = Schemas['AuditEntryDto'];
export type OutboxMessage = Schemas['OutboxMessageDto'];
export type OutboxView = 'pending' | 'parked' | 'all';
export type Theme = Schemas['ThemeDto'];
export type WorkSummary = Schemas['WorkItemSummaryDto'];

// --- account and users ------------------------------------------------------------------------
export type Passkey = Schemas['PasskeyDto'];
export type CeremonyStart = Schemas['CeremonyStartDto'];
export type UserPreferences = Schemas['UserPreferencesRequest'];
export type User = Schemas['UserDto'];
export type RegisterUser = Schemas['RegisterUserRequest'];
export type UpdateUser = Schemas['UpdateUserRequest'];

// --- media collections, export ----------------------------------------------------------------
export type MediaCollection = Schemas['MediaCollectionDto'];
export type MediaCollectionRequest = Schemas['MediaCollectionRequest'];
export type MediaAsset = Schemas['MediaAssetDto'];
export type PortfolioExport = Schemas['PortfolioExportDto'];

/** The vocabularies the API's enums use; the screens offer these and never invent one. */
export const NOTIFICATION_KINDS = ['NewFeedback', 'HighIntentVisitor', 'ShareLinkOpened', 'CvRequested', 'ChatHandoff', 'BuildFailed', 'LinkRotted', 'WeeklyDigest'] as const;
export const CHANNELS = ['Telegram', 'Email', 'Sms', 'WebPush'] as const;
export const URGENCIES = ['Low', 'Normal', 'High'] as const;
export const SUPPRESSION_REASONS = ['HardBounce', 'SoftBounce', 'Complaint', 'Unsubscribed'] as const;
export const USER_ROLES = ['Administrator', 'Owner', 'Collaborator'] as const;
export const COLLECTION_KINDS = ['Board', 'Gallery', 'References', 'Loose'] as const;
export const EMPLOYMENT_TYPES = ['FullTime', 'PartTime', 'Freelance', 'Contract', 'Internship', 'SelfEmployed'] as const;
export const SKILL_TIERS = ['Primary', 'Secondary'] as const;
export const SKILL_LEVELS = ['Learning', 'Familiar', 'Proficient', 'Advanced', 'Expert'] as const;

/**
 * The system side of the owner's API: notifications, the copilot and the assistant, the
 * imports, revisions, the audit log and the outbox, the account, the users, media collections,
 * the export. One method per route, named for what the owner does. Same cookie, same
 * antiforgery header, same `ApiProblem` as `AdminApi`; this file exists so that service stays
 * the editor's and this one the operator's.
 */
@Injectable({ providedIn: 'root' })
export class SystemApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- notifications --------------------------------------------------------------------------

  notifications(portfolioId: string): Observable<NotificationSettings> {
    return this.get(`/portfolios/${portfolioId}/notifications`);
  }
  setTelegram(portfolioId: string, chatId: string): Observable<void> {
    return this.put(`/portfolios/${portfolioId}/notifications/telegram`, { chatId });
  }
  clearTelegram(portfolioId: string): Observable<void> {
    return this.delete(`/portfolios/${portfolioId}/notifications/telegram`);
  }
  setPhone(portfolioId: string, phoneNumber: string): Observable<void> {
    return this.put(`/portfolios/${portfolioId}/notifications/phone`, { phoneNumber });
  }
  clearPhone(portfolioId: string): Observable<void> {
    return this.delete(`/portfolios/${portfolioId}/notifications/phone`);
  }
  addPushSubscription(portfolioId: string, body: Schemas['PushSubscriptionRequest']): Observable<string> {
    return this.post(`/portfolios/${portfolioId}/notifications/push-subscriptions`, body);
  }
  removePushSubscription(portfolioId: string, subscriptionId: string): Observable<void> {
    return this.delete(`/portfolios/${portfolioId}/notifications/push-subscriptions/${subscriptionId}`);
  }
  setPreference(portfolioId: string, kind: string, body: NotificationPreferenceRequest): Observable<void> {
    return this.put(`/portfolios/${portfolioId}/notifications/${kind}`, body);
  }
  clearPreference(portfolioId: string, kind: string): Observable<void> {
    return this.delete(`/portfolios/${portfolioId}/notifications/${kind}`);
  }
  suppressions(): Observable<Suppression[]> {
    return this.get('/suppressions');
  }
  addSuppression(body: SuppressionRequest): Observable<void> {
    return this.post('/suppressions', body);
  }
  /** A complaint cannot be lifted; the API says so when asked. */
  liftSuppression(address: string): Observable<void> {
    return this.delete(`/suppressions/${encodeURIComponent(address)}`);
  }

  // --- the copilot ----------------------------------------------------------------------------

  insights(portfolioId: string, days?: number): Observable<CopilotInsights> {
    let params = new HttpParams();
    if (days) params = params.set('days', days);
    return this.get(`/portfolios/${portfolioId}/copilot/insights`, params);
  }
  /** `create: false` previews the matches without minting a share link. */
  interviewPrep(portfolioId: string, body: InterviewPrepRequest): Observable<InterviewPrep> {
    return this.post(`/portfolios/${portfolioId}/copilot/interview-prep`, body);
  }

  // --- the assistant, as the owner ------------------------------------------------------------

  startConversation(portfolioSlug: string, sessionKey: string): Observable<Conversation> {
    return this.post('/assistant/conversations', { portfolioSlug, sessionKey });
  }
  conversation(id: string, sessionKey: string): Observable<Conversation> {
    return this.get(`/assistant/conversations/${id}`, new HttpParams().set('sessionKey', sessionKey));
  }
  send(id: string, sessionKey: string, text: string): Observable<Conversation> {
    return this.post(`/assistant/conversations/${id}/messages`, { sessionKey, text });
  }
  confirmAction(id: string, sessionKey: string): Observable<PendingAction> {
    return this.post(`/assistant/conversations/${id}/confirm`, { sessionKey });
  }
  rejectAction(id: string, sessionKey: string): Observable<void> {
    return this.post(`/assistant/conversations/${id}/reject`, { sessionKey });
  }
  /** "I'll pass this on": the message and the transcript's tail become a private note in the queue. */
  handoff(id: string, sessionKey: string, message: string): Observable<string> {
    return this.post(`/assistant/conversations/${id}/handoff`, { sessionKey, message });
  }
  /** The owner's view: every conversation visitors and the owner have had with the assistant. */
  conversations(portfolioId: string): Observable<ConversationSummary[]> {
    return this.get(`/portfolios/${portfolioId}/assistant/conversations`);
  }
  /** One transcript, whole, without a session key: the owner's right to read. */
  transcript(portfolioId: string, conversationId: string): Observable<Conversation> {
    return this.get(`/portfolios/${portfolioId}/assistant/conversations/${conversationId}`);
  }
  dropConversation(id: string, sessionKey: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/assistant/conversations/${id}`, { params: new HttpParams().set('sessionKey', sessionKey) }).pipe(catchError(toProblem));
  }

  // --- imports --------------------------------------------------------------------------------

  importCv(portfolioId: string, file: File): Observable<CvDraft> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.post(`/portfolios/${portfolioId}/cv/import`, form);
  }
  confirmCv(portfolioId: string, body: Schemas['ConfirmCvImportRequest']): Observable<CvImportResult> {
    return this.post(`/portfolios/${portfolioId}/cv/import/confirm`, body);
  }
  draftFromRepository(portfolioId: string, repositoryUrl: string): Observable<RepositoryDraft> {
    return this.post(`/portfolios/${portfolioId}/work/from-repository`, { repositoryUrl });
  }
  confirmRepository(portfolioId: string, body: Schemas['ConfirmRepositoryDraftRequest']): Observable<RepositoryImportResult> {
    return this.post(`/portfolios/${portfolioId}/work/from-repository/confirm`, body);
  }
  disciplines(): Observable<Discipline[]> {
    return this.get('/disciplines');
  }

  // --- revisions ------------------------------------------------------------------------------

  portfolioRevisions(portfolioId: string): Observable<Snapshot[]> {
    return this.get(`/portfolios/${portfolioId}/revisions`);
  }
  labelPortfolioRevision(portfolioId: string, snapshotId: string, label: string | null): Observable<void> {
    return this.put(`/portfolios/${portfolioId}/revisions/${snapshotId}/label`, { label });
  }
  restorePortfolioRevision(portfolioId: string, snapshotId: string): Observable<void> {
    return this.post(`/portfolios/${portfolioId}/revisions/${snapshotId}/restore`, {});
  }
  workRevisions(workItemId: string): Observable<Snapshot[]> {
    return this.get(`/work/${workItemId}/revisions`);
  }
  labelWorkRevision(workItemId: string, snapshotId: string, label: string | null): Observable<void> {
    return this.put(`/work/${workItemId}/revisions/${snapshotId}/label`, { label });
  }
  restoreWorkRevision(workItemId: string, snapshotId: string): Observable<void> {
    return this.post(`/work/${workItemId}/revisions/${snapshotId}/restore`, {});
  }
  themeRevisions(themeId: string): Observable<Snapshot[]> {
    return this.get(`/themes/${themeId}/revisions`);
  }
  restoreThemeRevision(themeId: string, snapshotId: string): Observable<void> {
    return this.post(`/themes/${themeId}/revisions/${snapshotId}/restore`, {});
  }
  themes(portfolioId: string): Observable<Theme[]> {
    return this.get(`/portfolios/${portfolioId}/themes`);
  }
  work(portfolioId: string): Observable<Page<WorkSummary>> {
    return this.get(`/portfolios/${portfolioId}/work`, new HttpParams().set('page', 1).set('size', 200));
  }

  // --- audit and outbox -----------------------------------------------------------------------

  audit(filter: { entityType?: string; entityId?: string; page: number; size: number }): Observable<Page<AuditEntry>> {
    let params = new HttpParams().set('page', filter.page).set('size', filter.size);
    if (filter.entityType) params = params.set('entityType', filter.entityType);
    if (filter.entityId) params = params.set('entityId', filter.entityId);
    return this.get('/audit', params);
  }
  outbox(view: OutboxView, page: number, size: number): Observable<Page<OutboxMessage>> {
    return this.get('/outbox', new HttpParams().set('view', view).set('page', page).set('size', size));
  }

  // --- the account ----------------------------------------------------------------------------

  changePassword(currentPassword: string, newPassword: string): Observable<void> {
    return this.post('/auth/password', { currentPassword, newPassword });
  }
  /** An owner resets anyone's: no current password, the user's id instead. */
  resetPassword(userId: string, newPassword: string): Observable<void> {
    return this.post('/auth/password', { userId, newPassword });
  }
  enableTwoFactor(secret: string): Observable<void> {
    return this.post('/auth/two-factor', { secret });
  }
  disableTwoFactor(): Observable<void> {
    return this.delete('/auth/two-factor');
  }
  passkeys(): Observable<Passkey[]> {
    return this.get('/auth/passkeys');
  }
  beginPasskey(): Observable<CeremonyStart> {
    return this.post('/auth/passkeys/register/begin', {});
  }
  completePasskey(handle: string, responseJson: string, name: string | null): Observable<void> {
    return this.post('/auth/passkeys/register/complete', { handle, responseJson, name });
  }
  removePasskey(credentialId: string): Observable<void> {
    return this.delete(`/auth/passkeys/${encodeURIComponent(credentialId)}`);
  }
  setPreferences(body: UserPreferences): Observable<void> {
    return this.put('/users/me/preferences', body);
  }

  // --- users ----------------------------------------------------------------------------------

  users(): Observable<User[]> {
    return this.get('/users');
  }
  user(id: string): Observable<User> {
    return this.get(`/users/${id}`);
  }
  createUser(body: RegisterUser): Observable<string> {
    return this.post('/users', body);
  }
  updateUser(id: string, body: UpdateUser): Observable<void> {
    return this.put(`/users/${id}`, body);
  }
  suspendUser(id: string, reason: string | null): Observable<void> {
    return this.post(`/users/${id}/suspend`, { reason });
  }
  reactivateUser(id: string): Observable<void> {
    return this.post(`/users/${id}/reactivate`, {});
  }
  unlockUser(id: string): Observable<void> {
    return this.post(`/users/${id}/unlock`, {});
  }

  // --- media collections ----------------------------------------------------------------------

  collections(): Observable<MediaCollection[]> {
    return this.get('/media/collections');
  }
  createCollection(body: MediaCollectionRequest): Observable<string> {
    return this.post('/media/collections', body);
  }
  updateCollection(id: string, body: MediaCollectionRequest): Observable<void> {
    return this.put(`/media/collections/${id}`, body);
  }
  /** Order is position; the answer is the count kept. */
  setCollectionItems(id: string, mediaIds: string[]): Observable<number> {
    return this.put(`/media/collections/${id}/items`, { mediaIds });
  }
  deleteCollection(id: string): Observable<void> {
    return this.delete(`/media/collections/${id}`);
  }
  media(): Observable<Page<MediaAsset>> {
    return this.get('/media', new HttpParams().set('page', 1).set('size', 200));
  }
  mediaUrl(storageKey: string): string {
    return storageKey.startsWith('/') ? storageKey : `/media/${storageKey}`;
  }

  // --- export and schemas ---------------------------------------------------------------------

  export(portfolioId: string): Observable<PortfolioExport> {
    return this.get(`/portfolios/${portfolioId}/export`);
  }
  /** Everything held about one feedback author, for a subject access request; nothing held is a success. */
  feedbackAuthor(portfolioId: string, email: string): Observable<FeedbackAuthorExport> {
    return this.get(`/portfolios/${portfolioId}/feedback/authors/${encodeURIComponent(email)}/export`);
  }
  compositionSchema(): Observable<string> {
    return this.http.get(`${this.base}/schemas/composition`, { responseType: 'text' }).pipe(catchError(toProblem));
  }

  // --- the verbs ------------------------------------------------------------------------------

  private get<T>(path: string, params?: HttpParams): Observable<T> {
    return this.http.get<T>(`${this.base}${path}`, { params }).pipe(catchError(toProblem));
  }
  private post<T>(path: string, body: unknown): Observable<T> {
    return this.http.post<T>(`${this.base}${path}`, body).pipe(catchError(toProblem));
  }
  private put<T>(path: string, body: unknown): Observable<T> {
    return this.http.put<T>(`${this.base}${path}`, body).pipe(catchError(toProblem));
  }
  private delete<T>(path: string): Observable<T> {
    return this.http.delete<T>(`${this.base}${path}`).pipe(catchError(toProblem));
  }
}

/** The same translation `AdminApi` makes: the body's stable code, or one for the transport. */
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
