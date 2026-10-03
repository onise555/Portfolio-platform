import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioSection, PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { AVAILABILITY, SECTION_TITLES, label, paragraphs, SECTION_ICONS } from './labels';

/**
 * `SectionKind.About`. On Home, the first paragraph, one line of facts and a link; on About,
 * the whole bio at the measure with the avatar and the location in the rail. Two densities,
 * one component.
 *
 * The facts on Home are read, not written: where the owner is, whether they are open, since
 * when they have worked (the earliest experience), how many languages they speak - as one
 * sentence under the paragraph, not as a table. A table of four cells is a CV.
 */
@Component({
  selector: 'folio-about-section',
  imports: [RouterLink, Media, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <div class="about__rail">
      <h2 class="section__heading" [id]="'section-' + section().key">
        <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title() }}
      </h2>
      @if (!teaser()) {
        @if (avatar(); as a) {
          <folio-media class="about__avatar" [ref]="a" sizes="160px" crop="1 / 1" />
        }
        @if (portfolio().location) {
          <p class="about__location">{{ portfolio().location }}</p>
        }
      }
    </div>

    <div class="section__body">
      @for (p of shown(); track $index) {
        <p class="about__paragraph">{{ p }}</p>
      } @empty {
        <p class="section__empty">Nothing written yet.</p>
      }
      @if (teaser() && facts()) {
        <p class="about__facts">{{ facts() }}</p>
      }
      @if (teaser() && all().length > 0) {
        <a class="section__more" routerLink="/about" queryParamsHandling="preserve">More about me</a>
      }
    </div>
  `,
  styles: `
    .about__rail { display: grid; gap: var(--folio-space-3); align-content: start; }
    .about__avatar { inline-size: 160px; border-radius: var(--folio-radius-2); }
    .about__location { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .about__paragraph { font-size: var(--folio-step-1); line-height: 1.5; margin: 0 0 var(--folio-space-3); max-inline-size: 52ch; }
    :host(.section--teaser) .about__paragraph { font-size: var(--folio-step-0); line-height: 1.6; }
    .about__facts { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); max-inline-size: 52ch; }
  `
})
export class AboutSection {
  private readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly portfolio = input.required<PublicPortfolio>();
  readonly density = input<'teaser' | 'full'>('full');

  /** "About" on Home, where it opens the person; on the About page the page already says so. */
  readonly title = computed(() => this.teaser() ? SECTION_TITLES.About : 'Who I am');
  readonly icon = SECTION_ICONS.About;
  readonly teaser = computed(() => this.density() === 'teaser');
  readonly all = computed(() => paragraphs(this.portfolio().bio));
  readonly shown = computed(() => (this.teaser() ? this.all().slice(0, 1) : this.all()));

  readonly avatar = computed(() => {
    const id = this.portfolio().avatarId;
    return id ? this.site.media().get(id) ?? null : null;
  });

  /** "Based in Tbilisi. Open to work and freelance. Working since 2023. Three languages." */
  readonly facts = computed(() => {
    const p = this.portfolio();
    const out: string[] = [];
    if (p.location) out.push(`Based in ${p.location}`);
    if (p.availability) out.push(label(AVAILABILITY, p.availability));
    const starts = (p.experience ?? []).map(e => e.start).filter((s): s is string => !!s).sort();
    if (starts.length > 0) out.push(`Working since ${starts[0].slice(0, 4)}`);
    const n = (p.languages ?? []).length;
    if (n > 0) out.push(n === 1 ? 'One language' : `${['Two', 'Three', 'Four', 'Five'][n - 2] ?? n} languages`);
    return out.length ? out.join('. ') + '.' : '';
  });
}
