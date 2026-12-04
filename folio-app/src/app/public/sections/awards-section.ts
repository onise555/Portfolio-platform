import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioAward, PortfolioSection } from '../../core/api/models';
import { SECTION_TITLES } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Awards` - somewhere to gather the awards the work items carry. Read from
 * `/awards`, newest first, as rows on one list: the horizon dot - the one warm light the palette
 * keeps for what is alive - beside the title, the issuer and the piece it was for as its facts,
 * the date on the right, the note under it.
 */
@Component({
  selector: 'folio-awards-section',
  imports: [RouterLink, DatePipe, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
    </header>

    <div class="section__body">
      <ul class="rows spec-items">
        @for (a of shown(); track $index) {
          <li class="row row--award">
            <span class="award__dot" aria-hidden="true"></span>
            <h3 class="row__title">
              @if (a.url) {
                <a [href]="a.url" rel="noopener" target="_blank">{{ a.title }}<folio-icon class="row__external" name="external" /></a>
              } @else {
                {{ a.title }}
              }
            </h3>
            <p class="row__meta">
              @if (a.issuer) { <span>{{ a.issuer }}</span> }
              @if (a.workSlug) { <span>{{ 'for' | t }} <a [routerLink]="['/work', a.workSlug]" queryParamsHandling="preserve">{{ a.workTitle }}</a></span> }
            </p>
            <p class="row__date"><time [attr.datetime]="a.receivedOn">{{ a.receivedOn | date: 'MMM yyyy' }}</time></p>
            @if (!teaser() && a.note) {
              <div class="row__body"><p class="row__note">{{ a.note }}</p></div>
            }
          </li>
        }
      </ul>
      @if (teaser() && awards().length > shown().length) {
        <a class="section__more" routerLink="/about" queryParamsHandling="preserve" fragment="section-{{ section().key }}">{{ 'All awards' | t }} <folio-icon name="arrow" /></a>
      }
    </div>
  `,
  styles: `
    /* No tile: an award has no issuer's mark worth a square. The dot sits on the title's line. */
    .row.row--award { grid-template-columns: 12px minmax(0, 1fr) auto; }
    @media (max-width: 599px) { .row.row--award { grid-template-columns: 12px minmax(0, 1fr); } }
    .award__dot {
      grid-area: logo;
      align-self: start;
      margin-block-start: 0.5em;
      inline-size: 8px;
      block-size: 8px;
      border-radius: 50%;
      background: var(--folio-horizon-glow);
    }
  `
})
export class AwardsSection {
  readonly section = input.required<PortfolioSection>();
  readonly awards = input.required<readonly PortfolioAward[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Awards;
  readonly teaser = computed(() => this.density() === 'teaser');
  readonly shown = computed(() => (this.teaser() ? this.awards().slice(0, 2) : this.awards()));
}
