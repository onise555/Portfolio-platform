import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { SectionKind } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { SectionHost } from '../sections/section-host';
import { PageState } from './page-state';

/**
 * About - FRONTEND-DESIGN §15. The whole person, in the owner's section order and in full:
 * the bio, the history, the certificates, the awards, the languages, every skill, every
 * testimonial. The one page allowed to be long, because whoever came here wants all of it.
 * "Print CV" goes to the same history reordered by the lens and formatted to print.
 */
@Component({
  selector: 'folio-about',
  imports: [SectionHost, PageState, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <header class="about__head">
        <h1 class="about__title">About</h1>
        <a class="folio-button about__print" routerLink="/cv" queryParamsHandling="preserve"><folio-icon name="download" />Print CV</a>
      </header>
      <folio-section-host [portfolio]="p" density="full" [only]="kinds" />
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
      counter-reset: folio-section;
    }
    .about__head {
      display: flex;
      align-items: baseline;
      justify-content: space-between;
      gap: var(--folio-space-4);
      padding-block: var(--folio-space-5) var(--folio-space-4);
    }
    .about__title { font-size: var(--folio-step-4); }
    /* The way a recruiter takes the page with them: a button, beside the title, not a whisper
       at the far edge. The same quiet button the hero draws. */
    .about__print { flex-shrink: 0; }
  `
})
export class About {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  /** The person, not the work: the Work section is Home's and the index's. */
  readonly kinds: readonly SectionKind[] = [
    'About', 'Experience', 'Education', 'Certificates', 'Awards', 'Languages', 'Skills', 'Testimonials', 'Contact'
  ];

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(null, { title: `About – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}
