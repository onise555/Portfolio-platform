import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { SectionKind } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Hero } from '../sections/hero';
import { PlatformSection } from '../sections/platform-section';
import { SectionHost } from '../sections/section-host';
import { PageState } from './page-state';

/**
 * Home - FRONTEND-DESIGN §8. The hero, then five sections as teasers, in the owner's order,
 * then the page's own case study: the platform it runs on. About a screen and a half: each
 * opens its subject and hands on to its page. Nothing here is the whole of anything.
 */
@Component({
  selector: 'folio-home',
  imports: [Hero, SectionHost, PlatformSection, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <folio-hero [portfolio]="p" />
      <folio-section-host [portfolio]="p" density="teaser" [only]="kinds" />
      <folio-platform-section />
    } @else {
      <folio-page-state [problem]="site.problem()" loading="Loading the portfolio…" />
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: var(--folio-page);
      margin-inline: auto;
      padding-inline: var(--folio-space-4);
      /* The sections count themselves from here - 01 Work, 02 About … - the platform last. */
      counter-reset: folio-section;
    }
  `
})
export class Home {
  readonly site = inject(SiteStore);

  /**
   * What Home opens, in the owner's order: the work, a paragraph, the core skills, one quote,
   * how to write. Experience, education, certificates, awards and languages are the whole
   * person, and the whole person is About - ten teasers made Home a list, not a hub.
   */
  readonly kinds: readonly SectionKind[] = ['Work', 'About', 'Skills', 'Testimonials', 'Contact'];
  private readonly seo = inject(SeoWriter);

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      // <html lang> is the shell's: it writes the language the profile was served in on every page.
      this.seo.write(p.seo, { title: p.fullName, description: p.headline, home: true }, this.site.media());
    });
  }
}
