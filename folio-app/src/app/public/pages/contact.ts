import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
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
 * Contact. Left: the title, one sentence on who the owner is open to (their own note, else the
 * status in words), the email large with a button that copies it, the phone and the booking link
 * when published, the owner's places elsewhere as their marks, where they are and what time it is
 * there, and the CV as one link. Right: one form in a card - a note to the owner - and, where the
 * site can send mail, the CV request under it. On a phone the form follows the ways.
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
      <div class="contact folio-container" [class.contact--solo]="!accepts()">
        <div class="ways">
          <h1 class="ways__title">Contact</h1>
          @if (lead(); as l) { <p class="ways__lead"><i class="dot" [class.dot--off]="!open()" aria-hidden="true"></i>{{ l }}</p> }

          <!-- The ways to reach the owner, on one quiet card. -->
          <div class="ways__card">
          @if (p.contact.email; as email) {
            <div class="ways__mail">
              <a class="ways__email" [href]="'mailto:' + email">{{ email }}</a>
              <button type="button" class="ways__copy" (click)="copy(email)" [attr.aria-label]="copied() ? ('Email copied' | t) : ('Copy email' | t)"><folio-icon [name]="copied() ? 'check' : 'copy'" /></button>
              <span class="folio-visually-hidden" aria-live="polite">{{ copied() ? ('Email copied' | t) : '' }}</span>
            </div>
          }
          @if (p.contact.phone; as phone) { <a class="ways__line" [href]="'tel:' + phone"><folio-icon name="phone" />{{ phone }}</a> }
          @if (p.contact.bookingUrl; as url) { <a class="ways__line" [href]="url" rel="noopener" target="_blank"><folio-icon name="calendar" />{{ 'Book a call' | t }} <folio-icon class="ext" name="external" /></a> }

          @if (socials().length) {
            <ul class="ways__social" [attr.aria-label]="'Elsewhere' | t">
              @for (s of socials(); track s.url) {
                <li><a class="ways__tile" [href]="s.url" rel="me noopener" target="_blank" [attr.aria-label]="s.name" [attr.title]="s.name">
                  @if (s.brand) { <folio-brand [icon]="s.brand" [name]="s.name" /> } @else { <span class="tile"><folio-icon name="external" /></span> }
                </a></li>
              }
            </ul>
          }

          <dl class="facts">
            @if (p.location) { <div><dt>{{ 'Based in' | t }}</dt><dd><folio-local-time /></dd></div> }
            <div><dt>CV</dt><dd><a class="folio-link" routerLink="/cv" [queryParams]="site.carried()">{{ 'Read it online' | t }} <folio-icon name="arrow" /></a></dd></div>
          </dl>
          </div>
        </div>

        @if (accepts()) {
          <div class="forms">
            <folio-contact-forms class="card" [portfolio]="p" [about]="about()" part="note" [simple]="true" />
            @if (site.cvByEmail()) {
              <folio-contact-forms class="card" [portfolio]="p" part="cv" />
            }
          </div>
        }
      </div>
    } @else {
      <div class="folio-container"><folio-page-state [problem]="site.problem()" loading="Loading the contact details" unreadable="The contact details could not be read just now." shape="contact" /></div>
    }
  `,
  styles: `
    :host { display: block; padding-block-end: 24px; }
    .contact { display: grid; gap: 32px; padding-block: 12px 0; align-items: start; }
    @media (min-width: 960px) { .contact { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); gap: 72px; padding-block-start: 36px; } .contact--solo { grid-template-columns: minmax(0, 1fr); } }

    /* ---- the ways ------------------------------------------------------------------------- */
    .ways { display: grid; gap: 20px; justify-items: start; min-inline-size: 0; }
    .ways__card { display: grid; gap: 18px; justify-items: start; inline-size: 100%; padding: 20px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-raised); min-inline-size: 0; }
    @media (min-width: 600px) { .ways__card { padding: 24px 28px; } }
    .ways__title { margin: 0; font-size: clamp(2rem, 1.5rem + 1.6vw, 2.75rem); font-weight: 600; letter-spacing: -0.035em; line-height: 1.05; color: var(--folio-text-title); }
    .ways__lead { margin: 0; display: flex; align-items: flex-start; gap: 10px; max-inline-size: 44ch; font-size: clamp(1rem, 0.95rem + 0.3vw, 1.125rem); line-height: 1.5; color: var(--folio-text-muted); text-wrap: pretty; }
    .dot { flex: none; display: inline-block; inline-size: 8px; block-size: 8px; margin-block-start: 8px; border-radius: 50%; background: var(--folio-signal); box-shadow: 0 0 0 3px color-mix(in oklab, var(--folio-signal) 22%, transparent); }
    .dot--off { background: var(--folio-text-faint); box-shadow: none; }

    .ways__mail { display: flex; align-items: center; gap: 6px; min-inline-size: 0; max-inline-size: 100%; }
    .ways__email { min-inline-size: 0; font-size: clamp(1.375rem, 1.1rem + 1vw, 1.875rem); font-weight: 500; letter-spacing: -0.02em; color: var(--folio-text-title); text-decoration: none; overflow-wrap: anywhere; transition: color var(--folio-duration-small) var(--folio-ease); }
    .ways__email:hover { color: var(--folio-accent); }
    .ways__email:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 4px; border-radius: 4px; }
    .ways__copy { display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; padding: 0; border: 0; border-radius: 10px; background: transparent; color: var(--folio-text-muted); cursor: pointer; flex: none; transition: background-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease); }
    .ways__copy folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; }
    .ways__copy:hover { background: var(--folio-raised); color: var(--folio-text-title); }
    .ways__copy:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .ways__line { display: inline-flex; align-items: center; gap: 8px; min-block-size: 36px; color: var(--folio-text-title); font-size: 0.9375rem; font-weight: 500; text-decoration: none; }
    .ways__line folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; color: var(--folio-text-muted); } .ways__line .ext { inline-size: 14px; block-size: 14px; }
    .ways__line:hover { color: var(--folio-accent); }
    .ways__social { display: flex; flex-wrap: wrap; gap: 8px; margin: 0; padding: 0; list-style: none; --brand-size: 40px; }
    .ways__tile { display: block; border-radius: var(--folio-radius-tile); transition: translate var(--folio-duration-small) var(--folio-ease); }
    .ways__tile:hover { translate: 0 var(--folio-hover-lift); } .ways__tile:hover folio-brand, .ways__tile:hover .tile { border-color: var(--folio-control); }
    .ways__tile:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .tile { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border: 1px solid var(--folio-edge); border-radius: var(--folio-radius-tile); background: var(--folio-surface); color: var(--folio-text-title); }
    .tile folio-icon { inline-size: 18px; block-size: 18px; vertical-align: 0; }
    .facts { display: grid; gap: 10px; margin: 4px 0 0; padding-block-start: 16px; border-block-start: 1px solid var(--folio-border); inline-size: 100%; }
    .facts div { display: grid; grid-template-columns: 7.5rem minmax(0, 1fr); gap: 12px; align-items: baseline; font-size: 0.9375rem; }
    .facts dt { color: var(--folio-text-faint); } .facts dd { margin: 0; color: var(--folio-text-title); font-weight: 500; }
    .facts folio-local-time { font-size: 0.8125rem; }

    /* ---- the form, in a card ------------------------------------------------------------- */
    .forms { display: grid; gap: 20px; min-inline-size: 0; }
    .card { display: block; padding: 20px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); }
    @media (min-width: 600px) { .card { padding: 28px; } }
  `
})
export class ContactPage {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  /** `?about=` a piece's slug: the reader came from its case study to say something about it. */
  readonly about = toSignal(inject(ActivatedRoute).queryParamMap.pipe(map(q => q.get('about'))), { initialValue: null });

  /** Whether the owner takes notes and references at all. */
  readonly accepts = computed(() => this.site.portfolio()?.feedbackPolicy?.acceptsFeedback ?? true);

  readonly open = computed(() => {
    const a = this.site.portfolio()?.availability;
    return !!a && a !== 'Unavailable';
  });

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
