import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { Contact, PortfolioSection } from '../../core/api/models';
import { SECTION_TITLES, SOCIAL, SOCIAL_ICON, label, SECTION_ICONS } from './labels';

/**
 * `SectionKind.Contact`. The email at a size that says it is the point, the phone and the
 * booking link when they exist, and the socials as their kind's name. On Home the email and a
 * link; on the Contact page all of it, and the two forms live beside it (FRONTEND-DESIGN §13).
 */
@Component({
  selector: 'folio-contact-section',
  imports: [RouterLink, Icon],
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
        <ul class="contact__ways">
          @if (contact().phone; as phone) {
            <li><a [href]="'tel:' + phone"><folio-icon name="phone" />{{ phone }}</a></li>
          }
          @if (contact().bookingUrl; as booking) {
            <li><a [href]="booking" rel="noopener"><folio-icon name="calendar" />Book a call</a></li>
          }
        </ul>
      }

      @if (contact().socials.length > 0) {
        <ul class="chips contact__socials" aria-label="Elsewhere">
          @for (s of contact().socials; track s.url) {
            <li><a class="chip" [href]="s.url" rel="me noopener"><folio-icon [name]="icon(s.kind)" />{{ s.label || kind(s.kind) }}</a></li>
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
    /* The socials are words with a line under them, not a third row of buttons: the hero has the
       site's two buttons and nothing else on the page should compete with them. */
    .contact__socials { gap: var(--folio-space-4); }
    .contact__socials .chip {
      display: inline-flex; align-items: center; gap: 0.45em;
      padding: 0; border: 0; border-radius: 0;
      font-size: var(--folio-step-0); color: var(--folio-text);
      text-decoration: underline;
      text-decoration-color: color-mix(in oklab, var(--folio-text) 30%, transparent);
      text-underline-offset: 0.2em;
      transition: text-decoration-color var(--folio-duration-small) var(--folio-ease);
    }
    .contact__socials .chip folio-icon { color: var(--folio-text-muted); }
    .contact__socials a:hover { text-decoration-color: var(--folio-accent); }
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

  icon(kind: string) {
    return SOCIAL_ICON[kind] ?? 'link';
  }
}
