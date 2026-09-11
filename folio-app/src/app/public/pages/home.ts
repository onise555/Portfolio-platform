import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { Hero } from '../sections/hero';
import { SectionHost } from '../sections/section-host';
import { LensSwitch } from '../shell/lens-switch';
import { PageState } from './page-state';

/**
 * Home - FRONTEND-DESIGN §8. The hero, then every visible section as its teaser, in the
 * owner's order. About a screen and a half: each section opens its subject and hands on to
 * its page. Nothing here is the whole of anything.
 */
@Component({
  selector: 'folio-home',
  imports: [Hero, SectionHost, LensSwitch, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <folio-hero [portfolio]="p" />
      <folio-lens-switch class="home__lens" />
      <folio-section-host [portfolio]="p" density="teaser" />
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
    }
    /* The lens lives in the header on wide screens; here it sits under the hero on narrow ones. */
    .home__lens { display: block; margin-block-end: var(--folio-space-4); }
    @media (min-width: 1024px) { .home__lens { display: none; } }
  `
})
export class Home {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(p.seo, { title: p.fullName, description: p.headline }, this.site.media());
      this.seo.language(p.defaultLocale);
    });
  }
}
