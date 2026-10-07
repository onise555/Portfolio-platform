import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { Contact, PortfolioSection } from '../../core/api/models';
import { SECTION_TITLES, SOCIAL, SOCIAL_ICON, brandKey, label, SECTION_ICONS, socialName } from './labels';

/**
 * `SectionKind.Contact`. The email at a size that says it is the point, the phone and the
 * booking link when they exist, and the socials as their kind's name. On Home the email and a
 * link; on the Contact page all of it, and the two forms live beside it (FRONTEND-DESIGN §13).
 */
@Component({
  selector: 'folio-contact-section',
  imports: [RouterLink, Icon, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--bare]': 'bare()' },
  styleUrl: './section.css',
  template: `
    @if (!bare()) {
      <h2 class="section__heading" [id]="'section-' + section().key">
        <folio-icon class="section__icon" [name]="headingIcon" />{{ section().title ?? title }}
      </h2>
    }

    <div class="section__body">
      @if (contact().email; as email) {
        <a class="contact__email" [href]="'mailto:' + email"><folio-icon name="mail" />{{ email }}</a>
      } @else {
        <p class="section__empty">No address published.</p>
      }

      @if (!teaser()) {
        <ul class="contact__ways spec-items">
          @if (contact().phone; as phone) {
            <li><a [href]="'tel:' + phone"><folio-icon name="phone" />{{ phone }}</a></li>
          }
          @if (contact().bookingUrl; as booking) {
            <li><a [href]="booking" rel="noopener"><folio-icon name="calendar" />Book a call</a></li>
          }
        </ul>
      }

      @if (contact().socials.length > 0) {
        <ul class="contact__socials" aria-label="Elsewhere">
          @for (s of contact().socials; track s.url) {
            <li>
              <a class="contact__social" [href]="s.url" rel="me noopener">
                @if (brandKey(s.kind, s.url); as key) {
                  <folio-brand [icon]="key" [name]="socialName(s.kind, s.url)" />
                } @else {
                  <span class="row__logo contact__mark" aria-hidden="true"><folio-icon [name]="icon(s.kind)" /></span>
                }
                <span>{{ s.label || socialName(s.kind, s.url) }}</span>
              </a>
            </li>
          }
        </ul>
      }

      @if (teaser()) {
        <a class="section__more" routerLink="/contact" queryParamsHandling="preserve">Write to me <folio-icon name="arrow" /></a>
      }
    </div>
  `,
  styles: `
    .contact__email {
      display: inline-flex; align-items: center; gap: 0.4em;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-1);
      font-weight: 600;
      text-decoration: none;
      margin-block-end: var(--folio-space-3);
      overflow-wrap: anywhere;
    }
    :host(:not(.section--teaser)) .contact__email { font-size: var(--folio-step-2); }
    .contact__email folio-icon { color: var(--folio-text-muted); }
    .contact__email:hover { text-decoration: underline; }
    /* On the Contact page the page's own title is the heading; the section is the body alone. */
    :host(.section--bare) { grid-template-columns: minmax(0, 1fr); border-block-start: 0; padding-block-start: 0; }
    .contact__ways { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); padding: 0; margin: 0 0 var(--folio-space-3); list-style: none; }
    .contact__ways a { display: inline-flex; align-items: center; gap: 0.4em; text-decoration: none; }
    .contact__ways a:hover { text-decoration: underline; }
    /* Each place elsewhere as a tile: the brand's mark in its colour, the name beside it. */
    .contact__socials { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); padding: 0; margin: 0; list-style: none; }
    .contact__social {
      display: inline-flex; align-items: center; gap: var(--folio-space-2);
      --brand-size: 36px;
      padding: var(--folio-space-1) var(--folio-space-3) var(--folio-space-1) var(--folio-space-1);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge);
      color: var(--folio-text);
      font-weight: 500;
      text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .contact__social:hover { border-color: var(--folio-text); }
    .contact__social folio-brand { border: 0; background: transparent; }
    .contact__mark { inline-size: 36px; block-size: 36px; border: 0; background: transparent; }
  `
})
export class ContactSection {
  readonly section = input.required<PortfolioSection>();
  readonly contact = input.required<Contact>();
  readonly density = input<'teaser' | 'full'>('full');
  /** Without its heading and rail - for a page whose own title is the heading. */
  readonly bare = input(false);

  readonly title = SECTION_TITLES.Contact;
  readonly headingIcon = SECTION_ICONS.Contact;
  readonly teaser = computed(() => this.density() === 'teaser');

  kind(kind: string): string {
    return label(SOCIAL, kind);
  }

  brandKey = brandKey;
  socialName = socialName;

  icon(kind: string) {
    return SOCIAL_ICON[kind] ?? 'link';
  }
}
