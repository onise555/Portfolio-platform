import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Language, PortfolioSection } from '../../core/api/models';
import { PROFICIENCY, SECTION_TITLES, label, SECTION_ICONS } from './labels';
import { Icon } from 'design';

/**
 * `SectionKind.Languages`. One line: "Georgian — Native · English — Professional". The same
 * at both densities; there is nothing to abbreviate.
 */
@Component({
  selector: 'folio-languages-section',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'density() === "teaser"' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ul class="languages">
        @for (l of ordered(); track l.name) {
          <li><span class="languages__name">{{ l.name }}</span> <span class="languages__level">{{ level(l) }}</span></li>
        } @empty {
          <li class="section__empty">No languages listed yet.</li>
        }
      </ul>
    </div>
  `,
  styles: `
    .languages { display: flex; flex-wrap: wrap; gap: var(--folio-space-2) var(--folio-space-5); padding: 0; margin: 0; list-style: none; font-size: var(--folio-step-1); }
    .languages li { display: inline-flex; align-items: baseline; gap: 0.45em; }
    .languages__name { font-family: var(--folio-font-display); }
    .languages__level { color: var(--folio-text-muted); font-size: var(--folio-step-0); }
  `
})
export class LanguagesSection {
  readonly section = input.required<PortfolioSection>();
  readonly languages = input.required<readonly Language[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Languages;
  readonly icon = SECTION_ICONS.Languages;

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
