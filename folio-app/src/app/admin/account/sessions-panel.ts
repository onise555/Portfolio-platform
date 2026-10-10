import { AdminConfirm } from '../shared/confirm';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Icon, IconName } from 'design';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { agoWords } from '../shared/ago';
import { AccountApi, SignInSession } from './account-api';

/**
 * Where you are signed in, as the sheet draws it: a row per browser - the device and the browser,
 * where it was and when it was last used - this one first and marked CURRENT, every other one
 * with its own Sign out. "Sign out everywhere" stays at the foot for the lost-phone case.
 *
 * Each sign-in is a session row on the server (`GET /auth/sessions`), so signing one out
 * (`DELETE /auth/sessions/{id}`) ends exactly that browser at its next request and leaves the rest
 * alone. A row is gone when it is signed out; no question is asked, because the person signed out
 * only has to sign in again. Signing out everywhere ends this browser too, so that one asks first
 * and then lands on the sign-in form, which says what happened.
 *
 * The place is the city the edge named, else the country in English ("Georgia"); nothing finer is
 * ever kept. "Now" is anything inside the five minutes "last seen" is kept to.
 */
@Component({
  selector: 'folio-account-sessions',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <section class="panel" id="sessions" aria-labelledby="sessions-title">
      <div class="fset__h"><h2 class="fset__t" id="sessions-title">Sessions</h2><span class="fset__a">Where you are signed in</span></div>

      @if (shown(); as list) {
        <div class="act">
          @for (s of list; track s.id) {
            <div class="act__r">
              <span class="act__t" aria-hidden="true"><folio-icon [name]="icon(s)" /></span>
              <div class="act__w"><b>{{ title(s) }}</b><span>{{ where(s) }}</span></div>
              @if (s.current) {
                <span class="act__m">current</span>
              } @else {
                <button class="button button--quiet button--small" type="button" (click)="end(s)" [disabled]="busy() !== null"
                        [attr.aria-busy]="busy() === s.id ? 'true' : null" [attr.aria-label]="'Sign out ' + title(s)">Sign out</button>
              }
            </div>
          } @empty {
            <p class="act__none">Only this browser is signed in.</p>
          }
        </div>
        @if (hidden() > 0) {
          <div class="actions"><button class="button button--ghost button--small" type="button" (click)="all.set(true)">Show {{ hidden() }} more</button></div>
        }
      } @else if (loadProblem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        <div class="actions"><button class="button button--quiet button--small" type="button" (click)="load()">Try again</button></div>
      } @else {
        <div class="act__skel" role="status" aria-label="Reading where you are signed in"><span class="skeleton"></span><span class="skeleton"></span></div>
      }

      @if (note(); as n) { <p class="note" [class.note--ok]="!n.bad" [class.note--bad]="n.bad" [attr.role]="n.bad ? 'alert' : 'status'">{{ n.text }}</p> }

      <div class="sessions__foot">
        <button class="button button--quiet button--small" type="button" (click)="askEverywhere()" [disabled]="busy() !== null"
                [attr.aria-busy]="busy() === 'everywhere' ? 'true' : null">Sign out everywhere</button>
      </div>
    </section>
  `,
  styles: `
    .sessions__foot { display: flex; justify-content: flex-end; padding-block-start: 4px; }
  `
})
export class SessionsPanel {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(AccountApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  readonly items = signal<SignInSession[] | null>(null);
  /** Five at first - this browser and the four used most lately - and the rest on request. */
  readonly all = signal(false);
  readonly shown = computed(() => { const l = this.items(); return l && !this.all() ? l.slice(0, SHOWN) : l; });
  readonly hidden = computed(() => (this.all() ? 0 : Math.max(0, (this.items()?.length ?? 0) - SHOWN)));
  readonly loadProblem = signal<string | null>(null);
  /** The row being signed out, or 'everywhere'. */
  readonly busy = signal<string | null>(null);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  private readonly regions = regionNames();

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.loadProblem.set(null);
    this.items.set(null);
    try {
      this.items.set(await firstValueFrom(this.api.sessions()));
    } catch (e) {
      const p = e as ApiProblem;
      this.loadProblem.set(p.code === 'network.unavailable' ? 'The server could not be reached.' : p.detail || p.title || 'Where you are signed in could not be read.');
    }
  }

  icon(s: SignInSession): IconName {
    return s.class === 'Phone' ? 'phone' : s.class === 'Tablet' ? 'tablet' : 'laptop';
  }

  /** "This Windows PC · Chrome" for this browser, "iPhone · Safari" for the others. */
  title(s: SignInSession): string {
    const device = s.current ? `This ${s.device === 'Unknown device' ? 'device' : s.device}` : s.device;
    return s.browser ? `${device} · ${s.browser}` : device;
  }

  /** "Tbilisi · now", "Georgia · 3 days ago", or the time alone when the edge named no place. */
  where(s: SignInSession): string {
    const place = s.city || (s.country ? this.country(s.country) : null);
    const when = s.current || Date.now() - Date.parse(s.lastSeenAt) < 5 * 60_000 ? 'now' : agoWords(s.lastSeenAt);
    return place ? `${place} · ${when}` : when.charAt(0).toUpperCase() + when.slice(1);
  }

  async end(s: SignInSession): Promise<void> {
    if (this.busy()) return;
    this.busy.set(s.id);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.endSession(s.id));
      this.items.update(list => list?.filter(x => x.id !== s.id) ?? null);
      this.note.set({ text: `${this.title(s)} is signed out.`, bad: false });
    } catch (e) {
      const p = e as ApiProblem;
      if (p.code === 'session.not_found') {
        // Already gone - signed out from somewhere else, or expired. The list catches up.
        this.items.update(list => list?.filter(x => x.id !== s.id) ?? null);
        this.note.set({ text: 'That session had already ended.', bad: false });
      } else {
        this.note.set({ text: p.detail || p.title || 'That session was not signed out. Try again.', bad: true });
      }
    } finally {
      this.busy.set(null);
    }
  }

  async askEverywhere(): Promise<void> {
    const yes = await this.dialog.ask({
      title: 'Sign out everywhere?',
      text: 'Every browser signed in to this account is signed out, this one too; the next sign-in starts fresh.',
      yes: 'Sign out everywhere', danger: true
    });
    if (yes) await this.everywhere();
  }

  private async everywhere(): Promise<void> {
    if (this.busy()) return;
    this.busy.set('everywhere');
    this.note.set(null);
    try {
      await firstValueFrom(this.api.signOutEverywhere());
    } catch (e) {
      const p = e as ApiProblem;
      this.note.set({ text: p.detail || p.title || 'The other sessions were not ended. Try again.', bad: true });
      this.busy.set(null);
      return;
    }
    // The server has already ended this session too; forgetting it here cannot fail the step.
    try { await this.session.signOut(); } catch { /* the cookie is gone either way */ }
    await this.router.navigate(['/admin/login'], { queryParams: { reason: 'everywhere' } });
  }

  private country(code: string): string {
    try { return this.regions?.of(code) ?? code; } catch { return code; }
  }
}

/** How many rows show before "Show N more": enough for a laptop, a phone and a tablet or two. */
const SHOWN = 5;

/** Country names in English, the admin's language; null where the browser has no Intl.DisplayNames. */
function regionNames(): Intl.DisplayNames | null {
  try { return new Intl.DisplayNames(['en'], { type: 'region' }); } catch { return null; }
}
