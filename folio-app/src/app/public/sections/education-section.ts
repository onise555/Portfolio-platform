import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon, brandKeyOf } from 'design';
import { Media } from '../media/media';
import { EducationEntry, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SECTION_TITLES, period } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Education`, as rows on one list: the program as the title, the institution and
 * the disciplines as the facts, the years on the right, the description under it. On Home, the
 * latest in one line; on About, all of it.
 */
@Component({
  selector: 'folio-education-section',
  imports: [RouterLink, Icon, Media, Brand, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
    </header>

    <div class="section__body">
      <ol class="rows spec-items">
        @for (e of shown(); track $index) {
          <li class="row">
            @if (logo(e); as mark) {
              <span class="row__logo" aria-hidden="true"><folio-media [ref]="mark" sizes="44px" crop="1 / 1" /></span>
            } @else {
              <folio-brand class="row__logo" [icon]="brandKeyOf(e.institution)" [name]="e.institution" />
            }
            <h3 class="row__title">{{ e.program }}</h3>
            <p class="row__meta">
              <span>{{ e.institution }}</span>
              @for (d of disciplines(e); track d) { <span>{{ d }}</span> }
            </p>
            @if (years(e); as y) { <p class="row__date">{{ y }}</p> }
            @if (!teaser() && e.description) {
              <div class="row__body"><p class="row__text">{{ e.description }}</p></div>
            }
          </li>
        }
      </ol>
      @if (teaser() && ordered().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}" queryParamsHandling="preserve">{{ 'All education' | t }} <folio-icon name="arrow" /></a>
      }
    </div>
  `
})
export class EducationSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly EducationEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Education;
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
