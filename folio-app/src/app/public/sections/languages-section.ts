import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Language, PortfolioSection } from '../../core/api/models';
import { PROFICIENCY, SECTION_TITLES, label } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Languages`. One compact line: "Georgian Native · English Professional", the name
 * in ink and the level in words beside it - no flag (a language is not a country) and no bar.
 * The same at both densities; there is nothing to abbreviate.
 */
@Component({
  selector: 'folio-languages-section',
  imports: [TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'density() === "teaser"' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
    </header>

    <div class="section__body">
      <ul class="languages spec-items">
        @for (l of ordered(); track l.name) {
          <li class="language">
            <span class="language__name">{{ l.name }}</span>
            <span class="language__level">{{ level(l) }}</span>
          </li>
        }
      </ul>
    </div>
  `,
  styles: `
    .languages {
      display: flex;
      flex-wrap: wrap;
      gap: var(--folio-space-3) var(--folio-space-5);
      margin: 0;
      padding: var(--folio-space-3) 0;
      list-style: none;
      border-block: 1px solid var(--folio-border);
    }
    .language { display: inline-flex; align-items: baseline; gap: var(--folio-space-2); }
    .language__name { font-family: var(--folio-font-display); font-weight: 600; color: var(--folio-text-title); }
    .language__level { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
  `
})
export class LanguagesSection {
  readonly section = input.required<PortfolioSection>();
  readonly languages = input.required<readonly Language[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Languages;

  private static readonly rank = ['Native', 'Fluent', 'Professional', 'Conversational', 'Basic'];

  readonly ordered = computed(() =>
    [...this.languages()].sort(
      (a, b) => LanguagesSection.rank.indexOf(a.proficiency) - LanguagesSection.rank.indexOf(b.proficiency)
    )
  );

  level(l: Language): string {
    return label(PROFICIENCY, l.proficiency);
  }
}
