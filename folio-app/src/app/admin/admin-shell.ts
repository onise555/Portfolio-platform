import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { Icon, IconName } from 'design';
import { AccountAccess } from './account/account-access';
import { AdminSession } from './admin-session';
import { UnsavedPrompt } from './shared/unsaved';

interface NavItem { label: string; path: string; icon: IconName; exact?: boolean; }
interface NavGroup { title: string; items: NavItem[]; }

/**
 * The owner's shell: the screens in a sidebar, grouped by what the owner is doing - making the
 * content, seeing who came, shaping the site, the studio, the settings, and the system looking at
 * itself - who is signed in, and the way out.
 *
 * Every owner route the API has is one of these entries; a screen that is not in this list is
 * a screen the owner cannot find. On a narrow screen the sidebar folds behind a "Menu" button
 * in a top bar and closes itself after a choice. The public site's header is not here: this is
 * a workroom, and the way back to the site is one link.
 */
@Component({
  selector: 'folio-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="shell" [class.shell--open]="open()">
      <header class="shell__bar">
        <a class="shell__brand" routerLink="/admin">Folio <span>admin</span></a>
        <button type="button" class="shell__menu" [attr.aria-expanded]="open()" aria-controls="admin-nav" (click)="open.set(!open())">
          {{ open() ? 'Close' : 'Menu' }}
        </button>
      </header>

      <aside class="shell__side" id="admin-nav">
        <a class="shell__brand shell__brand--side" routerLink="/admin">Folio <span>admin</span></a>
        <nav class="shell__nav" aria-label="Admin">
          @for (g of groups; track g.title) {
            <p class="shell__group">{{ g.title }}</p>
            <ul class="shell__list">
              @for (i of g.items; track i.path) {
                @if (i.path !== '/admin/account/users' || access.canManageUsers()) {
                <li>
                  <a [routerLink]="i.path" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: !!i.exact }" ariaCurrentWhenActive="page">
                    <folio-icon [name]="i.icon" />{{ i.label }}
                  </a>
                </li>
                }
              }
            </ul>
          }
        </nav>
        <div class="shell__foot">
          @if (session.user(); as u) {
            <p class="shell__who">{{ u.displayName || u.email }}</p>
          }
          <a routerLink="/" class="shell__link">View the site</a>
          <button type="button" class="shell__link" (click)="out()">Sign out</button>
        </div>
      </aside>

      <main class="shell__main">
        @if (!session.portfolio()) {
          <p class="shell__first">This account has no portfolio yet. <a routerLink="/admin/portfolio/new">Create it</a>; the other screens fill it in.</p>
        }
        <router-outlet />
      </main>
    </div>

    @if (prompt.question(); as q) {
      <div class="leave" role="presentation" (click)="q.answer(false)">
        <div class="leave__box panel" role="alertdialog" aria-modal="true" aria-labelledby="leave-title" aria-describedby="leave-text" (click)="$event.stopPropagation()" (keydown.escape)="q.answer(false)">
          <h2 class="panel__title" id="leave-title">Leave without saving?</h2>
          <p class="note" id="leave-text">You have {{ q.what }} that are not saved yet. Leaving now loses them.</p>
          <div class="actions">
            <button type="button" class="button" (click)="q.answer(false)" autofocus>Stay and save</button>
            <button type="button" class="button button--danger" (click)="q.answer(true)">Leave without saving</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .shell { display: grid; min-block-size: 100svh; grid-template-columns: minmax(0, 1fr); grid-template-rows: auto 1fr; }
    @media (min-width: 960px) { .shell { grid-template-columns: 236px minmax(0, 1fr); grid-template-rows: 1fr; } }

    /* Narrow: a bar with the brand and a Menu button; the sidebar opens over the page. */
    .shell__bar {
      position: sticky; inset-block-start: 0; z-index: 20;
      display: flex; align-items: center; justify-content: space-between;
      padding: var(--folio-space-2) var(--folio-space-3);
      border-block-end: 1px solid var(--folio-border);
      background: var(--folio-panel); backdrop-filter: var(--folio-panel-blur); -webkit-backdrop-filter: var(--folio-panel-blur);
    }
    @media (min-width: 960px) { .shell__bar { display: none; } }
    .shell__menu { font: inherit; font-size: var(--folio-step--1); font-weight: 500; min-block-size: 36px; padding: 0 var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: 999px; background: var(--folio-surface); color: var(--folio-text); cursor: pointer; }

    .shell__brand { font-family: var(--folio-font-display); font-weight: 600; text-decoration: none; color: var(--folio-text); }
    .shell__brand span { font-family: var(--folio-font-text); font-weight: 400; color: var(--folio-text-muted); font-size: var(--folio-step--1); margin-inline-start: 0.2em; }
    .shell__brand--side { display: none; }
    @media (min-width: 960px) { .shell__brand--side { display: inline; padding-inline: var(--folio-space-2); } }

    .shell__side {
      display: none;
      align-content: start; gap: var(--folio-space-4);
      padding: var(--folio-space-4) var(--folio-space-3);
      border-inline-end: 1px solid var(--folio-border);
      background: var(--folio-surface);
      overflow-y: auto;
    }
    .shell--open .shell__side { display: grid; position: fixed; inset: 53px 0 0 0; z-index: 19; }
    @media (min-width: 960px) {
      .shell__side, .shell--open .shell__side { display: grid; position: sticky; inset: auto; inset-block-start: 0; block-size: 100svh; }
    }

    .shell__nav { display: grid; gap: 2px; }
    .shell__group { margin: var(--folio-space-3) 0 var(--folio-space-1); padding-inline: var(--folio-space-2); font-size: 12px; font-weight: 500; color: var(--folio-text-muted); }
    .shell__group:first-child { margin-block-start: 0; }
    .shell__list { list-style: none; margin: 0; padding: 0; display: grid; gap: 1px; }
    .shell__list a {
      display: flex; align-items: center; gap: var(--folio-space-2);
      min-block-size: 34px; padding: 0 var(--folio-space-2);
      border-radius: var(--folio-radius-2);
      text-decoration: none; font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .shell__list a folio-icon { font-size: 16px; color: var(--folio-text-muted); }
    .shell__list a:hover { color: var(--folio-text); background: color-mix(in oklab, var(--folio-text) 5%, transparent); }
    .shell__list a.on { color: var(--folio-text); background: var(--folio-bg); box-shadow: inset 0 0 0 1px var(--folio-border); font-weight: 500; }
    .shell__list a.on folio-icon { color: var(--folio-accent); }
    .shell__list a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 1px; }

    .shell__foot { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3) var(--folio-space-2) 0; border-block-start: 1px solid var(--folio-border); font-size: var(--folio-step--1); }
    .shell__who { margin: 0; color: var(--folio-text-muted); overflow-wrap: anywhere; }
    .shell__link { font: inherit; color: var(--folio-text); background: none; border: 0; padding: 0; text-align: start; cursor: pointer; text-decoration: underline; text-decoration-color: color-mix(in oklab, var(--folio-text) 30%, transparent); text-underline-offset: 0.18em; }

    .leave { position: fixed; inset: 0; z-index: 50; display: grid; place-items: center; padding: var(--folio-space-3); background: color-mix(in oklab, var(--folio-bg) 60%, transparent); backdrop-filter: blur(4px); }
    .leave__box { max-inline-size: 28rem; box-shadow: 0 24px 64px rgb(0 0 0 / 0.35); }
    .shell__main { padding: var(--folio-space-4) var(--folio-space-3); min-inline-size: 0; }
    .shell__first { margin: 0 0 var(--folio-space-4); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); font-size: var(--folio-step--1); }
    @media (min-width: 960px) { .shell__main { padding: var(--folio-space-5) var(--folio-space-6); } }
  `
})
export class AdminShell {
  readonly session = inject(AdminSession);
  /** The unsaved-work question, asked by any editing screen and drawn here once. */
  readonly prompt = inject(UnsavedPrompt);
  /** Whether this account may manage others - asked once; the API has no role on /auth/me. */
  readonly access = inject(AccountAccess);
  private readonly router = inject(Router);

  /** The narrow screen's sidebar, open or folded. */
  readonly open = signal(false);

  readonly groups: NavGroup[] = [
    { title: 'Content', items: [
      { label: 'Overview', path: '/admin', icon: 'home', exact: true },
      { label: 'Work', path: '/admin/work', icon: 'layers' },
      { label: 'Media', path: '/admin/media', icon: 'gallery' },
      { label: 'Profile', path: '/admin/profile', icon: 'user' },
      { label: 'History & skills', path: '/admin/history', icon: 'briefcase' },
      { label: 'Pages', path: '/admin/pages', icon: 'sequence' },
      { label: 'Throughlines', path: '/admin/threads', icon: 'link' },
      { label: 'Translations', path: '/admin/translations', icon: 'languages' }
    ] },
    { title: 'Audience', items: [
      { label: 'Visits', path: '/admin/visits', icon: 'search' },
      { label: 'Share links', path: '/admin/share-links', icon: 'link' },
      { label: 'Feedback', path: '/admin/feedback', icon: 'quote' }
    ] },
    { title: 'Site', items: [
      { label: 'Site & SEO', path: '/admin/site', icon: 'website', exact: true },
      { label: 'Sections', path: '/admin/site/sections', icon: 'layers' },
      { label: 'Showcase', path: '/admin/site/showcase', icon: 'award' },
      { label: 'Per-piece SEO', path: '/admin/site/work-seo', icon: 'search' },
      { label: 'Redirects', path: '/admin/site/redirects', icon: 'arrow' },
      { label: 'Presets', path: '/admin/site/presets', icon: 'design' },
      { label: 'Taxonomy', path: '/admin/taxonomy', icon: 'wrench' }
    ] },
    { title: 'Studio', items: [
      { label: 'Themes', path: '/admin/studio/themes', icon: 'design' },
      { label: 'Revisions', path: '/admin/studio/revisions', icon: 'calendar' },
      { label: 'Assistant', path: '/admin/studio/assistant', icon: 'mail' },
      { label: 'Copilot', path: '/admin/studio/copilot', icon: 'check' },
      { label: 'CV import', path: '/admin/studio/cv-import', icon: 'download' }
    ] },
    { title: 'Settings', items: [
      { label: 'Notifications', path: '/admin/notifications', icon: 'telegram' },
      { label: 'Account & security', path: '/admin/account', icon: 'user', exact: true },
      { label: 'Users', path: '/admin/account/users', icon: 'user' }
    ] },
    { title: 'System', items: [
      { label: 'Integrations', path: '/admin/system/integrations', icon: 'link' },
      { label: 'Audit log', path: '/admin/system/audit', icon: 'check' },
      { label: 'Outbox', path: '/admin/system/outbox', icon: 'mail' },
      { label: 'Error codes', path: '/admin/system/errors', icon: 'wrench' },
      { label: 'Composition schema', path: '/admin/system/schema', icon: 'layers' },
      { label: 'Architecture', path: '/admin/system/architecture', icon: 'code' }
    ] }
  ];

  constructor() {
    void this.access.check();
    // A choice on a narrow screen closes the menu it was made in.
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => this.open.set(false));
  }

  async out(): Promise<void> {
    this.access.forget();
    await this.session.signOut();
    await this.router.navigate(['/admin/login']);
  }
}
