import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';
import type { SchemaDoc } from '../shared/schema-browser';

type Schemas = components['schemas'];
export type AuditEntry = Schemas['AuditEntryDto'];
export type AuditPage = Schemas['AuditEntryDtoPage'];
export type OutboxMessage = Schemas['OutboxMessageDto'];
export type OutboxPage = Schemas['OutboxMessageDtoPage'];
export type ErrorEntry = Schemas['ErrorCatalogueEntry'];
export type Architecture = Schemas['ArchitectureDto'];
export type Integrations = Schemas['IntegrationsDto'];
export type TelegramWebhook = Schemas['TelegramWebhookDto'];
export type UserRecord = Schemas['UserDto'];

/** The outbox's three views: what waits, what gave up, and everything. */
export const OUTBOX_VIEWS = [
  { key: 'pending', label: 'Waiting' },
  { key: 'parked', label: 'Gave up' },
  { key: 'all', label: 'Everything' }
] as const;

/** The two webhooks the browser never calls, and how a sender has to sign them. */
export const WEBHOOKS = {
  telegram: { path: '/api/v1/telegram/webhook', header: 'X-Telegram-Bot-Api-Secret-Token', setting: 'Telegram:WebhookSecret' },
  ops: { path: '/api/v1/ops/build-failed', header: 'X-Hub-Signature-256', altHeader: 'X-Folio-Signature', setting: 'Ops:WebhookSecret' }
} as const;

/**
 * The instance looking at itself: the audit log, the outbox, the error contract, the composition
 * schema, the architecture it reports, and which integrations it is configured for.
 *
 * The audit log and the outbox are an administrator's - payloads carry reset tokens and
 * addresses. The error catalogue and the architecture are public, because they describe the
 * contract rather than the data; they are read here for the owner's convenience. One call here
 * writes: sending an outbox message round again (`retryOutbox`), an administrator's too.
 */
@Injectable({ providedIn: 'root' })
export class SystemApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  audit(filter: { entityType?: string | null; entityId?: string | null }, page = 1, size = 50): Observable<AuditPage> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter.entityType) params = params.set('entityType', filter.entityType);
    if (filter.entityId) params = params.set('entityId', filter.entityId);
    return this.http.get<AuditPage>(`${this.base}/audit`, { params }).pipe(catchError(toProblem));
  }

  outbox(view: string, page = 1, size = 50): Observable<OutboxPage> {
    const params = new HttpParams().set('view', view).set('page', page).set('size', size);
    return this.http.get<OutboxPage>(`${this.base}/outbox`, { params }).pipe(catchError(toProblem));
  }

  /**
   * Releases a parked message, or makes a waiting one due now. Refused as
   * `outbox.already_processed` for a delivered one (it would arrive twice) and `outbox.redacted`
   * for one whose credential was cleared when it was parked.
   */
  retryOutbox(messageId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/outbox/${messageId}/retry`, {}).pipe(catchError(toProblem));
  }

  errors(): Observable<ErrorEntry[]> {
    return this.http.get<ErrorEntry[]>(`${this.base}/errors`).pipe(catchError(toProblem));
  }

  compositionSchema(): Observable<SchemaDoc> {
    return this.http.get<SchemaDoc>(`${this.base}/schemas/composition`).pipe(catchError(toProblem));
  }

  architecture(): Observable<Architecture> {
    return this.http.get<Architecture>(`${this.base}/public/architecture`).pipe(catchError(toProblem));
  }

  integrations(): Observable<Integrations> {
    return this.http.get<Integrations>(`${this.base}/integrations`).pipe(catchError(toProblem));
  }

  telegramWebhook(): Observable<TelegramWebhook> {
    return this.http.get<TelegramWebhook>(`${this.base}/integrations/telegram/webhook`).pipe(catchError(toProblem));
  }

  /** Names for the actor ids in the audit log. An administrator's read; anyone else sees ids withheld. */
  users(): Observable<UserRecord[]> {
    return this.http.get<UserRecord[]>(`${this.base}/users`).pipe(catchError(toProblem));
  }
}

/** Where an audited entity can be opened in the admin, when it has a screen of its own. */
export function adminLinkFor(entityType: string, entityId: string): string | null {
  const id = entityId.trim();
  if (!/^[0-9a-f-]{32,36}$/i.test(id)) return null;
  // One owner, one portfolio, one profile screen; and accounts are a list, not a page each.
  const whole: Record<string, string> = {
    Portfolio: '/admin/profile', User: '/admin/account/users', SiteSettings: '/admin/site', NotificationSettings: '/admin/notifications'
  };
  if (whole[entityType]) return whole[entityType];
  const screens: Record<string, string> = {
    WorkItem: '/admin/work/', SoftwareProject: '/admin/work/', MediaProduction: '/admin/work/', DesignWork: '/admin/work/',
    MediaAsset: '/admin/media/', Feedback: '/admin/feedback/', Page: '/admin/pages/', Thread: '/admin/threads/',
    ShareLink: '/admin/share-links/', PresentationProfile: '/admin/studio/themes/'
  };
  return screens[entityType] ? screens[entityType] + withHyphens(id) : null;
}

/** The audit log writes ids without hyphens; the routes read them with. */
function withHyphens(id: string): string {
  if (id.length !== 32) return id;
  return `${id.slice(0, 8)}-${id.slice(8, 12)}-${id.slice(12, 16)}-${id.slice(16, 20)}-${id.slice(20)}`;
}

/** The domain's aggregate names, as the owner would say them. */
const RECORD_NAMES: Record<string, string> = {
  WorkItem: 'Piece of work', SoftwareProject: 'Piece of work', MediaProduction: 'Piece of work', DesignWork: 'Piece of work',
  MediaAsset: 'Media file', MediaCollection: 'Media collection', Feedback: 'Feedback', Page: 'Page', Thread: 'Throughline',
  ShareLink: 'Share link', ShareLinkView: 'Share link opening', PresentationProfile: 'Theme', ContentSnapshot: 'Revision',
  SpecPreset: 'Preset', SiteSettings: 'Site settings', NotificationSettings: 'Notification settings', Redirect: 'Redirect',
  Tag: 'Tag', Technology: 'Technology', Tool: 'Tool', Discipline: 'Practice', User: 'Account', Portfolio: 'Portfolio',
  Conversation: 'Assistant conversation', EmailSuppression: 'Blocked email address', VisitSession: 'Visit',
  VisitDailyRollup: 'Daily visit totals'
};

export function recordName(entityType: string): string {
  return RECORD_NAMES[entityType] ?? sentence(entityType);
}

/** Every kind of record the audit log can name, for its filter: the domain's list, not what one page happened to show. Visits are analytics and are not in it. */
export const RECORD_TYPES: readonly string[] = Object.keys(RECORD_NAMES)
  .filter(t => !['SoftwareProject', 'MediaProduction', 'DesignWork', 'VisitSession', 'VisitDailyRollup'].includes(t));

/** What the database interceptor calls a change, as a verb. */
export function actionName(action: string): string {
  return ({ Added: 'Created', Modified: 'Changed', Deleted: 'Deleted' } as Record<string, string>)[action] ?? sentence(action);
}

/** Bookkeeping columns every change touches; listing them says nothing. */
const NOISE = new Set(['UpdatedAtUtc', 'CreatedAtUtc', 'ConcurrencyStamp', 'Version', '_events', 'DomainEvents']);

/** "LastSeenAt, Score, UpdatedAtUtc, _path" as "last seen at, score, path". */
export function changedNames(changed: string | null | undefined): string {
  if (!changed) return '';
  return changed.split(',').map(p => p.trim()).filter(p => p && !NOISE.has(p))
    .map(p => sentence(p.replace(/^_+/, '')).toLowerCase()).join(', ');
}

/** The outbox's event names, as what happened. */
const EVENT_NAMES: Record<string, string> = {
  BuildFailed: 'A build failed', ConversationHandedOff: 'An assistant conversation was handed to you',
  CvRequested: 'Someone asked for the CV', FeedbackPublished: 'Feedback was published', FeedbackSubmitted: 'New feedback arrived',
  HighIntentVisitor: 'A visitor looked closely', LinkRotted: 'A link stopped working',
  PasswordResetRequested: 'A password reset was asked for', PortfolioContentChanged: 'The portfolio changed',
  PortfolioPublished: 'The site was published', PortfolioSlugChanged: 'The portfolio address changed',
  PortfolioThemeChanged: 'The theme was switched', PortfolioUnpublished: 'The site was taken down',
  PresentationProfileChanged: 'A theme was edited', ProfileUpdated: 'The profile was updated',
  ShareLinkOpened: 'A share link was opened', UserRegistered: 'An account was created', WeeklyDigestDue: 'The weekly digest',
  WorkItemArchived: 'A piece was archived', WorkItemDeleted: 'A piece was deleted', WorkItemPublished: 'A piece was published',
  WorkItemSlugChanged: 'A piece’s address changed', WorkItemUnpublished: 'A piece was unpublished'
};

export function eventName(type: string): string {
  const short = type.split(/[.+]/).pop() ?? type;
  return EVENT_NAMES[short] ?? sentence(short);
}

/** Names of payload members that hold a credential; their values are never drawn. */
const SECRET = /token|secret|password|code|hash|key|signature|otp/i;
const HIDDEN = '•••••• (hidden)';

/**
 * The payload as indented JSON with every credential-shaped member blanked. The API still sends
 * them (masking at the source is on the server's list); the screen does not have to show a live
 * reset token to whoever is looking over the administrator's shoulder.
 */
export function maskedPayload(payload: string): string {
  try {
    return JSON.stringify(JSON.parse(payload), (k, v) => (k && SECRET.test(k) && typeof v === 'string' && v ? HIDDEN : v), 2);
  } catch {
    return payload.replace(/("[^"]*(token|secret|password|code|hash|key|signature|otp)[^"]*"\s*:\s*)"[^"]*"/gi, `$1"${HIDDEN}"`);
  }
}

/** "PasswordResetRequested" as "Password reset requested". */
function sentence(value: string): string {
  const s = value.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/_/g, ' ').toLowerCase();
  return s.charAt(0).toUpperCase() + s.slice(1);
}

/** Copies text, and says whether it worked: the clipboard is refused outside a secure context. */
export async function copy(text: string): Promise<boolean> {
  try { await navigator.clipboard.writeText(text); return true; } catch { return false; }
}
