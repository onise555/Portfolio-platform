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
 * The audit log and the outbox are an administrator's reads - payloads carry reset tokens and
 * addresses. The error catalogue and the architecture are public, because they describe the
 * contract rather than the data; they are read here for the owner's convenience. Nothing here
 * writes.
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
  const screens: Record<string, string> = {
    WorkItem: '/admin/work/', SoftwareProject: '/admin/work/', MediaProduction: '/admin/work/', DesignWork: '/admin/work/',
    MediaAsset: '/admin/media/', Feedback: '/admin/feedback/', Page: '/admin/pages/', Thread: '/admin/threads/',
    ShareLink: '/admin/share-links/', PresentationProfile: '/admin/studio/themes/'
  };
  return screens[entityType] ? screens[entityType] + id : null;
}

/** Copies text, and says whether it worked: the clipboard is refused outside a secure context. */
export async function copy(text: string): Promise<boolean> {
  try { await navigator.clipboard.writeText(text); return true; } catch { return false; }
}
