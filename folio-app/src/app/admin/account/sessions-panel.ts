import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AccountApi } from './account-api';

/**
 * Signing out everywhere. The API keeps no list of sessions - a cookie is the session - so this
 * is the whole of session management: the account's security stamp turns, every browser holding
 * the old one is refused at its next request, and this one is signed out now. It asks once
 * before it does it, then lands on the sign-in form, which says what happened.
 */
@Component({
  selector: 'folio-account-sessions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Signed-in browsers</h2>
      <p class="field__help">Lost a laptop, or signed in on a computer that is not yours? End every session of this account at once. This browser signs out too, and the next sign-in starts fresh.</p>
      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      <div class="actions">
        @if (confirming()) {
          <button class="button button--danger" type="button" (click)="go()" [disabled]="busy()">{{ busy() ? 'Signing out…' : 'Yes, sign out everywhere' }}</button>
          <button class="button button--quiet" type="button" (click)="confirming.set(false)" [disabled]="busy()">Cancel</button>
        } @else {
          <button class="button button--quiet" type="button" (click)="confirming.set(true)">Sign out everywhere</button>
        }
      </div>
    </section>
  `
})
export class SessionsPanel {
  private readonly api = inject(AccountApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  readonly confirming = signal(false);
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  async go(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.api.signOutEverywhere());
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'The other sessions were not ended. Try again.');
      this.busy.set(false);
      return;
    }
    // The server has already ended this session too; forgetting it here cannot fail the step.
    try { await this.session.signOut(); } catch { /* the cookie is gone either way */ }
    await this.router.navigate(['/admin/login'], { queryParams: { reason: 'everywhere' } });
  }
}
