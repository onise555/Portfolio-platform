import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { Media } from '../media/media';
import { EducationEntry, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SECTION_TITLES, period, SECTION_ICONS } from './labels';

/**
 * `SectionKind.Education`. Institution, program, the years, the description, the disciplines
 * as labels. On Home, the latest in one line; on About, all of it.
 */
@Component({
  selector: 'folio-education-section',
  imports: [RouterLink, Icon, Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ol class="rows">
        @for (e of shown(); track $index) {
          <li class="row row--logo">
            <span class="row__logo" aria-hidden="true">
              @if (logo(e); as mark) {
                <folio-media [ref]="mark" sizes="44px" crop="1 / 1" />
              } @else {
                {{ initial(e.institution) }}
              }
            </span>
            <p class="meta">
              <span>{{ years(e) }}</span>
              @for (d of disciplines(e); track d) {
                <span>{{ d }}</span>
              }
            </p>
            <p class="row__title">{{ e.program }} <span class="education__at">· {{ e.institution }}</span></p>
            @if (!teaser() && e.description) {
              <p class="row__text">{{ e.description }}</p>
            }
          </li>
        } @empty {
          <li class="section__empty">No education listed yet.</li>
        }
      </ol>
      @if (teaser() && ordered().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}" queryParamsHandling="preserve">All education <folio-icon name="arrow" /></a>
      }
    </div>
  `,
  styles: `
    .education__at { color: var(--folio-text-muted); }
  `
})
export class EducationSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly EducationEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Education;
  readonly icon = SECTION_ICONS.Education;
  readonly teaser = computed(() => this.density() === 'teaser');

  readonly ordered = computed(() =>
    this.entries().filter(e => this.site.shows(e.disciplineIds)).sort((a, b) => (b.start ?? '').localeCompare(a.start ?? ''))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 1) : this.ordered()));

  years(e: EducationEntry): string {
    return period(e.start, e.end);
  }

  /** The school's mark from the owner's library - `logoId` - when there is one. */
  logo(e: EducationEntry) {
    return e.logoId ? this.site.media().get(e.logoId) ?? null : null;
  }

  /** The mark on the tile when there is no logo: the school's first letter. */
  initial(name: string): string {
    return (name.trim()[0] ?? '').toUpperCase();
  }

  disciplines(e: EducationEntry): string[] {
    return this.site.disciplineNames(e.disciplineIds);
  }
}
