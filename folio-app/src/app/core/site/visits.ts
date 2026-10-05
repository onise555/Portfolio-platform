import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { filter } from 'rxjs';
import { API_ORIGIN } from '../api/api-origin';
import type { components } from '../api/schema';
import { PORTFOLIO_SLUG } from './site';

type Schemas = components['schemas'];
type VisitBatch = Schemas['VisitBatchRequest'];
type PageVisit = Schemas['PageVisitDto'];
type InteractionEvent = Schemas['InteractionEventDto'];

/** SPEC 4.1's events, by the domain's names. */
export type VisitEvent =
  | 'WorkOpened' | 'BlockRead' | 'VideoProgress' | 'CvDownloaded' | 'ExternalClick'
  | 'FormStarted' | 'FormAbandoned' | 'ChatStarted' | 'ShareLinkOpened';

/** The domain's limits, so a long visit is trimmed here rather than refused there. */
const LIMITS = { sessionId: 64, path: 512, subject: 200, utm: 100, pages: 200, events: 500 } as const;
const FLUSH_MS = 30_000;
/** Paths that are not the site: the owner's zone and the page the reset email links to. */
const NOT_THE_SITE = /^\/(admin|reset-password)(\/|\?|$)/;

/**
 * The visit beacon: which pages a reader read, for how long and how far down, and the few things
 * SPEC 4.1 counts - a piece opened, the CV taken, a link followed out, a form begun, a chat
 * started, a share link arrived through.
 *
 * The privacy line is SPEC 4.1's and it is drawn here, in the browser, before anything is sent:
 * no cookie (the route sets none and is exempt from the antiforgery cookie), no address, no
 * fingerprint, no recording. The session id is random and lives in this tab's sessionStorage,
 * so it ends when the tab does and is never the same across tabs or visits; nothing is kept in
 * localStorage, which is why a visit never says it is a return. The viewport goes as the middle
 * of its bucket rather than its width, the referrer only as the browser's own Referer header
 * (the server keeps the host), and a browser that sends Do Not Track or Global Privacy Control is
 * not counted at all.
 *
 * Batched, and each batch carries only what is new, because the server adds a batch to the
 * session rather than replacing it: a page goes once, when the reader leaves it, with the time it
 * was actually on screen; events go as they happen. What has gathered is sent every thirty
 * seconds, when the tab is hidden, and - with the page still open closed off - by `sendBeacon`
 * when the page goes away, the one moment a normal request would be cut off. The server render
 * never runs any of this.
 */
@Injectable({ providedIn: 'root' })
export class VisitBeacon {
  private readonly document = inject(DOCUMENT);
  private readonly router = inject(Router);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly url = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1/public/portfolios/${inject(PORTFOLIO_SLUG)}/visits`;

  private sessionId = '';
  private startedAt = '';
  private utm: { source: string | null; medium: string | null; campaign: string | null } = { source: null, medium: null, campaign: null };

  /** Pages left and events seen since the last batch went. */
  private pages: PageVisit[] = [];
  private events: InteractionEvent[] = [];
  /** How many of each this visit has sent, against the domain's caps. */
  private sentPages = 0;
  private sentEvents = 0;
  private current: { path: string; at: string; visibleMs: number; since: number | null; maxScroll: number } | null = null;
  private started = false;

  /** Called once, by the shell, in the browser. */
  start(): void {
    if (!this.browser || this.started || !this.allowed()) return;
    this.started = true;
    const win = this.document.defaultView!;

    this.sessionId = this.session(win);
    this.startedAt = new Date().toISOString();
    this.utm = this.readUtm(win.location.search);

    this.router.events.pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd)).subscribe(e => this.navigated(e.urlAfterRedirects));
    // A page rendered in the browser alone paints before its first navigation ends, and until
    // then the router's address is '/': read now, every visit to the admin counted one to Home.
    if (this.router.navigated) this.navigated(this.router.url);

    win.addEventListener('scroll', () => this.scrolled(), { passive: true });
    this.document.addEventListener('visibilitychange', () => {
      if (this.document.visibilityState === 'hidden') { this.pause(); this.flush(false, true); } else this.resume();
    });
    // Leaving for good: the open page is closed off and everything goes by beacon.
    win.addEventListener('pagehide', () => { this.close(); this.flush(true, true); });
    // A link out is counted by its host, the only part of it that says anything without saying who.
    this.document.addEventListener('click', e => this.clicked(e), { capture: true });
    win.setInterval(() => this.flush(false, false), FLUSH_MS);
  }

  /** For a component that knows something happened: a form begun, a chat started. */
  event(kind: VisitEvent, subject?: string | null, value?: number | null): void {
    if (!this.started || this.sentEvents + this.events.length >= LIMITS.events) return;
    this.events.push({ kind, subject: subject ? subject.slice(0, LIMITS.subject) : null, value: value ?? null, at: new Date().toISOString() });
  }

  private navigated(url: string): void {
    const path = url.split('#')[0].split('?')[0] || '/';
    if (this.current?.path === path) return;
    this.close();
    if (NOT_THE_SITE.test(path) || this.sentPages + this.pages.length >= LIMITS.pages) { this.current = null; return; }
    this.current = { path: path.slice(0, LIMITS.path), at: new Date().toISOString(), visibleMs: 0, since: this.visible() ? Date.now() : null, maxScroll: 0 };
    this.scrolled();

    const work = /^\/(?:s\/[^/]+\/)?work\/([^/]+)$/.exec(path);
    if (work) this.event('WorkOpened', decodeURIComponent(work[1]));
    const share = /^\/s\/[^/]+$/.exec(path);
    if (share) this.event('ShareLinkOpened');
    if (path === '/cv') this.event('CvDownloaded');
  }

  /** The page being left goes into the list with the time it was actually on screen. */
  private close(): void {
    const c = this.current;
    if (!c) return;
    this.pause();
    this.pages.push({ path: c.path, dwellMs: Math.round(c.visibleMs), maxScroll: c.maxScroll, at: c.at });
    this.current = null;
  }

  private pause(): void {
    const c = this.current;
    if (c?.since != null) { c.visibleMs += Date.now() - c.since; c.since = null; }
  }

  private resume(): void {
    const c = this.current;
    if (c && c.since == null) c.since = Date.now();
  }

  private scrolled(): void {
    const c = this.current;
    if (!c) return;
    const el = this.document.documentElement;
    const room = el.scrollHeight - el.clientHeight;
    const depth = room <= 0 ? 100 : Math.round(((this.document.defaultView?.scrollY ?? 0) / room) * 100);
    if (depth > c.maxScroll) c.maxScroll = Math.min(100, Math.max(0, depth));
  }

  private clicked(e: MouseEvent): void {
    const link = (e.target as Element | null)?.closest?.('a[href]') as HTMLAnchorElement | null;
    if (!link) return;
    try {
      const to = new URL(link.href, this.document.baseURI);
      if (/^https?:$/.test(to.protocol) && to.host !== this.document.location.host) this.event('ExternalClick', to.host);
      else if (to.protocol === 'mailto:') this.event('ExternalClick', 'mail');
    } catch { /* not a link a reader can follow */ }
  }

  /**
   * What has gathered since the last batch. `final` is a page on its way out, which only a beacon
   * outlives; `hidden` sends even a lone event, because a hidden tab may never be seen again.
   */
  private flush(final: boolean, hidden: boolean): void {
    if (!this.pages.length && !this.events.length) return;
    if (!final && !hidden && !this.pages.length && this.events.length < 3) return;

    const pages = this.pages;
    const events = this.events;
    this.pages = [];
    this.events = [];
    this.sentPages += pages.length;
    this.sentEvents += events.length;

    const body: VisitBatch = {
      sessionId: this.sessionId,
      startedAt: this.startedAt,
      device: this.device(),
      viewportWidth: this.viewport(),
      connection: this.connection(),
      returning: false,
      utmSource: this.utm.source,
      utmMedium: this.utm.medium,
      utmCampaign: this.utm.campaign,
      pages,
      events
    };
    const json = JSON.stringify(body);

    const nav = this.document.defaultView?.navigator;
    if (final) {
      // A browser that will not queue a JSON beacon throws or answers false; the keepalive fetch
      // below outlives the page as well, in every browser that has it.
      try {
        if (nav?.sendBeacon?.(this.url, new Blob([json], { type: 'application/json' }))) return;
      } catch { /* fall through to fetch */ }
    }
    void fetch(this.url, { method: 'POST', body: json, headers: { 'Content-Type': 'application/json' }, keepalive: true, credentials: 'omit' })
      .then(r => { if (!r.ok && r.status >= 500) this.requeue(pages, events); })
      .catch(() => this.requeue(pages, events));
  }

  /** A batch the network lost goes back at the front of the queue; one the API refused does not. */
  private requeue(pages: PageVisit[], events: InteractionEvent[]): void {
    this.pages = [...pages, ...this.pages];
    this.events = [...events, ...this.events];
    this.sentPages -= pages.length;
    this.sentEvents -= events.length;
  }

  private allowed(): boolean {
    const nav = this.document.defaultView?.navigator as (Navigator & { globalPrivacyControl?: boolean }) | undefined;
    return !!nav && nav.doNotTrack !== '1' && nav.globalPrivacyControl !== true;
  }

  /** Random, per tab, gone with the tab. */
  private session(win: Window): string {
    const key = 'folio.visit';
    try {
      const held = win.sessionStorage.getItem(key);
      if (held && held.length <= LIMITS.sessionId) return held;
      const made = win.crypto.randomUUID();
      win.sessionStorage.setItem(key, made);
      return made;
    } catch {
      return win.crypto.randomUUID();
    }
  }

  private readUtm(search: string): { source: string | null; medium: string | null; campaign: string | null } {
    const q = new URLSearchParams(search);
    const one = (k: string) => q.get(k)?.trim().slice(0, LIMITS.utm) || null;
    return { source: one('utm_source'), medium: one('utm_medium'), campaign: one('utm_campaign') };
  }

  /** Three classes and no more: SPEC 4.1 says a finer one is a fingerprint by another name. */
  private device(): string {
    const win = this.document.defaultView!;
    const width = win.innerWidth;
    const coarse = win.matchMedia?.('(pointer: coarse)').matches ?? false;
    return width < 640 ? 'Phone' : coarse && width < 1280 ? 'Tablet' : 'Desktop';
  }

  /** The middle of the width's bucket, so the exact width never leaves the browser. */
  private viewport(): number {
    const width = this.document.defaultView?.innerWidth ?? 1024;
    return width < 640 ? 400 : width < 1024 ? 800 : width < 1440 ? 1200 : 1600;
  }

  private connection(): string | null {
    const c = (this.document.defaultView?.navigator as Navigator & { connection?: { effectiveType?: string } }).connection;
    switch (c?.effectiveType) {
      case 'slow-2g': case '2g': return 'Slow';
      case '3g': return 'Moderate';
      case '4g': return 'Fast';
      default: return null;
    }
  }

  private visible(): boolean { return this.document.visibilityState !== 'hidden'; }
}
