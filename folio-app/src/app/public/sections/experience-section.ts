import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { Media } from '../media/media';
import { ExperienceEntry, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { EMPLOYMENT, SECTION_TITLES, label, period, SECTION_ICONS } from './labels';

/**
 * `SectionKind.Experience` - the timeline. Every field of `ExperienceDto`: role, company with
 * its link, the years, the type, the summary, the highlights, and the disciplines as labels.
 * On Home, the current role in one line; on About and the CV, all of it.
 */
@Component({
  selector: 'folio-experience-section',
  imports: [RouterLink, Icon, Media],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ol class="rows timeline">
        @for (e of shown(); track $index) {
          <li class="row row--logo">
            <span class="row__logo" aria-hidden="true">
              @if (logo(e); as mark) {
                <folio-media [ref]="mark" sizes="44px" crop="1 / 1" />
              } @else {
                {{ initial(e.company) }}
              }
            </span>
            <p class="meta">
              <span>{{ years(e) }}</span>
              <span>{{ type(e) }}</span>
              @for (d of disciplines(e); track d) {
                <span>{{ d }}</span>
              }
            </p>
            <p class="row__title">
              {{ e.role }}
              <span class="timeline__at">at
                @if (e.companyUrl) {
                  <a [href]="e.companyUrl" rel="noopener">{{ e.company }}</a>
                } @else {
                  {{ e.company }}
                }
              </span>
            </p>
            @if (!teaser()) {
              @if (e.summary) {
                <p class="row__text">{{ e.summary }}</p>
              }
              @if (e.highlights && e.highlights.length > 0) {
                <ul class="timeline__highlights">
                  @for (h of e.highlights; track $index) {
                    <li>{{ h }}</li>
                  }
                </ul>
              }
            }
          </li>
        } @empty {
          <li class="section__empty">No experience listed yet.</li>
        }
      </ol>
      @if (teaser() && ordered().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}" queryParamsHandling="preserve">
          {{ ordered().length - shown().length }} earlier <folio-icon name="arrow" />
        </a>
      }
    </div>
  `,
  styles: `
    .timeline { border-inline-start: 1px solid var(--folio-border); padding-inline-start: var(--folio-space-4); }
    .timeline .row { position: relative; }
    .timeline .row::before {
      content: '';
      position: absolute;
      inset-inline-start: calc(-1 * var(--folio-space-4) - 4px);
      inset-block-start: 0.55em;
      inline-size: 7px;
      block-size: 7px;
      border-radius: 50%;
      background: var(--folio-accent);
    }
    .timeline__at { color: var(--folio-text-muted); }
    .timeline__highlights { margin: var(--folio-space-1) 0 0; padding-inline-start: 1.2em; color: var(--folio-text-muted); }
  `
})
export class ExperienceSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly ExperienceEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Experience;
  readonly icon = SECTION_ICONS.Experience;
  readonly teaser = computed(() => this.density() === 'teaser');

  /** Newest first, always; an open-ended role before a closed one that started later. */
  readonly ordered = computed(() =>
    this.entries().filter(e => this.site.shows(e.disciplineIds)).sort((a, b) => {
      if (!a.end !== !b.end) return a.end ? 1 : -1;
      return (b.start ?? '').localeCompare(a.start ?? '');
    })
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 1) : this.ordered()));

  years(e: ExperienceEntry): string {
    return period(e.start, e.end);
  }

  type(e: ExperienceEntry): string {
    return label(EMPLOYMENT, e.type);
  }

  /** The company's mark from the owner's library - `logoId` - when there is one. */
  logo(e: ExperienceEntry) {
    return e.logoId ? this.site.media().get(e.logoId) ?? null : null;
  }

  /** The mark on the tile when there is no logo: the company's first letter. */
  initial(name: string): string {
    return (name.trim()[0] ?? '').toUpperCase();
  }

  disciplines(e: ExperienceEntry): string[] {
    return this.site.disciplineNames(e.disciplineIds);
  }
}
