import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type NotificationSettings = Schemas['NotificationSettingsDto'];
export type NotificationPreference = Schemas['NotificationPreferenceDto'];
export type NotificationPreferenceBody = Schemas['NotificationPreferenceRequest'];
export type PushSubscriptionRow = Schemas['PushSubscriptionDto'];
export type PushSubscriptionBody = Schemas['PushSubscriptionRequest'];
export type Suppression = Schemas['SuppressionDto'];
export type SuppressionBody = Schemas['SuppressionRequest'];
export type TelegramLink = Schemas['TelegramLinkDto'];
export type TelegramWebhook = Schemas['TelegramWebhookDto'];
export type Integrations = Schemas['IntegrationsDto'];
export type PushKey = Schemas['PushKeyDto'];

/**
 * The notification routes: who hears what and where, the three addresses the channels need
 * (a Telegram chat, a phone, the browsers), and the list of mail addresses this system has
 * stopped writing to - with the setup around them: which channels the server can send on, a
 * one-time t.me link that connects a chat without anybody copying its id, Telegram's webhook,
 * and the key a browser subscribes to web push with.
 *
 * Settings belong to a portfolio and every route names it; the suppression list belongs to the
 * installation and does not. A kind with no rule is simply not delivered, so "turn a kind off"
 * is a DELETE of its rule rather than a PUT with no channels, which the API refuses.
 */
@Injectable({ providedIn: 'root' })
export class NotificationsApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  private settingsUrl(portfolioId: string): string {
    return `${this.base}/portfolios/${portfolioId}/notifications`;
  }

  // --- settings -------------------------------------------------------------------------------

  /** An empty set before anything is configured, never a 404. */
  settings(portfolioId: string): Observable<NotificationSettings> {
    return this.http.get<NotificationSettings>(this.settingsUrl(portfolioId)).pipe(catchError(toProblem));
  }

  /** One rule per kind; at least one channel. Quiet hours are both ends or neither, as HH:mm. */
  setPreference(portfolioId: string, kind: string, body: NotificationPreferenceBody): Observable<void> {
    return this.http.put<void>(`${this.settingsUrl(portfolioId)}/${encodeURIComponent(kind)}`, body).pipe(catchError(toProblem));
  }

  removePreference(portfolioId: string, kind: string): Observable<void> {
    return this.http.delete<void>(`${this.settingsUrl(portfolioId)}/${encodeURIComponent(kind)}`).pipe(catchError(toProblem));
  }

  // --- addresses ------------------------------------------------------------------------------

  /**
   * A test notice on one channel, sent now: answers how many places it reached (chats, numbers,
   * browsers). Refused per channel when the server lacks it or the portfolio has nowhere to send.
   */
  sendTest(portfolioId: string, channel: string): Observable<{ channel: string; delivered: number }> {
    return this.http.post<{ channel: string; delivered: number }>(`${this.settingsUrl(portfolioId)}/test`, { channel }).pipe(catchError(toProblem));
  }

  /** A t.me link with a one-time code; starting the bot from it connects that chat. Ten minutes. */
  telegramLink(portfolioId: string): Observable<TelegramLink> {
    return this.http.post<TelegramLink>(`${this.settingsUrl(portfolioId)}/telegram/link`, {}).pipe(catchError(toProblem));
  }

  /** A chat connected by its id, for when Telegram cannot reach the site to deliver Start. */
  connectTelegram(portfolioId: string, chatId: string): Observable<void> {
    return this.http.put<void>(`${this.settingsUrl(portfolioId)}/telegram`, { chatId }).pipe(catchError(toProblem));
  }

  disconnectTelegram(portfolioId: string): Observable<void> {
    return this.http.delete<void>(`${this.settingsUrl(portfolioId)}/telegram`).pipe(catchError(toProblem));
  }

  /** E.164; spaces, dashes, dots and brackets are dropped by the server before it checks. */
  setPhone(portfolioId: string, phoneNumber: string): Observable<void> {
    return this.http.put<void>(`${this.settingsUrl(portfolioId)}/phone`, { phoneNumber }).pipe(catchError(toProblem));
  }

  clearPhone(portfolioId: string): Observable<void> {
    return this.http.delete<void>(`${this.settingsUrl(portfolioId)}/phone`).pipe(catchError(toProblem));
  }

  /** Answers with the subscription id; the same endpoint again answers with the same id. */
  addPushSubscription(portfolioId: string, body: PushSubscriptionBody): Observable<string> {
    return this.http.post<string>(`${this.settingsUrl(portfolioId)}/push-subscriptions`, body).pipe(catchError(toProblem));
  }

  removePushSubscription(portfolioId: string, subscriptionId: string): Observable<void> {
    return this.http.delete<void>(`${this.settingsUrl(portfolioId)}/push-subscriptions/${subscriptionId}`).pipe(catchError(toProblem));
  }

  // --- the server's side ----------------------------------------------------------------------

  /** Which channels the server can send on; no secrets. */
  integrations(): Observable<Integrations> {
    return this.http.get<Integrations>(`${this.base}/integrations`).pipe(catchError(toProblem));
  }

  /** Telegram's own account of the webhook. Administrators only. */
  telegramWebhook(): Observable<TelegramWebhook> {
    return this.http.get<TelegramWebhook>(`${this.base}/integrations/telegram/webhook`).pipe(catchError(toProblem));
  }

  /** setWebhook at the canonical host with the configured secret, then read back. */
  registerTelegramWebhook(): Observable<TelegramWebhook> {
    return this.http.put<TelegramWebhook>(`${this.base}/integrations/telegram/webhook`, {}).pipe(catchError(toProblem));
  }

  /** The VAPID public key, public by design; 404 `webpush.key_not_found` when the server has none. */
  pushKey(): Observable<PushKey> {
    return this.http.get<PushKey>(`${this.base}/public/push/key`).pipe(catchError(toProblem));
  }

  // --- suppressions ---------------------------------------------------------------------------

  /** Active first, then by when; expired soft bounces stay as history. */
  suppressions(): Observable<Suppression[]> {
    return this.http.get<Suppression[]>(`${this.base}/suppressions`).pipe(catchError(toProblem));
  }

  /** Suppressing an address already on the list escalates it; a repeated soft bounce becomes hard. */
  suppress(body: SuppressionBody): Observable<void> {
    return this.http.post<void>(`${this.base}/suppressions`, body).pipe(catchError(toProblem));
  }

  /** A complaint cannot be lifted; the API answers `suppression.complaint`. */
  lift(address: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/suppressions/${encodeURIComponent(address)}`).pipe(catchError(toProblem));
  }
}
