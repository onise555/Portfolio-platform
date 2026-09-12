import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioSection, PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { SECTION_TITLES, paragraphs } from './labels';

/**
 * `SectionKind.About`. On Home, the first paragraph and a link; on About, the whole bio at the
 * measure with the avatar and the location in the rail. Two densities, one component.
 */
@Component({
  selector: 'folio-about-section',
  imports: [RouterLink, Media, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <div class="about__rail">
      <h2 class="section__heading" [id]="'section-' + section().key">
        {{ section().title ?? title }}
      </h2>
      @if (!teaser()) {
        @if (avatar(); as a) {
          <folio-media class="about__avatar" [ref]="a" sizes="160px" crop="1 / 1" />
        }
        @if (portfolio().location) {
          <p class="about__location">{{ portfolio().location }}</p>
        }
      }
    </div>

    <div class="section__body">
      @for (p of shown(); track $index) {
        <p class="about__paragraph">{{ p }}</p>
      } @empty {
        <p class="section__empty">Nothing written yet.</p>
      }
      @if (teaser() && all().length > 0) {
        <a class="section__more" routerLink="/about" queryParamsHandling="preserve">More about me <folio-icon name="arrow" /></a>
      }
    </div>
  `,
  styles: `
    .about__rail { display: grid; gap: var(--folio-space-3); align-content: start; }
    .about__avatar { inline-size: 160px; border-radius: var(--folio-radius-2); }
    .about__location { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .about__paragraph { font-size: var(--folio-step-1); line-height: 1.5; margin: 0 0 var(--folio-space-4); max-inline-size: var(--folio-measure); }
    :host(.section--teaser) .about__paragraph { font-size: var(--folio-step-0); line-height: 1.65; }
  `
})
export class AboutSection {
  private readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly portfolio = input.required<PublicPortfolio>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.About;
  readonly teaser = computed(() => this.density() === 'teaser');
  readonly all = computed(() => paragraphs(this.portfolio().bio));
  readonly shown = computed(() => (this.teaser() ? this.all().slice(0, 1) : this.all()));

  readonly avatar = computed(() => {
    const id = this.portfolio().avatarId;
    return id ? this.site.media().get(id) ?? null : null;
  });
}
