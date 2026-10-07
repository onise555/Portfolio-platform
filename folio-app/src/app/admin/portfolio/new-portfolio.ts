import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { unsavedGuard } from '../shared/unsaved';
import { PORTFOLIO_LIMITS, PortfolioApi } from './portfolio-api';

/**
 * The first run: an account with no portfolio yet makes one here. Four things are enough to
 * begin - the name it is for, the address it is known by, a headline, and the email the footer
 * shows; everything else is filled in on the other screens afterwards, and the portfolio starts
 * unpublished, so nothing is public until the owner says so. Once it exists the screen turns
 * into the short list of what comes next, rather than dropping the owner on a form.
 *
 * The address is lower case Latin letters, digits and hyphens, three to eighty characters, and
 * the form suggests one from the name until the owner types their own - transliterating a
 * Georgian name (ონისე → onise) rather than dropping every letter of it. A refusal is shown
 * under the field it is about. An owner who already has a portfolio is told so and sent to it:
 * one owner, one portfolio.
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
          <h1 class="screen__title">{{ created() ? 'Your portfolio is ready' : 'A new portfolio' }}</h1>
          <p class="screen__lead">{{ created() ? 'It is not public yet. Three steps to put it online:' : 'Four things to begin. It stays unpublished until you publish it.' }}</p>
        </div>
      </header>

      @if (deleted && !created()) { <p class="note note--ok" role="status">Your portfolio and everything in it are deleted.</p> }

      @if (created()) {
        <section class="panel">
          <ol class="steps">
            <li><a routerLink="/admin/profile">Fill in the profile</a> <span class="note">- a photo, a short bio, where you are and what you do.</span></li>
            <li><a routerLink="/admin/work/new">Add your first piece of work</a> <span class="note">- a project, a film, a design.</span></li>
            <li><a routerLink="/admin/site">Publish the site</a> <span class="note">- when you are happy with it. It needs a headline first.</span></li>
          </ol>
          <div class="actions"><a class="button" routerLink="/admin/profile">Start with the profile</a></div>
        </section>
      } @else if (session.portfolio(); as p) {
        <section class="panel">
          <p class="note">This account already has a portfolio: <strong>{{ p.fullName }}</strong>. One account has one portfolio.</p>
          <div class="actions"><a class="button" routerLink="/admin/profile">Go to the profile</a></div>
        </section>
      } @else {
        <form class="panel" (submit)="$event.preventDefault(); create()" novalidate>
          <div class="row row--2">
            <label class="field"><span class="field__label">Your name <em>required</em></span>
              <input class="input" required autocomplete="name" autofocus [value]="fullName()" (input)="setName(asInput($event).value)" />
              @if (errors()['name']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }</label>
            <label class="field"><span class="field__label">Address <em>a short name: lower case letters, digits and hyphens</em></span>
              <input class="input input--mono" required pattern="[a-z0-9\-]+" spellcheck="false" [attr.minlength]="limits.slugMin" [attr.maxlength]="limits.slugMax" [value]="slug()" (input)="setSlug(asInput($event).value)" />
              @if (errors()['slug']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
              @else if (shownSlugProblem(); as e) { <span class="note note--bad">{{ e }}</span> }</label>
          </div>
          <label class="field"><span class="field__label">Headline <em>the one line under your name; needed to publish</em></span>
            <input class="input" [value]="headline()" (input)="headline.set(asInput($event).value)" placeholder="Backend engineer, AI filmmaker" />
            @if (errors()['headline']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }</label>
          <label class="field"><span class="field__label">Email <em>required; where people write to you</em></span>
            <input class="input" type="email" required autocomplete="email" [value]="email()" (input)="email.set(asInput($event).value)" />
            @if (errors()['email']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }</label>
          <div class="actions">
            <button class="button" type="submit" [disabled]="busy() || !fullName().trim() || !email().trim() || !!slugProblem()">{{ busy() ? 'Creating…' : 'Create the portfolio' }}</button>
            @if (errors()['form']; as p) { <span class="note note--bad" role="alert">{{ p }}</span> }
          </div>
        </form>
      }
    </div>
  `,
  styles: `
    .steps { margin: 0; padding-inline-start: 1.4em; display: grid; gap: var(--folio-space-2); }
  `
})
export class NewPortfolio {
  private readonly api = inject(PortfolioApi);
  readonly session = inject(AdminSession);

  readonly limits = PORTFOLIO_LIMITS;
  /** Arrived from the danger zone: say that it worked. */
  readonly deleted = inject(ActivatedRoute).snapshot.queryParamMap.has('deleted');
  readonly fullName = signal('');
  readonly slug = signal('');
  readonly headline = signal('');
  readonly email = signal(this.session.user()?.email ?? '');
  readonly busy = signal(false);
  readonly created = signal(false);
  readonly errors = signal<Record<string, string>>({});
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
  /** Not "required" before anything has been typed. */
  readonly shownSlugProblem = computed(() => (this.slug() || this.fullName() ? this.slugProblem() : null));

  private readonly guard = unsavedGuard(() => !this.created() && !!(this.fullName().trim() || this.headline().trim()), 'the new portfolio you have not created');

  askLeave() { return this.guard.ask(); }

  setName(v: string): void {
    this.fullName.set(v);
    this.clear('name');
    if (!this.slugTouched) this.slug.set(suggest(v));
  }

  setSlug(v: string): void {
    this.slugTouched = true;
    this.clear('slug');
    this.slug.set(v.trim().toLowerCase());
  }

  async create(): Promise<void> {
    if (this.slugProblem() || this.busy()) return;
    this.busy.set(true);
    this.errors.set({});
    try {
      await firstValueFrom(this.api.create({ slug: this.slug(), fullName: this.fullName().trim(), headline: this.headline().trim() || null, email: this.email().trim() }));
      this.created.set(true);
      await this.session.refreshPortfolio();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      const text = p.detail || p.title || 'The portfolio could not be created.';
      const code = p.code ?? '';
      if (code === 'portfolio.slug_taken') this.errors.set({ slug: 'That address is taken. Try another, such as one with your surname.' });
      else if (code.startsWith('slug.')) this.errors.set({ slug: text });
      else if (code === 'profile.fullname') this.errors.set({ name: text });
      else if (code === 'profile.headline') this.errors.set({ headline: text });
      else if (code.startsWith('email.')) this.errors.set({ email: text });
      else this.errors.set({ form: p.code === 'network.unavailable' ? 'The server could not be reached. Try again.' : text });
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private clear(field: string): void {
    if (this.errors()[field]) this.errors.update(e => ({ ...e, [field]: '' }));
  }
}

/**
 * The national romanisation of Georgian (2002), the one passports and road signs use. Each
 * letter has one Latin spelling, so a name comes back the way its owner writes it in Latin.
 */
const GEORGIAN: Record<string, string> = {
  'ა': 'a', 'ბ': 'b', 'გ': 'g', 'დ': 'd', 'ე': 'e', 'ვ': 'v', 'ზ': 'z', 'თ': 't', 'ი': 'i', 'კ': 'k',
  'ლ': 'l', 'მ': 'm', 'ნ': 'n', 'ო': 'o', 'პ': 'p', 'ჟ': 'zh', 'რ': 'r', 'ს': 's', 'ტ': 't', 'უ': 'u',
  'ფ': 'p', 'ქ': 'k', 'ღ': 'gh', 'ყ': 'q', 'შ': 'sh', 'ჩ': 'ch', 'ც': 'ts', 'ძ': 'dz', 'წ': 'ts', 'ჭ': 'ch',
  'ხ': 'kh', 'ჯ': 'j', 'ჰ': 'h'
};

/**
 * "Onise Tsotskhalashvili" and "ონისე ცოცხალაშვილი" both give "onise-tsotskhalashvili".
 * Mtavruli capitals (U+1C90…) are folded onto their Mkhedruli letters first; accents come off
 * Latin letters; anything else that is not a-z or a digit becomes a hyphen.
 */
function suggest(name: string): string {
  const folded = [...name].map(c => {
    const code = c.codePointAt(0)!;
    return code >= 0x1c90 && code <= 0x1cba ? String.fromCodePoint(code - 0x1c90 + 0x10d0) : c;
  }).join('');
  const latin = [...folded].map(c => GEORGIAN[c] ?? c).join('');
  return latin.normalize('NFKD').replace(/\p{M}/gu, '').toLowerCase()
    .replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, PORTFOLIO_LIMITS.slugMax).replace(/-+$/, '');
}
