import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioSection, PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { AVAILABILITY, SECTION_TITLES, label, paragraphs } from './labels';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.About`. Two densities, one component.
 *
 * In full - the About page's opening - two columns: the portrait in a thin mat at the left, and
 * at the right "Who I am", the line that says whether the owner is open to work (the brass dot
 * when they are) and where they are, then the whole bio at the measure. Without a portrait the
 * words take the width.
 *
 * On Home, the first paragraph, one line of facts and a link. The facts are read, not written:
 * where the owner is, whether they are open, since when they have worked (the earliest
 * experience), how many languages they speak - one sentence under the paragraph, not a table.
 */
@Component({
  selector: 'folio-about-section',
  imports: [RouterLink, Media, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'region',
    '[attr.aria-labelledby]': "'section-' + section().key",
    '[class.section--teaser]': 'teaser()',
    '[class.about--opening]': '!teaser()',
    '[class.about--portrait]': '!teaser() && !!avatar()'
  },
  styleUrl: './section.css',
  template: `
    @if (teaser()) {
      <header class="section__head">
        <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title() | t) }}</h2>
      </header>
      <div class="section__body">
        @for (p of shown(); track $index) { <p class="about__paragraph">{{ p }}</p> }
        @if (facts()) { <p class="about__facts">{{ facts() }}</p> }
        @if (all().length > 0) {
          <a class="section__more" routerLink="/about" queryParamsHandling="preserve">{{ 'More about me' | t }} <folio-icon name="arrow" /></a>
        }
      </div>
    } @else {
      @if (avatar(); as a) {
        <div class="about__mat">
          <folio-media class="about__portrait" [ref]="a" sizes="(min-width: 960px) 360px, 60vw" crop="4 / 5" [priority]="true" />
        </div>
      }
      <div class="about__words">
        <h2 class="section__heading about__heading" [id]="'section-' + section().key">{{ section().title ?? (title() | t) }}</h2>
        @if (availability() || portfolio().location) {
          <p class="about__status">
            @if (availability(); as av) {
              <span class="about__open" [class.about__open--on]="open()">{{ av }}</span>
            }
            @if (portfolio().location; as where) { <span>{{ where }}</span> }
          </p>
        }
        @if (portfolio().availabilityNote; as note) { <p class="about__note">{{ note }}</p> }
        <div class="about__bio">
          @for (p of shown(); track $index) { <p class="about__paragraph">{{ p }}</p> }
        </div>
      </div>
    }
  `,
  styles: `
    .about__paragraph { margin: 0; max-inline-size: var(--folio-measure); line-height: 1.65; color: var(--folio-text); text-wrap: pretty; }
    .about__paragraph + .about__paragraph { margin-block-start: var(--folio-space-3); }
    .about__facts { margin: var(--folio-space-3) 0 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); max-inline-size: 60ch; }

    /* ---- the opening ---- */
    :host(.about--opening) { border-block-start: 0; padding-block-start: var(--folio-space-4); align-items: start; }
    @media (min-width: 960px) {
      :host(.about--opening) { grid-template-columns: minmax(0, 1fr); }
      :host(.about--portrait) { grid-template-columns: minmax(0, 4fr) minmax(0, 8fr); }
    }

    /* The portrait in a mat: a thin border of the surface around the picture, as a print is
       mounted - the one frame on the page, and it is the person's. */
    .about__mat {
      align-self: start;
      inline-size: min(100%, 360px);
      padding: 6px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-media);
      background: var(--folio-surface);
    }
    @media (max-width: 959px) { .about__mat { inline-size: min(60%, 240px); } }
    .about__portrait { border-radius: var(--folio-radius-1); background-color: var(--folio-sunk); }

    .about__words { display: grid; gap: var(--folio-space-3); align-content: start; min-inline-size: 0; }
    .about__heading { position: static; }
    .about__status {
      margin: 0;
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--folio-space-1) var(--folio-space-2);
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
    }
    .about__status > * + *::before { content: '·'; margin-inline-end: var(--folio-space-2); color: var(--folio-text-faint); }
    .about__open { display: inline-flex; align-items: center; gap: var(--folio-space-2); font-weight: 600; color: var(--folio-text-title); }
    .about__open--on::before {
      content: '';
      inline-size: 8px;
      block-size: 8px;
      border-radius: 50%;
      background: var(--folio-horizon-glow);
    }
    .about__note { margin: 0; color: var(--folio-text-muted); max-inline-size: 60ch; }
    .about__bio { margin-block-start: var(--folio-space-3); }
    :host(.about--opening) .about__paragraph:first-child { font-size: var(--folio-step-1); line-height: 1.5; color: var(--folio-text-title); }
  `
})
export class AboutSection {
  private readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly portfolio = input.required<PublicPortfolio>();
  readonly density = input<'teaser' | 'full'>('full');

  /** "About" on Home, where it opens the person; on the About page the page already says so. */
  readonly title = computed(() => this.teaser() ? SECTION_TITLES.About : 'Who I am');
  readonly teaser = computed(() => this.density() === 'teaser');
  /** The face's own About when it has one, else the profile's. */
  readonly all = computed(() => paragraphs(this.site.faceBio() ?? this.portfolio().bio));
  readonly shown = computed(() => (this.teaser() ? this.all().slice(0, 1) : this.all()));

  readonly avatar = computed(() => {
    const p = this.portfolio();
    const id = p.avatarId;
    // The site's media index on the site; the link's own read on a share page.
    return id ? this.site.media().get(id) ?? p.media.find(m => m.id === id) ?? null : null;
  });

  readonly availability = computed(() => label(AVAILABILITY, this.portfolio().availability));
  readonly open = computed(() => !!this.portfolio().availability && this.portfolio().availability !== 'Unavailable');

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
