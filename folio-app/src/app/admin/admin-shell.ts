import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { SeoWriter } from '../core/site/seo';
import { AdminSession } from './admin-session';

/**
 * The owner's shell: a sidebar in groups, who is signed in, the way out. Hidden by design: no
 * public page links here, every screen is `noindex`, and the server adds `X-Robots-Tag` on the
 * path, so the door exists only for the person who knows it is there. The public site's header
 * is not here - this is a workroom, and the way back to the site is one link.
 */
@Component({
  selector: 'folio-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="shell">
      <header class="shell__bar">
        <a class="shell__brand" routerLink="/admin">Folio</a>
        <button type="button" class="shell__menu" (click)="open.set(!open())" [attr.aria-expanded]="open()" aria-controls="admin-nav">Menu</button>
      </header>
      <aside class="shell__side" [class.shell__side--open]="open()" id="admin-nav">
        <a class="shell__brand shell__brand--side" routerLink="/admin">Folio</a>
        <nav class="shell__nav" aria-label="Admin">
          @for (g of groups; track g.name) {
            <p class="shell__group">{{ g.name }}</p>
            @for (l of g.links; track l.path) {
              <a [routerLink]="l.path" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: l.path === '/admin' }" (click)="open.set(false)">{{ l.label }}</a>
            }
          }
        </nav>
        <div class="shell__foot">
          @if (session.user(); as u) {
            <p class="shell__who">{{ u.displayName || u.email }}</p>
          }
          @if (session.portfolio(); as p) {
            <a [routerLink]="'/'" class="shell__link">View the site</a>
          }
          <button type="button" class="shell__link shell__out" (click)="out()">Sign out</button>
        </div>
      </aside>
      <main class="shell__main">
        <router-outlet />
      </main>
    </div>
  `,
  styles: `
    .shell { display: grid; min-block-size: 100svh; grid-template-columns: minmax(0, 1fr); grid-template-rows: auto 1fr; }
    @media (min-width: 900px) { .shell { grid-template-columns: 232px minmax(0, 1fr); grid-template-rows: 1fr; } }
    .shell__bar { display: flex; align-items: center; justify-content: space-between; padding: var(--folio-space-2) var(--folio-space-4); border-block-end: 1px solid var(--folio-border); background: var(--folio-surface); }
    @media (min-width: 900px) { .shell__bar { display: none; } }
    .shell__menu { font: inherit; min-block-size: 44px; padding: 0 var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: transparent; color: inherit; cursor: pointer; }
    .shell__menu:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .shell__side {
      display: none; align-content: start; gap: var(--folio-space-4);
      padding: var(--folio-space-4);
      border-block-end: 1px solid var(--folio-border);
      background: var(--folio-surface);
    }
    .shell__side--open { display: grid; }
    @media (min-width: 900px) {
      .shell__side { display: grid; position: sticky; top: 0; max-block-size: 100svh; overflow: auto; border-block-end: 0; border-inline-end: 1px solid var(--folio-border); }
    }
    .shell__brand { font-family: var(--folio-font-display); font-weight: 600; text-decoration: none; color: inherit; }
    .shell__brand--side { display: none; }
    @media (min-width: 900px) { .shell__brand--side { display: block; } }
    .shell__nav { display: grid; gap: 2px; }
    .shell__group { margin: var(--folio-space-3) 0 var(--folio-space-1); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .shell__group:first-child { margin-block-start: 0; }
    .shell__nav a { padding: var(--folio-space-2) var(--folio-space-3); min-block-size: 36px; border-radius: var(--folio-radius-2); text-decoration: none; color: var(--folio-text-muted); }
    .shell__nav a:hover { color: var(--folio-text); }
    .shell__nav a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
    .shell__nav a.on { background: color-mix(in oklab, var(--folio-text) 8%, transparent); color: var(--folio-text); font-weight: 500; }
    .shell__foot { display: grid; gap: var(--folio-space-2); font-size: var(--folio-step--1); }
    .shell__who { margin: 0; color: var(--folio-text-muted); }
    .shell__link { font: inherit; color: var(--folio-text); background: none; border: 0; padding: 0; min-block-size: 32px; text-align: start; cursor: pointer; text-decoration: underline; text-decoration-color: color-mix(in oklab, var(--folio-text) 30%, transparent); text-underline-offset: 0.18em; }
    .shell__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .shell__main { padding: var(--folio-space-5) var(--folio-space-4); }
    @media (min-width: 900px) { .shell__main { padding: var(--folio-space-6) var(--folio-space-6); } }
  `
})
export class AdminShell {
  readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly seo = inject(SeoWriter);

  readonly open = signal(false);

  readonly groups: { name: string; links: { path: string; label: string }[] }[] = [
    { name: 'Overview', links: [{ path: '/admin', label: 'Overview' }] },
    { name: 'Content', links: [
      { path: '/admin/work', label: 'Work' },
      { path: '/admin/pages', label: 'Pages' },
      { path: '/admin/threads', label: 'Throughlines' },
      { path: '/admin/media', label: 'Media' },
      { path: '/admin/media-collections', label: 'Collections' }
    ] },
    { name: 'Audience', links: [
      { path: '/admin/feedback', label: 'Feedback' },
      { path: '/admin/share-links', label: 'Share links' },
      { path: '/admin/visitors', label: 'Visitors' },
      { path: '/admin/conversations', label: 'Conversations' }
    ] },
    { name: 'Copilot', links: [
      { path: '/admin/copilot', label: 'Copilot' },
      { path: '/admin/imports', label: 'Imports' }
    ] },
    { name: 'Site', links: [
      { path: '/admin/profile', label: 'Profile' },
      { path: '/admin/settings', label: 'Settings' },
      { path: '/admin/taxonomy', label: 'Vocabulary' },
      { path: '/admin/themes', label: 'Themes' },
      { path: '/admin/redirects', label: 'Redirects' }
    ] },
    { name: 'System', links: [
      { path: '/admin/notifications', label: 'Notifications' },
      { path: '/admin/revisions', label: 'Revisions' },
      { path: '/admin/audit', label: 'Audit' },
      { path: '/admin/account', label: 'Account' },
      { path: '/admin/users', label: 'Users' },
      { path: '/admin/export', label: 'Export' }
    ] }
  ];

  constructor() {
    this.seo.noindex(true);
  }

  async out(): Promise<void> {
    await this.session.signOut();
    await this.router.navigate(['/admin/login']);
  }
}
