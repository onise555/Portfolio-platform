import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { PORTFOLIO_LIMITS, PortfolioApi } from './portfolio-api';

/**
 * The first run: an account with no portfolio yet makes one here. Four things are enough to
 * begin - the address it will live at, the name it is for, a headline, and the email the footer
 * shows; everything else is filled in on the other screens afterwards, and the portfolio starts
 * unpublished, so nothing is public until the owner says so.
 *
 * The address is lower case, digits and hyphens, three to eighty characters, and the form
 * suggests one from the name until the owner types their own. An owner who already has a
 * portfolio is told so and sent to it: one owner, one portfolio.
 */
@Component({
  selector: 'folio-admin-new-portfolio',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">A new portfolio</h1>
          <p class="screen__lead">Four things to begin. It stays unpublished until you publish it.</p>
        </div>
      </header>

      @if (session.portfolio(); as p) {
        <section class="panel">
          <p class="note">This account already has a portfolio: <strong>{{ p.fullName }}</strong> at /{{ p.slug }}.</p>
          <div class="actions"><a class="button" routerLink="/admin/profile">Go to the profile</a></div>
        </section>
      } @else {
        <form class="panel" (submit)="$event.preventDefault(); create()">
          <div class="row row--2">
            <label class="field"><span class="field__label">Your name <em>required</em></span>
              <input class="input" required autocomplete="name" [value]="fullName()" (input)="setName(asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Address <em>lower case, digits and hyphens; {{ limits.slugMin }} to {{ limits.slugMax }}</em></span>
              <input class="input input--mono" required pattern="[a-z0-9\-]+" [attr.minlength]="limits.slugMin" [attr.maxlength]="limits.slugMax" [value]="slug()" (input)="setSlug(asInput($event).value)" />
              @if (slugProblem(); as e) { <span class="note note--bad">{{ e }}</span> }</label>
          </div>
          <label class="field"><span class="field__label">Headline <em>the one line under the name</em></span>
            <input class="input" [value]="headline()" (input)="headline.set(asInput($event).value)" placeholder="Backend engineer, AI filmmaker" /></label>
          <label class="field"><span class="field__label">Email <em>required; where people write to you</em></span>
            <input class="input" type="email" required autocomplete="email" [value]="email()" (input)="email.set(asInput($event).value)" /></label>
          @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
          <div class="actions">
            <button class="button" type="submit" [disabled]="busy() || !fullName().trim() || !email().trim() || !!slugProblem()">Create the portfolio</button>
          </div>
        </form>
      }
    </div>
  `
})
export class NewPortfolio {
  private readonly api = inject(PortfolioApi);
  readonly session = inject(AdminSession);
  private readonly router = inject(Router);

  readonly limits = PORTFOLIO_LIMITS;
  readonly fullName = signal('');
  readonly slug = signal('');
  readonly headline = signal('');
  readonly email = signal(this.session.user()?.email ?? '');
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  /** The owner typed an address of their own; the name stops suggesting one. */
  private slugTouched = false;

  readonly slugProblem = computed(() => {
    const s = this.slug();
    if (!s) return 'An address is required.';
    if (!/^[a-z0-9-]+$/.test(s)) return 'Lower case letters, digits and hyphens only.';
    if (s.length < PORTFOLIO_LIMITS.slugMin) return `At least ${PORTFOLIO_LIMITS.slugMin} characters.`;
    if (s.length > PORTFOLIO_LIMITS.slugMax) return `At most ${PORTFOLIO_LIMITS.slugMax} characters.`;
    return null;
  });

  setName(v: string): void {
    this.fullName.set(v);
    if (!this.slugTouched) this.slug.set(suggest(v));
  }

  setSlug(v: string): void {
    this.slugTouched = true;
    this.slug.set(v.trim().toLowerCase());
  }

  async create(): Promise<void> {
    if (this.slugProblem()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.api.create({ slug: this.slug(), fullName: this.fullName().trim(), headline: this.headline().trim() || null, email: this.email().trim() }));
      await this.session.refreshPortfolio();
      await this.router.navigate(['/admin/profile']);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.detail || p.title || 'The portfolio could not be created.');
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}

/** "Onise Tsotskhalashvili" gives "onise-tsotskhalashvili"; letters outside a-z drop out. */
function suggest(name: string): string {
  return name.normalize('NFKD').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, PORTFOLIO_LIMITS.slugMax);
}
