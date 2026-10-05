import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioAward, PortfolioSection } from '../../core/api/models';
import { SECTION_TITLES, SECTION_ICONS } from './labels';

/**
 * `SectionKind.Awards` - what the kind was added for: somewhere to gather the awards the work
 * items carry. Read from `/awards`, newest first, each line saying which work it was for.
 */
@Component({
  selector: 'folio-awards-section',
  imports: [RouterLink, DatePipe, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ul class="rows rows--grid spec-items">
        @for (a of shown(); track $index) {
          <li class="row row--logo">
            <span class="row__logo row__logo--award" aria-hidden="true"><folio-icon name="award" /></span>
            <p class="meta">
              <span><time [attr.datetime]="a.receivedOn">{{ a.receivedOn | date: 'MMM yyyy' }}</time></span>
              <span>{{ a.issuer }}</span>
            </p>
            <p class="row__title">
              @if (a.url) {
                <a [href]="a.url" rel="noopener">{{ a.title }}</a>
              } @else {
                {{ a.title }}
              }
              <span class="awards__for">for <a [routerLink]="['/work', a.workSlug]">{{ a.workTitle }}</a></span>
            </p>
            @if (!teaser() && a.note) {
              <p class="row__note">{{ a.note }}</p>
            }
          </li>
        } @empty {
          <li class="section__empty">No awards yet.</li>
        }
      </ul>
      @if (teaser() && awards().length > shown().length) {
        <a class="section__more" routerLink="/about" queryParamsHandling="preserve" fragment="section-{{ section().key }}">All awards <folio-icon name="arrow" /></a>
      }
    </div>
  `,
  styles: `
    .awards__for { color: var(--folio-text-muted); font-size: var(--folio-step-0); }
  `
})
export class AwardsSection {
  readonly section = input.required<PortfolioSection>();
  readonly awards = input.required<readonly PortfolioAward[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Awards;
  readonly icon = SECTION_ICONS.Awards;
  readonly teaser = computed(() => this.density() === 'teaser');
  readonly shown = computed(() => (this.teaser() ? this.awards().slice(0, 2) : this.awards()));
}
