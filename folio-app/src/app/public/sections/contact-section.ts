import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { Contact, PortfolioSection } from '../../core/api/models';
import { SECTION_TITLES, SOCIAL, SOCIAL_ICON, brandKey, label, socialName } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Contact`. The email at the size that says it is the point, with a button that
 * copies it; the phone and the booking link when the owner published them; the places elsewhere
 * as their real marks on tiles. On Home the email and a link to the Contact page; on About and
 * the Contact page all of it (`bare` drops the heading where the page's own title is one).
 */
@Component({
  selector: 'folio-contact-section',
  imports: [RouterLink, Icon, Brand, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "bare() ? null : 'section-' + section().key", '[attr.aria-label]': "bare() ? 'Ways to reach me' : null", '[class.section--teaser]': 'teaser()', '[class.section--bare]': 'bare()' },
  styleUrl: './section.css',
  template: `
    @if (!bare()) {
      <header class="section__head">
        <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
      </header>
    }

    <div class="section__body contact">
      @if (contact().email; as email) {
        <div class="contact__email-line">
          <a class="contact__email" [href]="'mailto:' + email">{{ email }}</a>
          <button type="button" class="folio-button folio-button--small contact__copy" (click)="copy(email)" [attr.aria-label]="copied() ? ('Copied' | t) : ('Copy the email address' | t)">
            <folio-icon [name]="copied() ? 'check' : 'copy'" />{{ copied() ? ('Copied' | t) : ('Copy' | t) }}
          </button>
          <span class="sr" role="status">{{ copied() ? ('Email address copied.' | t) : '' }}</span>
        </div>
      }

      @if (!teaser() && (contact().phone || contact().bookingUrl)) {
        <ul class="contact__ways spec-items">
          @if (contact().phone; as phone) {
            <li><a [href]="'tel:' + phone"><folio-icon name="phone" />{{ phone }}</a></li>
          }
          @if (contact().bookingUrl; as booking) {
            <li><a [href]="booking" rel="noopener" target="_blank"><folio-icon name="calendar" />{{ 'Book a call' | t }}</a></li>
          }
        </ul>
      }

      @if (contact().socials.length > 0) {
        <ul class="contact__socials" [attr.aria-label]="'Elsewhere' | t">
          @for (s of contact().socials; track s.url) {
            <li>
              <a class="contact__social" [href]="s.url" rel="me noopener" target="_blank">
                @if (brandKey(s.kind, s.url); as key) {
                  <folio-brand [icon]="key" [name]="socialName(s.kind, s.url)" />
                } @else {
                  <span class="contact__mark" aria-hidden="true"><folio-icon [name]="icon(s.kind)" /></span>
                }
                <span>{{ s.label || socialName(s.kind, s.url) }}</span>
              </a>
            </li>
          }
        </ul>
      }

      @if (teaser()) {
        <a class="section__more" routerLink="/contact" queryParamsHandling="preserve">{{ 'Write to me' | t }} <folio-icon name="arrow" /></a>
      }
    </div>
  `,
  styles: `
    /* On the Contact page the page's own title is the heading; the section is the body alone. */
    :host(.section--bare) { display: block; border-block-start: 0; padding-block: 0; }

    .contact { display: grid; gap: var(--folio-space-4); align-content: start; }

    .contact__email-line { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2) var(--folio-space-3); }
    .contact__email {
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-3);
      font-weight: 600;
      line-height: 1.15;
      letter-spacing: -0.015em;
      color: var(--folio-text-title);
      text-decoration: none;
      overflow-wrap: anywhere;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    :host(.section--teaser) .contact__email { font-size: var(--folio-step-2); }
    .contact__email:hover { color: var(--folio-accent); }
    .contact__email:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .contact__copy { flex-shrink: 0; }

    .contact__ways { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-4); padding: 0; margin: 0; list-style: none; }
    .contact__ways a {
      display: inline-flex; align-items: center; gap: var(--folio-space-2); min-block-size: 44px;
      color: var(--folio-text); font-weight: 600; text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .contact__ways a:hover { color: var(--folio-accent); }
    .contact__ways folio-icon { inline-size: 18px; block-size: 18px; color: var(--folio-text-muted); }

    /* Each place elsewhere: its real mark on a 36px tile, its name beside it - no box around the pair. */
    .contact__socials { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-4); padding: 0; margin: 0; list-style: none; }
    .contact__social {
      --brand-size: 36px;
      display: inline-flex; align-items: center; gap: var(--folio-space-2); min-block-size: 44px;
      color: var(--folio-text); font-size: var(--folio-step--1); font-weight: 500; text-decoration: none;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .contact__social folio-brand, .contact__mark { border-radius: var(--folio-radius-tile); }
    .contact__social:hover { color: var(--folio-accent); }
    .contact__social:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-tile); }
    .contact__mark {
      display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px;
      border: 1px solid var(--folio-border); background: var(--folio-raised); color: var(--folio-text-muted);
    }
    .contact__mark folio-icon { inline-size: 18px; block-size: 18px; }

    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
  `
})
export class ContactSection {
  private readonly document = inject(DOCUMENT);

  readonly section = input.required<PortfolioSection>();
  readonly contact = input.required<Contact>();
  readonly density = input<'teaser' | 'full'>('full');
  /** Without its heading and rail - for a page whose own title is the heading. */
  readonly bare = input(false);

  readonly title = SECTION_TITLES.Contact;
  readonly teaser = computed(() => this.density() === 'teaser');

  /** The copy button says "Copied" for two seconds after it worked. */
  readonly copied = signal(false);
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => { if (this.timer) clearTimeout(this.timer); });
  }

  async copy(email: string): Promise<void> {
    try {
      await this.document.defaultView?.navigator.clipboard.writeText(email);
      this.copied.set(true);
      if (this.timer) clearTimeout(this.timer);
      this.timer = setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // No clipboard here (an insecure origin, a refused permission): the address is a mailto link anyway.
    }
  }

  kind(kind: string): string {
    return label(SOCIAL, kind);
  }

  brandKey = brandKey;
  socialName = socialName;

  icon(kind: string) {
    return SOCIAL_ICON[kind] ?? 'link';
  }
}
