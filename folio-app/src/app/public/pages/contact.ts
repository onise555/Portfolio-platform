import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { map } from 'rxjs';
import { PortfolioSection, PublicSite } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { AVAILABILITY, label } from '../sections/labels';
import { ContactSection } from '../sections/contact-section';
import { ContactForms } from './contact-forms';
import { PageState } from './page-state';

/**
 * Contact - FRONTEND-DESIGN §15 and the spec's Contact part. One title and one sentence - who
 * the owner is open to, from their availability - then, on a wide screen, the form in seven
 * columns and the other ways in five: the email large with Copy, the phone and the booking link
 * when published, the places elsewhere, where the owner is and their time zone ("Tbilisi ·
 * UTC+4"), and the CV - by email where the site can send it, else a link to the CV page. On a
 * phone the ways come first, the form after. No promise about how soon an answer comes: that is
 * the owner's to make, and the page does not make it for them.
 *
 * Rendered even when the owner hid the Contact section from Home: the page is the site's
 * shape, the section is the owner's teaser of it. Without "Accept feedback" there is no form,
 * and the ways take the page.
 */
@Component({
  selector: 'folio-contact',
  imports: [ContactSection, ContactForms, PageState, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <header class="contact__head">
        <h1 class="contact__title">Contact</h1>
        @if (lead(); as l) {
          <p class="contact__lead"><span class="contact__dot" [class.contact__dot--on]="open()" aria-hidden="true"></span>{{ l }}</p>
        }
      </header>

      <div class="contact__grid" [class.contact__grid--solo]="!accepts()">
        @if (accepts()) {
          <folio-contact-forms class="contact__form" [portfolio]="p" [about]="about()" part="note" />
        }

        <aside class="contact__reach" aria-label="Other ways to reach me">
          <folio-contact-section [section]="section()" [contact]="p.contact" density="full" [bare]="true" />
          @if (p.location || zone()) {
            <p class="contact__place">
              <folio-icon name="pin" />
              @if (p.location) { <span>{{ p.location }}</span> }
              @if (zone(); as z) { <span>{{ z }}</span> }
            </p>
          }
        </aside>

        <div class="contact__cv">
          @if (site.cvByEmail()) {
            <folio-contact-forms [portfolio]="p" part="cv" />
          } @else {
            <a class="folio-link" routerLink="/cv" [queryParams]="site.carried()">Read the CV <folio-icon name="arrow" /></a>
          }
        </div>
      </div>
    } @else {
      <folio-page-state [problem]="site.problem()" loading="Loading the contact details" shape="contact" />
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding-inline: var(--folio-gutter);
      padding-block-end: var(--folio-section);
    }
    .contact__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5) var(--folio-space-5); max-inline-size: 46rem; }
    .contact__title { margin: 0; font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); }
    .contact__lead { margin: 0; display: flex; align-items: baseline; gap: var(--folio-space-2); font-size: var(--folio-step-1); line-height: 1.45; color: var(--folio-text-muted); text-wrap: pretty; }
    .contact__dot { display: none; }
    .contact__dot--on { display: inline-block; flex-shrink: 0; inline-size: 8px; block-size: 8px; border-radius: 50%; background: var(--folio-horizon-glow); translate: 0 -0.15em; }

    .contact__grid {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      grid-template-areas: 'reach' 'form' 'cv';
      gap: var(--folio-section) var(--folio-space-6);
      padding-block-start: var(--folio-space-5);
      border-block-start: 1px solid var(--folio-border);
    }
    .contact__form { grid-area: form; }
    .contact__reach { grid-area: reach; display: grid; gap: var(--folio-space-4); align-content: start; min-inline-size: 0; }
    .contact__cv { grid-area: cv; min-inline-size: 0; }
    .contact__grid--solo { grid-template-areas: 'reach' 'cv'; }

    @media (min-width: 960px) {
      .contact__grid {
        grid-template-columns: minmax(0, 7fr) minmax(0, 5fr);
        grid-template-rows: auto 1fr;
        grid-template-areas: 'form reach' 'form cv';
        row-gap: var(--folio-space-6);
      }
      .contact__grid--solo { grid-template-rows: auto; grid-template-areas: 'reach cv'; }
      .contact__reach, .contact__cv { padding-inline-start: var(--folio-space-5); border-inline-start: 1px solid var(--folio-border); }
      .contact__grid--solo .contact__reach { padding-inline-start: 0; border-inline-start: 0; }
    }

    .contact__place { margin: 0; display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .contact__place folio-icon { inline-size: 16px; block-size: 16px; color: var(--folio-text-faint); }
    .contact__place span + span::before { content: '·'; margin-inline-end: var(--folio-space-2); color: var(--folio-text-faint); }
  `
})
export class ContactPage {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  /** The owner's Contact section if there is one - its title - or a stand-in for the page. */
  readonly section = computed<PortfolioSection>(() =>
    this.site.sections().find(s => s.kind === 'Contact') ?? { kind: 'Contact', key: 'contact', order: 0, isVisible: true }
  );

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

  /**
   * "UTC+4", from the site's time zone when the public settings carry one. Computed for the
   * moment the page is drawn, so summer time is right on the day it is read.
   */
  readonly zone = computed(() => {
    const tz = (this.site.settings() as (PublicSite & { timeZone?: string | null }) | null)?.timeZone;
    if (!tz) return null;
    try {
      const part = new Intl.DateTimeFormat('en', { timeZone: tz, timeZoneName: 'shortOffset' })
        .formatToParts(new Date()).find(x => x.type === 'timeZoneName')?.value ?? '';
      return part.replace(/^GMT/, 'UTC') || null;
    } catch {
      return null;
    }
  });

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(null, { title: `Contact – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}
