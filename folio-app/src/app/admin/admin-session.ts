import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { AdminApi, CurrentUser, PortfolioSummary } from './admin-api';

/**
 * Who is signed in and which portfolio they are editing - asked once, kept for the session.
 *
 * The cookie is the session; this only remembers what `/auth/me` said so every screen does
 * not ask again. `ensure()` is what the route guard calls: it answers from memory, or asks the
 * API once, and a 401 sends the reader to the sign-in page with the way back in `?to=`.
 */
@Injectable({ providedIn: 'root' })
export class AdminSession {
  private readonly api = inject(AdminApi);

  readonly user = signal<CurrentUser | null>(null);
  readonly portfolio = signal<PortfolioSummary | null>(null);
  private asked = false;

  readonly signedIn = computed(() => this.user() !== null);

  async ensure(): Promise<boolean> {
    if (this.user()) return true;
    if (this.asked) return false;
    this.asked = true;
    try {
      const me = await firstValueFrom(this.api.me());
      this.user.set(me);
      await this.pickPortfolio();
      return true;
    } catch (e) {
      this.user.set(null);
      // Only a 401 is an answer. Anything else - the API restarting, a proxy hiccup - is not,
      // and remembering it would lock the owner out until a hard reload; the next navigation
      // asks again.
      if ((e as ApiProblem)?.status !== 401) this.asked = false;
      return false;
    }
  }

  async signIn(email: string, password: string, code: string | null): Promise<void> {
    const me = await firstValueFrom(this.api.signIn({ email, password, rememberMe: true, code: code || null }));
    this.user.set(me);
    this.asked = true;
    await this.pickPortfolio();
  }

  async signOut(): Promise<void> {
    try { await firstValueFrom(this.api.signOut()); } finally {
      this.user.set(null);
      this.portfolio.set(null);
      this.asked = false;
    }
  }

  /** After a portfolio is created or deleted: ask again which one is being edited. */
  async refreshPortfolio(): Promise<void> {
    await this.pickPortfolio();
  }

  /** One owner, one portfolio: the first the API lists is the one being edited. */
  private async pickPortfolio(): Promise<void> {
    const all = await firstValueFrom(this.api.portfolios());
    this.portfolio.set(all[0] ?? null);
  }
}

/** Every admin route but the sign-in page: signed in, or sent to sign in with the way back. */
export const adminGuard: CanActivateFn = async (_route, state) => {
  const session = inject(AdminSession);
  const router = inject(Router);
  if (await session.ensure()) return true;
  return router.createUrlTree(['/admin/login'], { queryParams: { to: state.url } });
};
