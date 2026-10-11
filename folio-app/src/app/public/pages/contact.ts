import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { map } from 'rxjs';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { AVAILABILITY, brandKey, label, socialName } from '../sections/labels';
import { LocalTime } from '../shell/local-time';
import { ContactForms } from './contact-forms';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';

/**
 * Contact, as the sheet draws it (section 09). The title and one sentence on who the owner is open
 * to (their own note, else the status in words); then two cards. Left, the ways on a soft ground:
 * the email large with a button that copies it, the phone and the booking link when published, the
 * owner's places elsewhere as their marks, and the facts - where they are and what time it is
 * there, how soon they answer when they said, and the CV: by email where the site can send mail
 * (the request opens under the card), else as a page. Right: one form. On a phone the form follows
 * the ways.
 *
 * No reference mode here: a reference starts from a piece ("Say something about this piece") or
 * from the References on About, and arrives with `?about=`, which the form reads. Without "Accept
 * feedback" there is no form, and the ways take the page.
 */
@Component({
  selector: 'folio-contact',
  imports: [ContactForms, PageState, RouterLink, Icon, Brand, LocalTime, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <div class="folio-container">
        <!-- The sheet's Contact (section 09): the title and one sentence, then two cards - the ways
             on a soft ground on the left, one form on the right. One column under 900. -->
        <header class="pg">
          <h1 class="pg__title">Contact</h1>
          @if (lead(); as l) { <p class="pg__lead">{{ l }}</p> }
        </header>

        <div class="contact" [class.contact--solo]="!accepts()">
          <div class="side">
            <div class="ways">
              @if (p.contact.email; as email) {
                <div class="ways__part">
                  <span class="meta">{{ 'Email' | t }}</span>
                  <div class="ways__mail">
                    <a class="ways__email" [href]="'mailto:' + email">{{ email }}</a>
                    <button type="button" class="ways__copy" (click)="copy(email)" [attr.aria-label]="copied() ? ('Email copied' | t) : ('Copy email' | t)"><folio-icon [name]="copied() ? 'check' : 'copy'" /></button>
                    <span class="folio-visually-hidden" aria-live="polite">{{ copied() ? ('Email copied' | t) : '' }}</span>
                  </div>
                </div>
              }
              @if (p.contact.phone || p.contact.bookingUrl) {
                <div class="ways__lines">
                  @if (p.contact.phone; as phone) { <a class="ways__line" [href]="'tel:' + phone"><folio-icon name="phone" />{{ phone }}</a> }
                  @if (p.contact.bookingUrl; as url) { <a class="ways__line" [href]="url" rel="noopener" target="_blank"><folio-icon name="calendar" />{{ 'Book a call' | t }} <folio-icon class="ext" name="external" /></a> }
                </div>
              }

              @if (socials().length) {
                <div class="ways__part">
                  <span class="meta">{{ 'Elsewhere' | t }}</span>
                  <ul class="ways__social" [attr.aria-label]="'Elsewhere' | t">
                    @for (s of socials(); track s.url) {
                      <li><a class="ways__tile" [href]="s.url" rel="me noopener" target="_blank" [attr.aria-label]="s.name" [attr.title]="s.name">
                        @if (s.brand) { <folio-brand [icon]="s.brand" [name]="s.name" /> } @else { <span class="tile"><folio-icon name="external" /></span> }
                      </a></li>
                    }
                  </ul>
                </div>
              }

              <dl class="facts">
                @if (p.location) { <div><dt>{{ 'Based in' | t }}</dt><dd><folio-local-time [offset]="false" [now]="true" /></dd></div> }
                @if (p.responseTime; as soon) { <div><dt>{{ 'Answers in' | t }}</dt><dd>{{ soon }}</dd></div> }
                <div>
                  <dt>CV</dt>
                  <dd>
                    @if (site.cvByEmail()) {
                      <button type="button" class="folio-link facts__link" [attr.aria-expanded]="cvOpen()" aria-controls="contact-cv" (click)="toggleCv()">{{ 'Request a copy by email' | t }} <folio-icon [name]="cvOpen() ? 'chevron-up' : 'arrow'" /></button>
                    } @else {
                      <a class="folio-link facts__link" routerLink="/cv" [queryParams]="site.carried()">{{ 'Read it online' | t }} <folio-icon name="arrow" /></a>
                    }
                  </dd>
                </div>
              </dl>
            </div>

            <!-- The CV by email opens here, under the facts that offered it; the CV itself stays a page. -->
            @if (site.cvByEmail() && cvOpen()) {
              <folio-contact-forms id="contact-cv" class="card card--cv" [portfolio]="p" part="cv" [since]="arrived" />
            }
          </div>

          @if (accepts()) {
            <folio-contact-forms class="card" [portfolio]="p" [about]="about()" part="note" [simple]="true" [since]="arrived" />
          }
        </div>
      </div>
    } @else {
      <div class="folio-container"><folio-page-state [problem]="site.problem()" loading="Loading the contact details" unreadable="The contact details could not be read just now." shape="contact" /></div>
    }
  `,
  styles: `
    :host { display: block; }

    /* ---- the head: the sheet's .pg - 32 above, 24 below (16 above on a phone) ------------ */
    .pg { display: grid; gap: 10px; padding-block: 32px 24px; }
    .pg__title { margin: 0; font-size: 2.75rem; font-weight: 600; letter-spacing: -0.035em; line-height: 1.05; color: var(--folio-text-title); }
    .pg__lead { margin: 0; max-inline-size: 46ch; font-size: 1.1875rem; line-height: 1.5; color: var(--folio-text-muted); text-wrap: pretty; }
    :host-context([lang='ka']) .pg__title { letter-spacing: -0.02em; line-height: 1.12; }
    :host-context([lang='ka']) .pg__lead { line-height: 1.55; }
    @media (max-width: 899.98px) { .pg__title { font-size: 2.125rem; } .pg__lead { font-size: 1.09375rem; } }
    @media (max-width: 599.98px) { .pg { padding-block-start: 16px; gap: 8px; } .pg__title { font-size: 1.75rem; } .pg__lead { font-size: 1rem; } }

    /* ---- two cards, 5/7, 24 apart; one column under 900 ----------------------------------- */
    .contact { display: grid; gap: 24px; padding-block: 8px 72px; align-items: start; }
    @media (min-width: 900px) { .contact { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); } .contact--solo { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 599.98px) { .contact { gap: 16px; padding-block: 4px 48px; } }
    .side { display: grid; gap: 16px; align-content: start; min-inline-size: 0; }

    /* ---- the ways, on the soft ground ------------------------------------------------------ */
    .ways { display: grid; gap: 20px; justify-items: start; min-inline-size: 0; padding: 28px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-raised); }
    @media (max-width: 599.98px) { .ways { padding: 20px; border-radius: 14px; } }
    .ways__part { display: grid; gap: 10px; justify-items: start; min-inline-size: 0; max-inline-size: 100%; }
    .meta { font-family: var(--folio-font-mono); font-size: 0.75rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .ways__mail { display: flex; align-items: center; gap: 6px; min-inline-size: 0; max-inline-size: 100%; }
    .ways__email { min-inline-size: 0; font-size: 1.5rem; font-weight: 500; letter-spacing: -0.025em; color: var(--folio-text-title); text-decoration: none; overflow-wrap: anywhere; transition: color var(--folio-duration-small) var(--folio-ease); }
    @media (max-width: 599.98px) { .ways__email { font-size: 1.25rem; } }
    .ways__email:hover { color: var(--folio-accent); }
    .ways__email:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 4px; border-radius: 4px; }
    .ways__copy { display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; padding: 0; border: 0; border-radius: 10px; background: transparent; color: var(--folio-text-muted); cursor: pointer; flex: none; transition: background-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease); }
    .ways__copy folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; }
    .ways__copy:hover { background: var(--folio-surface); color: var(--folio-text-title); }
    .ways__copy:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .ways__lines { display: grid; gap: 4px; justify-items: start; }
    .ways__line { display: inline-flex; align-items: center; gap: 8px; min-block-size: 36px; color: var(--folio-text-title); font-size: 0.9375rem; font-weight: 500; text-decoration: none; }
    .ways__line folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; color: var(--folio-text-muted); } .ways__line .ext { inline-size: 14px; block-size: 14px; }
    .ways__line:hover { color: var(--folio-accent); }
    .ways__social { display: flex; flex-wrap: wrap; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .ways__tile { display: block; border-radius: 10px; transition: scale 120ms var(--folio-ease); }
    .ways__tile:active { scale: 0.94; }
    .ways__tile folio-brand, .ways__tile .tile { transition: background-color var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease); }
    .ways__tile:hover folio-brand, .ways__tile:hover .tile, .ways__tile:active folio-brand, .ways__tile:active .tile { border-color: var(--folio-control); background: var(--folio-raised); }
    .ways__tile:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .tile { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-edge); border-radius: 10px; background: var(--folio-surface); color: var(--folio-text-title); }
    .tile folio-icon { inline-size: 22px; block-size: 22px; vertical-align: 0; }

    /* The facts: where, how soon, the CV - 104 for the term, the rest for what it says. */
    .facts { display: grid; gap: 10px; inline-size: 100%; margin: 0; }
    .facts div { display: grid; grid-template-columns: 104px minmax(0, 1fr); gap: 12px; align-items: baseline; font-size: 0.90625rem; }
    .facts dt { color: var(--folio-text-faint); }
    .facts dd { margin: 0; min-inline-size: 0; color: var(--folio-text-title); font-weight: 500; }
    .facts__link { display: inline-flex; align-items: center; gap: 4px; min-block-size: 24px; padding: 0; border: 0; background: none; font: inherit; font-weight: 600; cursor: pointer; text-align: start; }
    @media (max-width: 599.98px) {
      .facts { gap: 8px; }
      .facts div { grid-template-columns: minmax(0, 1fr); gap: 0; font-size: 0.875rem; }
      .facts dt { font-family: var(--folio-font-mono); font-size: 0.71875rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); }
    }

    /* ---- the form, in its card -------------------------------------------------------------- */
    .card { display: block; min-inline-size: 0; padding: 28px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); }
    @media (max-width: 599.98px) { .card { padding: 20px; border-radius: 14px; } }
  `
})
export class ContactPage {
  readonly site = inject(SiteStore);
  /** When the reader reached this page: both forms' sends are timed from here (ContactForms.since). */
  readonly arrived = new Date().toISOString();
  private readonly seo = inject(SeoWriter);

  /** `?about=` a piece's slug: the reader came from its case study to say something about it. */
  readonly about = toSignal(inject(ActivatedRoute).queryParamMap.pipe(map(q => q.get('about'))), { initialValue: null });

  /** Whether the owner takes notes and references at all. */
  readonly accepts = computed(() => this.site.portfolio()?.feedbackPolicy?.acceptsFeedback ?? true);

  readonly open = computed(() => {
    const a = this.site.portfolio()?.availability;
    return !!a && a !== 'Unavailable';
  });

  /** The CV request, open under the facts that offered it. */
  readonly cvOpen = signal(false);

  toggleCv(): void {
    const open = !this.cvOpen();
    this.cvOpen.set(open);
    // Into view, and no further: focusing its field would have the form scold an address the
    // reader never meant to give the moment they moved on to the note instead.
    if (open) setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#contact-cv')?.scrollIntoView({ behavior: 'smooth', block: 'nearest' }));
  }

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The one sentence under the title: the owner's own note on availability, else the status in words. */
  readonly lead = computed(() => {
    const p = this.site.portfolio();
    if (!p) return '';
    const own = (p.availabilityNote ?? '').trim();
    const said = own || label(AVAILABILITY, p.availability);
    return said ? (/[.!?…]$/.test(said) ? said : `${said}.`) : '';
  });

  readonly socials = computed(() =>
    (this.site.portfolio()?.contact?.socials ?? []).map(s => ({
      url: s.url, name: s.label || socialName(s.kind, s.url), brand: brandKey(s.kind, s.url)
    })));

  readonly copied = signal(false);
  private copiedTimer: ReturnType<typeof setTimeout> | undefined;

  async copy(email: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(email);
      this.copied.set(true);
      clearTimeout(this.copiedTimer);
      this.copiedTimer = setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // No clipboard (an insecure origin, a refused permission): the address is on screen to select.
    }
  }

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(null, { title: `Contact – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}
