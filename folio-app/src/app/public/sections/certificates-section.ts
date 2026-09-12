import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CertificateEntry, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Icon } from 'design';
import { Media } from '../media/media';
import { SECTION_TITLES } from './labels';

/**
 * `SectionKind.Certificates`. Title, issuer, the date, the credential link, the image as a
 * thumbnail from the portfolio's resolved media, and the disciplines as labels. Quiet: a
 * list, not a wall of badges.
 */
@Component({
  selector: 'folio-certificates-section',
  imports: [RouterLink, Media, DatePipe, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      {{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ul class="rows">
        @for (c of shown(); track $index) {
          <li class="row certificate">
            @if (!teaser() && image(c); as img) {
              <folio-media class="certificate__image" [ref]="img" sizes="120px" />
            }
            <div class="certificate__text">
              <p class="meta">
                <span><time [attr.datetime]="c.issuedOn">{{ c.issuedOn | date: 'MMM yyyy' }}</time></span>
                <span>{{ c.issuer }}</span>
                @for (d of disciplines(c); track d) {
                  <span>{{ d }}</span>
                }
              </p>
              <p class="row__title">
                <folio-icon name="certificate" class="row__icon" />
                @if (c.credentialUrl) {
                  <a [href]="c.credentialUrl" rel="noopener">{{ c.title }} <folio-icon name="link" class="row__external" /></a>
                } @else {
                  {{ c.title }}
                }
              </p>
            </div>
          </li>
        } @empty {
          <li class="section__empty">No certificates yet.</li>
        }
      </ul>
      @if (teaser() && ordered().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}" queryParamsHandling="preserve">
          All {{ ordered().length }} certificates <folio-icon name="arrow" />
        </a>
      }
    </div>
  `,
  styles: `
    .certificate { grid-template-columns: auto minmax(0, 1fr); gap: var(--folio-space-3); align-items: start; }
    .certificate__image { inline-size: 120px; border-radius: var(--folio-radius-1); border: 1px solid var(--folio-border); }
    .certificate__text { display: grid; gap: var(--folio-space-1); }
    :host(.section--teaser) .certificate { grid-template-columns: minmax(0, 1fr); }
  `
})
export class CertificatesSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly CertificateEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Certificates;
  readonly teaser = computed(() => this.density() === 'teaser');

  readonly ordered = computed(() =>
    this.entries().filter(c => this.site.shows(c.disciplineIds)).sort((a, b) => (b.issuedOn ?? '').localeCompare(a.issuedOn ?? ''))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 2) : this.ordered()));

  image(c: CertificateEntry) {
    return c.imageId ? this.site.media().get(c.imageId) ?? null : null;
  }

  disciplines(c: CertificateEntry): string[] {
    return this.site.disciplineNames(c.disciplineIds);
  }
}
