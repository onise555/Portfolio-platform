import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon, brandKeyOf } from 'design';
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
  imports: [RouterLink, Icon, Media, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ol class="rows rows--grid spec-items">
        @for (e of shown(); track $index) {
          <li class="row row--logo">
            @if (logo(e); as mark) {
              <span class="row__logo" aria-hidden="true"><folio-media [ref]="mark" sizes="40px" crop="1 / 1" /></span>
            } @else {
              <folio-brand class="row__logo" [icon]="brandKeyOf(e.institution)" [name]="e.institution" />
            }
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

  /** The school's name as a brand key: its mark when the set has one, its letter when not. */
  brandKeyOf = brandKeyOf;

  disciplines(e: EducationEntry): string[] {
    return this.site.disciplineNames(e.disciplineIds);
  }
}
