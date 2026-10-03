import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AdminSession } from './admin-session';

/**
 * The owner's shell: a narrow sidebar with the screens, who is signed in, and the way out.
 * The public site's header is not here - this is a workroom, and the way back to the site is
 * one link.
 */
@Component({
  selector: 'folio-admin-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="shell">
      <aside class="shell__side">
        <a class="shell__brand" routerLink="/admin">Folio</a>
        <nav class="shell__nav" aria-label="Admin">
          <a routerLink="/admin/work" routerLinkActive="on">Work</a>
          <a routerLink="/admin/media" routerLinkActive="on">Media</a>
          <a routerLink="/admin/profile" routerLinkActive="on">Profile</a>
        </nav>
        <div class="shell__foot">
          @if (session.user(); as u) {
            <p class="shell__who">{{ u.displayName || u.email }}</p>
          }
          <a routerLink="/" class="shell__link">View the site</a>
          <button type="button" class="shell__link shell__out" (click)="out()">Sign out</button>
        </div>
      </aside>
      <main class="shell__main">
        <router-outlet />
      </main>
    </div>
  `,
  styles: `
    .shell { display: grid; min-block-size: 100svh; grid-template-columns: minmax(0, 1fr); }
    @media (min-width: 900px) { .shell { grid-template-columns: 220px minmax(0, 1fr); } }
    .shell__side {
      display: grid; align-content: start; gap: var(--folio-space-5);
      padding: var(--folio-space-4);
      border-inline-end: 1px solid var(--folio-border);
      background: var(--folio-surface);
    }
    .shell__brand { font-family: var(--folio-font-display); font-weight: 600; text-decoration: none; }
    .shell__nav { display: grid; gap: var(--folio-space-1); }
    .shell__nav a { padding: var(--folio-space-2) var(--folio-space-3); border-radius: var(--folio-radius-2); text-decoration: none; color: var(--folio-text-muted); }
    .shell__nav a:hover { color: var(--folio-text); }
    .shell__nav a.on { background: color-mix(in oklab, var(--folio-text) 8%, transparent); color: var(--folio-text); font-weight: 500; }
    .shell__foot { display: grid; gap: var(--folio-space-2); font-size: var(--folio-step--1); }
    .shell__who { margin: 0; color: var(--folio-text-muted); }
    .shell__link { font: inherit; color: var(--folio-text); background: none; border: 0; padding: 0; text-align: start; cursor: pointer; text-decoration: underline; text-decoration-color: color-mix(in oklab, var(--folio-text) 30%, transparent); text-underline-offset: 0.18em; }
    .shell__main { padding: var(--folio-space-5) var(--folio-space-4); }
    @media (min-width: 900px) { .shell__main { padding: var(--folio-space-6) var(--folio-space-6); } }
  `
})
export class AdminShell {
  readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  async out(): Promise<void> {
    await this.session.signOut();
    await this.router.navigate(['/admin/login']);
  }
}
