import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon, brandKeyOf } from 'design';
import { Media } from '../media/media';
import { ExperienceEntry, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SECTION_TITLES, employmentOf, label, period } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Experience` - the timeline, as rows on one list. Every field of `ExperienceDto`:
 * the role as the row's title, the company (with its link) and the type and disciplines as its
 * facts, the years on the right, the summary and the highlights under it. The company's mark
 * from the owner's library when there is one, else its brand, else its letter.
 * On Home, the current role in one line; on About and the CV, all of it.
 */
@Component({
  selector: 'folio-experience-section',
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
              <folio-brand class="row__logo" [icon]="brandKeyOf(e.company)" [name]="e.company" />
            }
            <h3 class="row__title">{{ e.role }}</h3>
            <p class="row__meta">
              <span>
                @if (e.companyUrl) {
                  <a [href]="e.companyUrl" rel="noopener" target="_blank">{{ e.company }}<folio-icon class="row__external" name="external" /></a>
                } @else {
                  {{ e.company }}
                }
              </span>
              @if (type(e); as t) { <span>{{ t }}</span> }
              @if (e.location) { <span>{{ e.location }}</span> }
              @for (d of disciplines(e); track d) { <span>{{ d }}</span> }
            </p>
            @if (years(e); as y) { <p class="row__date">{{ y }}</p> }
            @if (!teaser() && (e.summary || e.highlights.length)) {
              <div class="row__body">
                @if (e.summary) { <p class="row__text">{{ e.summary }}</p> }
                @if (e.highlights.length > 0) {
                  <ul class="row__list">
                    @for (h of e.highlights; track $index) { <li>{{ h }}</li> }
                  </ul>
                }
                @if (tools(e); as ts) { @if (ts.length) {
                  <p class="row__tags" [attr.aria-label]="'Tools' | t">@for (t of ts; track t) { <span class="folio-tag">{{ t }}</span> }</p>
                } }
              </div>
            }
          </li>
        }
      </ol>
      @if (teaser() && ordered().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}" queryParamsHandling="preserve">
          {{ '{n} earlier' | t: { n: ordered().length - shown().length } }} <folio-icon name="arrow" />
        </a>
      }
    </div>
  `
})
export class ExperienceSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly ExperienceEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Experience;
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

  type(e: ExperienceEntry): string | null {
    return employmentOf(e.type, e.company);
  }

  /** The company's mark from the owner's library - `logoId` - when there is one. */
  logo(e: ExperienceEntry) {
    return e.logoId ? this.site.media().get(e.logoId) ?? null : null;
  }

  /** The company's name as a brand key: its mark when the set has one, its letter when not. */
  brandKeyOf = brandKeyOf;

  disciplines(e: ExperienceEntry): string[] {
    return this.site.disciplineNames(e.disciplineIds);
  }

  /** The job's tools by name, in the owner's order; an id the vocabulary no longer has is left out. */
  tools(e: ExperienceEntry): string[] {
    const all = this.site.vocabulary()?.technologies ?? [];
    return (e.technologyIds ?? []).map(id => all.find(t => t.id === id)?.name).filter((n): n is string => !!n);
  }
}
