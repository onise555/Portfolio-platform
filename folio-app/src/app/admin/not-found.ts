import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { AdminNav } from './shared/nav';

/**
 * An admin address that leads nowhere - an old bookmark, a typo - answered inside the admin,
 * with the rail still beside it, rather than by the public site's 404: the person is signed in
 * and working, and the way on is the screens they have. It names what was asked for and offers
 * Overview and the jump box.
 */
@Component({
  selector: 'folio-admin-not-found',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './admin.css',
  template: `
    <div class="screen">
      <div class="lost" role="alert">
        <span class="lost__code">404</span>
        <h1 class="screen__title">There is no admin screen here.</h1>
        <p class="screen__lead"><code>{{ asked }}</code> is not a screen of the admin. It may be an old link, or a word away from one.</p>
        <div class="actions">
          <a class="button" routerLink="/admin">Overview</a>
          <button class="button button--quiet" type="button" (click)="jump()"><folio-icon name="search" />Jump to a screen</button>
        </div>
      </div>
    </div>
  `,
  styles: `
    .lost { display: grid; gap: 12px; justify-items: start; padding-block: 48px; }
    .lost__code { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); color: var(--folio-text-faint); }
    .lost code { font-family: var(--folio-font-mono); font-size: 0.92em; overflow-wrap: anywhere; color: var(--folio-text-title); }
  `
})
export class AdminNotFound {
  readonly asked = '/admin/' + inject(ActivatedRoute).snapshot.url.map(s => s.path).join('/');
  private readonly nav = inject(AdminNav);

  /** The shell's jump box, as Ctrl K opens it. */
  jump(): void { this.nav.askJump(); }
}
