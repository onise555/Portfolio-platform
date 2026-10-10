import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AuthApi, TOO_MANY } from './auth-api';
import { AuthFrame, GATE_STYLES } from './auth-frame';

/**
 * Where the confirmation email lands: `/confirm-email?token=…`, exactly the address it contains.
 *
 * The link is opened once, on arrival - there is nothing to type - and the address bar is then
 * replaced with one that carries no token, so the spent link is not left in this computer's
 * history. It answers with the address the account signs in with now; a browser signed in to
 * the same account stays signed in (the server re-issues its cookie), and every other one was
 * signed out by the move.
 *
 * Refusals are told apart by their code, because each has a different remedy: a link that ran
 * out or was replaced needs a new one from Account & security; an address another account took in
 * the meantime needs a different address.
 */
@Component({
  selector: 'folio-confirm-email',
  imports: [RouterLink, AuthFrame, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <folio-auth-frame>
      <div class="gate__form">
        <header class="gate__head">
          <h1 class="gate__title">Confirm your address</h1>
        </header>
        @switch (state()) {
          @case ('done') {
            <p class="gate__done" role="status"><folio-icon name="check" /><span>Confirmed. The account signs in with <strong>{{ email() }}</strong>@if (moved()) {, and every other browser has been signed out}.</span></p>
            @if (signedIn()) {
              <a class="button gate__submit" routerLink="/admin/account" fragment="identity-title">Back to Account &amp; security</a>
            } @else {
              <a class="button gate__submit" routerLink="/admin/login" [queryParams]="{ email: email() }">Sign in</a>
            }
          }
          @case ('refused') {
            <p class="gate__err" role="alert">{{ problem() }}</p>
            <a class="button gate__submit" routerLink="/admin/account">Ask for a new link</a>
            <div class="gate__links"><a class="gate__link" routerLink="/admin/login">← Back to sign in</a></div>
          }
          @case ('missing') {
            <p class="gate__err" role="alert">This address has no confirmation code in it. Open the link from the email exactly as it is, or ask for a new one in Account &amp; security.</p>
            <a class="button gate__submit" routerLink="/admin/account">Account &amp; security</a>
          }
          @default {
            <p class="gate__lead" role="status">Opening the link…</p>
          }
        }
      </div>
    </folio-auth-frame>
  `,
  styles: [GATE_STYLES, `.gate__done folio-icon { flex: none; margin-block-start: 2px; color: var(--admin-ok); font-size: 16px; }`]
})
export class ConfirmEmail implements OnInit {
  private readonly api = inject(AuthApi);
  private readonly router = inject(Router);
  private readonly session = inject(AdminSession);

  /** Read once: the address bar loses it as soon as it has been spent. */
  private readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token') ?? '';

  readonly state = signal<'opening' | 'done' | 'refused' | 'missing'>('opening');
  readonly email = signal('');
  readonly moved = signal(false);
  readonly signedIn = signal(false);
  readonly problem = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    if (!this.token) { this.state.set('missing'); return; }
    // Who is signed in here, asked first: the answer decides where the page sends them on, and a
    // session of the same account is kept by the server through the move.
    try { this.signedIn.set(await this.session.ensure()); } catch { this.signedIn.set(false); }
    try {
      const receipt = await firstValueFrom(this.api.confirmEmail(this.token));
      this.email.set(receipt.email);
      this.moved.set(receipt.moved);
      this.session.user.update(u => (u && receipt.moved ? { ...u, email: receipt.email } : u));
      this.state.set('done');
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(
        p.status === 429 ? p.detail ?? TOO_MANY
        : p.code === 'user.email_confirmation_expired' ? 'This link has run out - a link works for a day. Ask for a new one in Account & security.'
        : p.code === 'user.email_taken' ? 'Another account signs in with that address now, so this one cannot move to it. Choose a different address in Account & security.'
        : p.code === 'user.email_confirmation_invalid' ? 'This link has been used, replaced by a newer one, or was never sent. Open the latest email, or ask for a new link.'
        : p.detail || p.title || 'The link could not be opened.');
      this.state.set('refused');
    }
    // The spent token leaves the address bar.
    await this.router.navigate([], { queryParams: {}, replaceUrl: true });
  }
}
