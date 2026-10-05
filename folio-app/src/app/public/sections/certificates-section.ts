import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CertificateEntry, PortfolioSection } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Brand, Icon, brandKeyOf } from 'design';
import { Media } from '../media/media';
import { SECTION_TITLES, SECTION_ICONS } from './labels';

/**
 * `SectionKind.Certificates`. Title, issuer, the date, the credential link, the certificate's
 * image on the tile at the left - the issuer's initial when there is none - and the
 * disciplines as labels. Quiet: a list, not a wall of badges.
 */
@Component({
  selector: 'folio-certificates-section',
  imports: [RouterLink, Media, DatePipe, Icon, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ul class="rows rows--grid spec-items">
        @for (c of shown(); track $index) {
          <li class="row row--logo">
            @if (image(c); as img) {
              <span class="row__logo" aria-hidden="true"><folio-media [ref]="img" sizes="40px" crop="1 / 1" /></span>
            } @else {
              <folio-brand class="row__logo" [icon]="brandKeyOf(c.issuer)" [name]="c.issuer" />
            }
            <p class="meta">
              <span><time [attr.datetime]="c.issuedOn">{{ c.issuedOn | date: 'MMM yyyy' }}</time></span>
              <span>{{ c.issuer }}</span>
              @for (d of disciplines(c); track d) {
                <span>{{ d }}</span>
              }
            </p>
            <p class="row__title">
              @if (c.credentialUrl) {
                <a [href]="c.credentialUrl" rel="noopener">{{ c.title }} <folio-icon name="link" class="row__external" /></a>
              } @else {
                {{ c.title }}
              }
            </p>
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
    .row__external { margin-inline-start: 0.15em; }
  `
})
export class CertificatesSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly entries = input.required<readonly CertificateEntry[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Certificates;
  readonly icon = SECTION_ICONS.Certificates;
  readonly teaser = computed(() => this.density() === 'teaser');

  readonly ordered = computed(() =>
    this.entries().filter(c => this.site.shows(c.disciplineIds)).sort((a, b) => (b.issuedOn ?? '').localeCompare(a.issuedOn ?? ''))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 2) : this.ordered()));

  image(c: CertificateEntry) {
    return c.imageId ? this.site.media().get(c.imageId) ?? null : null;
  }

  /** The issuer's name as a brand key: its mark when the set has one, its letter when not. */
  brandKeyOf = brandKeyOf;

  disciplines(c: CertificateEntry): string[] {
    return this.site.disciplineNames(c.disciplineIds);
  }
}
