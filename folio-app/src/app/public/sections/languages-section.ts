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
      <ul class="languages spec-items">
        @for (l of ordered(); track l.name) {
          <li class="languages__item">
            <span class="row__logo languages__code" aria-hidden="true">{{ code(l.name) }}</span>
            <span class="languages__text">
              <span class="languages__name">{{ l.name }}</span>
              <span class="languages__level">{{ level(l) }}</span>
            </span>
          </li>
        } @empty {
          <li class="section__empty">No languages listed yet.</li>
        }
      </ul>
    </div>
  `,
  styles: `
    /* One tile per language: the ISO code on the mark, the name and the level beside it -
       a flag would say a country, and a language is not a country. */
    .languages { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); padding: 0; margin: 0; list-style: none; }
    .languages__item {
      display: inline-flex;
      align-items: center;
      gap: var(--folio-space-3);
      padding: var(--folio-space-2) var(--folio-space-3) var(--folio-space-2) var(--folio-space-2);
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
    }
    .languages__code { inline-size: 40px; block-size: 40px; font-size: var(--folio-step--1); letter-spacing: 0.04em; }
    .languages__text { display: grid; line-height: 1.2; }
    .languages__name { font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-0); }
    .languages__level { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
  `
})
export class LanguagesSection {
  readonly section = input.required<PortfolioSection>();
  readonly languages = input.required<readonly Language[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Languages;

  /** The ISO 639-1 code for the names an owner is likely to write; else the first two letters. */
  code(name: string): string {
    const known: Record<string, string> = {
      georgian: 'KA', english: 'EN', russian: 'RU', german: 'DE', french: 'FR', spanish: 'ES', italian: 'IT',
      turkish: 'TR', ukrainian: 'UK', armenian: 'HY', azerbaijani: 'AZ', chinese: 'ZH', japanese: 'JA',
      portuguese: 'PT', polish: 'PL', dutch: 'NL', arabic: 'AR', hebrew: 'HE', korean: 'KO', greek: 'EL'
    };
    return known[name.trim().toLowerCase()] ?? name.trim().slice(0, 2).toUpperCase();
  }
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
