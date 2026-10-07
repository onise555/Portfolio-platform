import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { SectionKind } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { SectionHost } from '../sections/section-host';
import { PageState } from './page-state';

/**
 * About - FRONTEND-DESIGN §15. The whole person, in full: the bio, the history, the
 * certificates, the awards, the languages, every skill, every reference. The one page allowed to
 * be long, because whoever came here wants all of it.
 *
 * The page title and the CV button; then the opening - the portrait in its mat beside "Who I am"
 * and the availability line (the About section in full); then, on a wide screen, an index of the
 * sections that stays under the header ("Experience · Education · …"), and the sections in the
 * owner's order. "Print CV" goes to the same history reordered by the lens and set to print.
 */
@Component({
  selector: 'folio-about',
  imports: [SectionHost, PageState, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.portfolio(); as p) {
      <header class="about__head">
        <h1 class="about__title">About</h1>
        <a class="folio-button about__cv" routerLink="/cv" [queryParams]="site.carried()"><folio-icon name="print" />Print CV</a>
      </header>
      <folio-section-host [portfolio]="p" density="full" [only]="opening" />
      <folio-section-host [portfolio]="p" density="full" [only]="kinds" [index]="true" />
    } @else {
      <folio-page-state [problem]="site.problem()" loading="Loading the profile…" shape="profile" />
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
    .about__head {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: var(--folio-space-3) var(--folio-space-4);
      padding-block: var(--folio-space-5) var(--folio-space-3);
    }
    .about__title {
      margin: 0;
      font-size: var(--folio-step-4);
      line-height: 1.1;
      letter-spacing: -0.02em;
      color: var(--folio-text-title);
    }
    .about__cv { flex-shrink: 0; }
  `
})
export class About {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  /** The opening: the person, then the rest under the index. */
  readonly opening: readonly SectionKind[] = ['About'];
  /** The person, not the work: the Work section is Home's and the index's. */
  readonly kinds: readonly SectionKind[] = [
    'Experience', 'Education', 'Certificates', 'Awards', 'Languages', 'Skills', 'Testimonials', 'Contact'
  ];

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (!p) return;
      this.seo.write(null, { title: `About – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}
