import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { ContactSection } from '../sections/contact-section';
import { ContactForms } from './contact-forms';
import { PageState } from './page-state';

/**
 * Contact - FRONTEND-DESIGN §15. The email, the phone, the booking link, the socials, in
 * full, with a line on how and when the owner answers; then the two forms - a note, and
 * "send me the CV".
 *
 * Rendered even when the owner hid the Contact section from Home: the page is the site's
 * shape, the section is the owner's teaser of it.
 */
@Component({
  selector: 'folio-contact',
  imports: [ContactSection, ContactForms, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <header class="contact__head">
        <h1 class="contact__title">Contact</h1>
        <p class="contact__lead">
          @if (p.availabilityNote) { {{ p.availabilityNote }}. }
          @if (p.location) { Based in {{ p.location }}. }
          Email is the fastest way; a note here reaches the same inbox.
        </p>
      </header>
      <div class="contact__ways">
        <folio-contact-section [section]="section()" [contact]="p.contact" density="full" [bare]="true" />
      </div>
      <folio-contact-forms [portfolio]="p" />
    } @else {
      <folio-page-state [problem]="site.problem()" />
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: var(--folio-page);
      margin-inline: auto;
      padding-inline: var(--folio-space-4);
    }
    .contact__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5) var(--folio-space-4); }
    .contact__title { font-size: var(--folio-step-4); }
    .contact__lead { margin: 0; font-size: var(--folio-step-0); color: var(--folio-text-muted); max-inline-size: 52ch; }
    .contact__ways { margin-block-end: var(--folio-space-5); }
  `
})
export class ContactPage {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  /** The owner's Contact section if there is one - its title - or a stand-in for the page. */
  readonly section = computed<PortfolioSection>(() =>
    this.site.sections().find(s => s.kind === 'Contact') ?? { kind: 'Contact', key: 'contact', order: 0, isVisible: true }
  );

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(null, { title: `Contact – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}
