import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Hero } from '../sections/hero';
import { PlatformSection } from '../sections/platform-section';
import { SectionHost } from '../sections/section-host';
import { PageState } from './page-state';

/**
 * Home - FRONTEND-DESIGN §8. The hero, then the owner's sections as teasers, in the owner's
 * order, then the page's own case study: the platform it runs on. Each teaser opens its subject
 * and hands on to its page; nothing here is the whole of anything. Every section the owner made
 * is drawn - a hidden one stays hidden - and where the owner has history, certificates, awards or
 * languages but never made a section for them, the host draws one in its usual place, because a
 * profile with three jobs and no "Experience" on Home read as a profile with none.
 */
@Component({
  selector: 'folio-home',
  imports: [Hero, SectionHost, PlatformSection, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <folio-hero [portfolio]="p" />
      <folio-section-host [portfolio]="p" density="teaser" />
      <folio-platform-section />
    } @else {
      <folio-page-state [problem]="site.problem()" loading="Loading the portfolio…" shape="home" />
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
