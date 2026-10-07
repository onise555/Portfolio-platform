import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { SectionKind } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { HERO_SHOWS_LEAD, Hero, forEngineers } from '../sections/hero';
import { PlatformSection } from '../sections/platform-section';
import { SectionHost } from '../sections/section-host';
import { WorkRows } from '../sections/work-rows';
import { PageState } from './page-state';

/**
 * Home - FRONTEND-DESIGN §8, with the rhythm the owner set on 2026-10-08: a dark band for the
 * hero (the thesis and the lead piece), then the work as an editorial index at the container's
 * full width on paper, a full-bleed still of the second piece on a dark band (drawn by the work
 * section, so it travels with it), then the owner's other sections as teasers, in the owner's
 * order. Two bands of night and the paper between them: the page is not one dark slab.
 *
 * The bands are `.folio-band-dark` / `[data-band="dark"]`, which re-declare the dark tokens on
 * the element; everything inside reads the same tokens it always does.
 */
@Component({
  selector: 'folio-home',
  imports: [Hero, SectionHost, PlatformSection, PageState, WorkRows],
  providers: [{ provide: HERO_SHOWS_LEAD, useValue: true }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <div class="home__band folio-band-dark" data-band="dark">
        <folio-hero class="folio-container" [portfolio]="p" />
      </div>
      <div class="folio-container">
        <folio-section-host [portfolio]="p" density="teaser" [only]="kinds()" />
        <!-- How the site is built: for the reader who builds things. Everyone else has the
             footer's link to /architecture. -->
        @if (engineer()) {
          <folio-platform-section />
        }
      </div>
    } @else if (site.problem()) {
      <div class="folio-container">
        <folio-page-state [problem]="site.problem()" shape="home" />
      </div>
    } @else {
      <!-- Home's own outline while the portfolio is on its way: the hero's boxes on its band,
           then the index's rows - the same sizes, so nothing moves when the words arrive. -->
      <p class="folio-visually-hidden" role="status">Loading the portfolio</p>
      <div class="home__band folio-band-dark" data-band="dark">
        <folio-hero class="folio-container" [portfolio]="null" />
      </div>
      <div class="folio-container home__outline" aria-hidden="true">
        <span class="folio-skeleton home__heading-sk"></span>
        <folio-work-rows [skeleton]="4" [lead]="true" />
      </div>
    }
  `,
  styles: `
    /* The full width of the screen: the bands run edge to edge, the content keeps its column.
       The work section's full-bleed still measures the screen from here (cqi, --folio-bleed),
       which is why Home is a size container; clip keeps any bleed from making a sideways scroll. */
    :host {
      display: block;
      container-type: inline-size;
      overflow-x: clip;
      --folio-bleed: 1;
    }

    /* The first section after the band starts on the band's edge; it needs no rule of its own. */
    :host ::ng-deep folio-section-host > :first-child { border-block-start-color: transparent; }

    .home__outline { display: grid; gap: 24px; padding-block: calc(var(--folio-section) / 2); }
    @media (min-width: 960px) { .home__outline { gap: 32px; } }
    .home__heading-sk { block-size: calc(var(--folio-step-2) * 1.2); inline-size: 10rem; }
  `
})
export class Home {
  readonly site = inject(SiteStore);

  private readonly seo = inject(SeoWriter);

  readonly engineer = computed(() => forEngineers(this.site));

  /**
   * A Home rule: the footer is the contact on Home. When it carries the email as its call to
   * action, a Contact section here would say the same thing twice, one screen apart - so Home
   * skips that kind. The owner can still place Contact on any other page, and on Home it returns
   * by itself the day the footer has no email to offer. Every other kind the owner made stays,
   * in the owner's order. (An empty list means every kind to the host, so a page whose only
   * section is Contact asks for one it does not have.)
   */
  readonly kinds = computed<readonly SectionKind[]>(() => {
    if (!this.site.portfolio()?.contact?.email) return [];
    const made = [...new Set(this.site.sections().map(s => s.kind as SectionKind))].filter(k => k !== 'Contact');
    return made.length ? made : ['Work'];
  });

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      // <html lang> is the shell's: it writes the language the profile was served in on every page.
      this.seo.write(p.seo, { title: p.fullName, description: p.headline, home: true }, this.site.media());
    });
  }
}
