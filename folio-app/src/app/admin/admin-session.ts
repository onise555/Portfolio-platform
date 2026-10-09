import { Injectable, Injector, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { CanActivateFn, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../core/api/models';
import { AccountAccess } from './account/account-access';
import { AdminApi, CurrentUser, PortfolioSummary } from './admin-api';
import { SessionExpiry } from './auth/session-expiry';

/** Whether the portfolio being edited is known: not asked yet, one, none at all, or unreadable. */
export type PortfolioState = 'unknown' | 'ready' | 'none' | 'error';

/**
 * Who is signed in and which portfolio they are editing - asked once, kept for the session.
 *
 * The cookie is the session; this only remembers what `/auth/me` said so every screen does
 * not ask again. `ensure()` is what the route guard calls: it answers from memory, or asks the
 * API once, and a 401 sends the reader to the sign-in page with the way back in `?to=`.
 *
 * Who you are and which portfolio you edit are two questions with two answers. A portfolio list
 * that fails - the API restarting between the two calls - used to count as "not signed in" and
 * sent a signed-in owner back to the sign-in form; now it leaves the owner signed in with the
 * portfolio marked unreadable (`portfolioState`), and the next navigation asks for it again.
 *
 * A session that ends mid-work (the cookie runs out, a password change elsewhere rotates the
 * stamp) is reported by the HTTP interceptor through SessionExpiry; this forgets the person and
 * opens the sign-in page with the screen they were on and `reason=expired`.
 */
@Injectable({ providedIn: 'root' })
export class AdminSession {
  private readonly api = inject(AdminApi);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly user = signal<CurrentUser | null>(null);
  readonly portfolio = signal<PortfolioSummary | null>(null);
  readonly portfolioState = signal<PortfolioState>('unknown');
  private asked = false;

  readonly signedIn = computed(() => this.user() !== null);

  /**
   * Whether this person helps on the portfolio rather than owning it (docs/ROLES.md): they work
   * on drafts and the library, and the admin offers them nothing else - no Inbox, no Visits, no
   * settings, no publishing. The portfolio list says it per portfolio.
   */
  readonly helping = computed(() => this.portfolio()?.role === 'Collaborator');
  /** True only when the API answered that this account has no portfolio - not when it could not answer. */
  readonly portfolioMissing = computed(() => this.portfolioState() === 'none');

  constructor() {
    inject(SessionExpiry).register(() => this.expire());
  }

  async ensure(): Promise<boolean> {
    if (this.user()) {
      if (this.portfolioState() === 'error') await this.pickPortfolio();
      return true;
    }
    if (this.asked) return false;
    this.asked = true;
    try {
      const me = await firstValueFrom(this.api.me());
      this.user.set(me);
    } catch (e) {
      this.user.set(null);
      // Only a 401 is an answer. Anything else - the API restarting, a proxy hiccup - is not,
      // and remembering it would lock the owner out until a hard reload; the next navigation
      // asks again.
      if ((e as ApiProblem)?.status !== 401) this.asked = false;
      return false;
    }
    await this.pickPortfolio();
    return true;
  }

  /** `remember` keeps the cookie past closing the browser; without it the session ends with the browser. */
  async signIn(email: string, password: string, code: string | null, remember: boolean): Promise<void> {
    const me = await firstValueFrom(this.api.signIn({ email, password, rememberMe: remember, code: code || null }));
    await this.begin(me);
  }

  /** After any successful sign-in - password or passkey: who it is, and the portfolio they edit. */
  async begin(me: CurrentUser): Promise<void> {
    this.user.set(me);
    this.asked = true;
    await this.pickPortfolio();
  }

  async signOut(): Promise<void> {
    try { await firstValueFrom(this.api.signOut()); } finally {
      this.forget();
    }
  }

  /** After a portfolio is created or deleted: ask again which one is being edited. */
  async refreshPortfolio(): Promise<void> {
    await this.pickPortfolio();
  }

  /** One owner, one portfolio: the first the API lists is the one being edited. */
  private async pickPortfolio(): Promise<void> {
    try {
      const all = await firstValueFrom(this.api.portfolios());
      this.portfolio.set(all[0] ?? null);
      this.portfolioState.set(all.length ? 'ready' : 'none');
    } catch {
      // Keep what was known; a list that failed is not a list that came back empty.
      this.portfolioState.set('error');
    }
  }

  private forget(): void {
    this.user.set(null);
    this.portfolio.set(null);
    this.portfolioState.set('unknown');
    this.asked = false;
    this.injector.get(AccountAccess).forget();
  }

  /** The API said 401 to a call this session made. Meaningless unless somebody was signed in. */
  private expire(): void {
    if (!this.user()) return;
    this.forget();
    if (!this.browser) return;
    const here = this.router.url;
    const to = here.startsWith('/admin') && !here.startsWith('/admin/login') ? here : '/admin';
    void this.router.navigate(['/admin/login'], { queryParams: { to, reason: 'expired' } });
  }
}

/** Every admin route but the sign-in page: signed in, or sent to sign in with the way back. */
export const adminGuard: CanActivateFn = async (_route, state) => {
  const session = inject(AdminSession);
  const router = inject(Router);
  if (await session.ensure()) return true;
  return router.createUrlTree(['/admin/login'], { queryParams: { to: state.url } });
};

/**
 * The screens someone who helps may open (docs/ROLES.md): Overview, the work and its drafts, a
 * repository draft, the library and a file in it, their own account. Anything else - typed into
 * the address bar or followed from an old link - lands on Overview instead of on a screen whose
 * every call would be refused.
 */
const HELPER_SCREENS = [/^\/admin\/?$/, /^\/admin\/work(\/new|\/from-repository|\/[0-9a-f-]{36})?\/?$/, /^\/admin\/media(\/[0-9a-f-]{36})?\/?$/, /^\/admin\/account\/?$/];

export const roleGuard: CanActivateFn = (_route, state) => {
  const session = inject(AdminSession);
  if (!session.helping()) return true;
  const path = state.url.split(/[?#]/)[0];
  return HELPER_SCREENS.some(r => r.test(path)) ? true : inject(Router).createUrlTree(['/admin']);
};
