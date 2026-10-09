import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Icon, IconName } from 'design';
import { ApiProblem } from '../../core/api/models';
import { Contact, PORTFOLIO_LIMITS, PortfolioApi, SOCIAL_KINDS, SocialLink, phoneProblem } from './portfolio-api';
import { AdminEnums } from '../shared/enums';

/** The icon each social kind is drawn with on the site, so the form shows the same mark. */
const KIND_ICONS: Record<string, IconName> = {
  GitHub: 'github', LinkedIn: 'linkedin', Upwork: 'upwork', Behance: 'behance', YouTube: 'youtube',
  Telegram: 'telegram', X: 'x', Website: 'website', Other: 'link'
};

/**
 * How to reach the owner: the address the footer shows at display size, a phone, a booking page,
 * and the profiles elsewhere - each named by its kind, so the site draws its mark, with a label
 * only when the kind's own name will not do ("Studio site" for a second Website).
 *
 * Saved as one record, because the API takes it as one. The phone is checked the way the domain
 * checks it (7 to 15 digits, a leading + allowed); the same address twice is refused, and the
 * form says which row before sending. Edits survive the record being read again after another
 * panel saves, and the profile screen asks before leaving with them unsaved.
 */
@Component({
  selector: 'folio-portfolio-contact',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Contact</h2>
      <div class="row row--3">
        <label class="field"><span class="field__label">Email <em>required; the footer</em></span>
          <input class="input" type="email" required [value]="email()" (input)="email.set(asInput($event).value)" autocomplete="email" /></label>
        <label class="field"><span class="field__label">Phone</span>
          <input class="input" type="tel" [value]="phone()" (input)="phone.set(asInput($event).value)" autocomplete="tel" placeholder="+995 5xx xx xx xx" />
          @if (phoneError(); as e) { <span class="note note--bad">{{ e }}</span> }</label>
        <label class="field"><span class="field__label">Booking page</span>
          <input class="input" type="url" [value]="booking()" (input)="booking.set(asInput($event).value)" placeholder="https://cal.com/…" /></label>
      </div>

      <div class="field">
        <span class="field__label">Elsewhere</span>
        @for (s of socials(); track $index; let i = $index, first = $first, last = $last) {
          <div class="social">
            <folio-icon [name]="icon(s.kind)" />
            <select class="input" (change)="set(i, { kind: asSelect($event).value })" [attr.aria-label]="'Kind of link ' + (i + 1)">
              @for (k of kinds; track k) { <option [value]="k" [selected]="k === s.kind">{{ k }}</option> }
            </select>
            <input class="input" type="url" [value]="s.url" (input)="set(i, { url: asInput($event).value })" [attr.aria-label]="'Address of link ' + (i + 1)" placeholder="https://…" />
            <input class="input" [attr.maxlength]="limits.socialLabel" [value]="s.label ?? ''" (input)="set(i, { label: asInput($event).value || null })" [attr.aria-label]="'Label of link ' + (i + 1)" [placeholder]="s.kind" />
            <span class="actions social__acts">
              <button class="ibtn ibtn--small" type="button" (click)="move(i, -1)" [disabled]="first" [attr.aria-label]="'Move link ' + (i + 1) + ' up'"><folio-icon name="chevron-up" /></button>
              <button class="ibtn ibtn--small" type="button" (click)="move(i, 1)" [disabled]="last" [attr.aria-label]="'Move link ' + (i + 1) + ' down'"><folio-icon name="chevron-down" /></button>
              <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="remove(i)" [attr.aria-label]="'Remove link ' + (i + 1)"><folio-icon name="trash" /></button>
            </span>
            @if (duplicateAt() === i) { <span class="note note--bad social__error">The same address is already listed above.</span> }
          </div>
        } @empty {
          <p class="empty">No links yet. Add your GitHub, LinkedIn or anywhere else people can find your work.</p>
        }
        <div class="actions"><button class="button button--quiet button--small" type="button" (click)="add()"><folio-icon name="plus" />Add a link</button></div>
      </div>

      <div class="actions">
        <button class="button" type="button" (click)="save()" [disabled]="busy() || !dirty() || !email().trim() || !!phoneError() || duplicateAt() !== null">Save the contact</button>
        @if (dirty()) { <button class="button button--quiet" type="button" (click)="take(contact())" [disabled]="busy()">Discard changes</button> }
        @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
      </div>
    </section>
  `,
  styles: `
    /* Narrow: the kind, the arrows and the bin on one line, the address and its label under it at full width.
       Wide enough, one line each, the way the sheet sets a list of links. */
    .social { display: grid; gap: var(--folio-space-2); align-items: center; grid-template-columns: auto minmax(0, 1fr) auto; }
    .social > folio-icon { grid-column: 1; grid-row: 1; }
    .social > select { grid-column: 2; grid-row: 1; }
    .social > .social__acts { grid-column: 3; grid-row: 1; }
    .social > input { grid-column: 1 / -1; }
    .social + .social { padding-block-start: var(--folio-space-2); border-block-start: 1px solid var(--folio-border); }
    @container admin-screen (min-width: 760px) {
      .social { grid-template-columns: auto 9rem minmax(0, 2fr) minmax(0, 1fr) auto; }
      .social > folio-icon, .social > select, .social > input, .social > .social__acts { grid-column: auto; grid-row: auto; }
      .social + .social { padding-block-start: 0; border-block-start: 0; }
    }
    .social folio-icon { font-size: 18px; color: var(--folio-text-muted); }
    .social__error { grid-column: 1 / -1; }
    .social__acts { gap: 2px; flex-wrap: nowrap; justify-content: flex-end; }
  `
})
export class ContactPanel {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(PortfolioApi);

  readonly portfolioId = input.required<string>();
  readonly contact = input.required<Contact>();
  readonly saved = output<void>();

  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get kinds() { return this.enums.values('SocialKind', SOCIAL_KINDS); }
  readonly limits = PORTFOLIO_LIMITS;

  readonly email = signal('');
  readonly phone = signal('');
  readonly booking = signal('');
  readonly socials = signal<SocialLink[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly phoneError = computed(() => phoneProblem(this.phone()));
  readonly duplicateAt = computed(() => {
    const seen = new Set<string>();
    const list = this.socials();
    for (let i = 0; i < list.length; i++) {
      const u = list[i].url.trim();
      if (!u) continue;
      if (seen.has(u)) return i;
      seen.add(u);
    }
    return null;
  });

  /** The form as the record last read it: what "unsaved" is measured against. */
  private readonly baseline = signal<string | null>(null);
  private readonly current = computed(() => JSON.stringify([this.email(), this.phone(), this.booking(), this.socials()]));
  /** Whether the form holds edits not yet saved; the profile screen asks before they are lost. */
  readonly dirty = computed(() => this.baseline() !== null && this.current() !== this.baseline());

  constructor() {
    // The parent reads the record again whenever any panel saves. A re-read must not wipe what is
    // being typed here, so it is taken only when this form has nothing unsaved.
    effect(() => {
      const c = this.contact();
      untracked(() => { if (!this.dirty()) this.take(c); });
    });
  }

  /** Fills the form from a stored record and makes that the unsaved baseline. */
  take(c: Contact): void {
    this.email.set(c.email);
    this.phone.set(c.phone ?? '');
    this.booking.set(c.bookingUrl ?? '');
    this.socials.set(c.socials.map(s => ({ ...s, label: s.label === s.kind ? null : s.label })));
    this.baseline.set(this.current());
    this.note.set(null);
  }

  icon(kind: string): IconName { return KIND_ICONS[kind] ?? 'link'; }

  add(): void { this.socials.update(l => [...l, { kind: 'Website', url: '', label: null }]); }
  remove(i: number): void { this.socials.update(l => l.filter((_, j) => j !== i)); }
  set(i: number, change: Partial<SocialLink>): void { this.socials.update(l => l.map((s, j) => (j === i ? { ...s, ...change } : s))); }
  move(i: number, by: number): void {
    this.socials.update(l => {
      const j = i + by;
      if (j < 0 || j >= l.length) return l;
      const n = [...l];
      [n[i], n[j]] = [n[j], n[i]];
      return n;
    });
  }

  async save(): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.updateContact(this.portfolioId(), {
        email: this.email().trim(),
        phone: this.phone().trim() || null,
        bookingUrl: this.booking().trim() || null,
        socials: this.socials().filter(s => s.url.trim()).map(s => ({ kind: s.kind, url: s.url.trim(), label: s.label?.trim() || null }))
      }));
      this.baseline.set(this.current());
      this.note.set({ text: 'Saved.', bad: false });
      this.saved.emit();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}
