import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, PLATFORM_ID, computed, effect, inject, input, signal
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { PortfolioSection, PublicPortfolio, SectionKind } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { CompositionStyles, tagRole } from '../composition/composition';
import { FolioMotion } from '../composition/motion';
import { AboutSection } from './about-section';
import { AwardsSection } from './awards-section';
import { CertificatesSection } from './certificates-section';
import { ContactSection } from './contact-section';
import { EducationSection } from './education-section';
import { ExperienceSection } from './experience-section';
import { LanguagesSection } from './languages-section';
import { SkillsSection } from './skills-section';
import { TestimonialsSection } from './testimonials-section';
import { SECTION_TITLES } from './labels';
import { WorkSection } from './work-section';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

/**
 * `sections[]` becomes the page. FRONTEND-DESIGN §8: "Home as section host".
 *
 * The order is the owner's, the visibility is the owner's, the title is the owner's when set.
 * Each kind dispatches to its component; a kind this host does not know renders nothing and
 * says so in development, which is how a new `SectionKind` on the server announces itself
 * here rather than disappearing.
 *
 * `density` is the one difference between Home and About: the same sections, teasers on one
 * and in full on the other. `only` narrows the kinds a page hosts - Home hosts them all, About
 * hosts the person and not the work.
 *
 * The lens spec on a section (`lens.visibleTo`) is honoured here: a section the owner marked
 * for engineers only is not rendered for a recruiter, and its `emphasis` is drawn for the
 * reader it is shown to. The layout, style and card specs become one scoped stylesheet
 * (`CompositionStyles`) - the grid and its span rules, the carousel, the scene, the sticky
 * offset, the responsive overrides, the type and colour roles, the card's shell and slots - and
 * the motion spec is played on the section's items (`folioMotion`). The style's semantic tag
 * is the section's landmark role. The hosts apply specs, never display them.
 */
@Component({
  selector: 'folio-section-host',
  imports: [
    AboutSection, AwardsSection, CertificatesSection, ContactSection, EducationSection,
    ExperienceSection, LanguagesSection, SkillsSection, TestimonialsSection, WorkSection, FolioMotion, RouterLink, TPipe],
  host: { '[class.host--indexed]': 'indexed()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = portfolio();
    @if (indexed()) {
      <nav class="host__index" [attr.aria-label]="'On this page' | t">
        <ul>
          @for (s of shown(); track s.key) {
            <li>
              <a [routerLink]="[]" [fragment]="'section-' + s.key" queryParamsHandling="preserve"
                 [attr.aria-current]="active() === s.key ? 'location' : null">{{ titleOf(s) }}</a>
            </li>
          }
        </ul>
      </nav>
    }
    @for (s of shown(); track s.key) {
      @switch (s.kind) {
        @case ('Work') {
          <folio-work-section [section]="s" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-layout]="s.layout?.primitive" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('About') {
          <folio-about-section [section]="s" [portfolio]="p" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Skills') {
          <folio-skills-section [section]="s" [skills]="p.skills" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Experience') {
          <folio-experience-section [section]="s" [entries]="p.experience" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Education') {
          <folio-education-section [section]="s" [entries]="p.education" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Certificates') {
          <folio-certificates-section [section]="s" [entries]="p.certificates" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Awards') {
          <folio-awards-section [section]="s" [awards]="site.facedAwards()" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Languages') {
          <folio-languages-section [section]="s" [languages]="p.languages" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Testimonials') {
          <folio-testimonials-section [section]="s" [feedback]="site.testimonials()" [state]="site.feedbackState()" [page]="site.feedback()" (go)="site.feedbackPage.set($event)" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @case ('Contact') {
          <folio-contact-section [section]="s" [contact]="p.contact" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
        }
        @default {
          <!-- A kind the server has and this host does not. Loud in development, silent in production. -->
          @if (!production) {
            <p class="host__unknown">Unknown section kind “{{ s.kind }}” – add it to the section host.</p>
          }
        }
      }
    }
  `,
  styles: `
    :host { display: block; }

    /* The in-page index (About): the sections this page holds, in its order, as one line that
       stays under the header while the page scrolls - a wide screen's convenience; a phone
       scrolls the page itself. The one in view carries the accent rule under it. */
    .host__index { display: none; }
    @media (min-width: 960px) {
      :host(.host--indexed) { --folio-anchor-offset: calc(var(--folio-header-height) + 52px + var(--folio-space-4)); }
      .host__index {
        display: block;
        position: sticky;
        inset-block-start: var(--folio-header-height);
        z-index: 2;
        margin-block-end: var(--folio-space-3);
        background: var(--folio-panel);
        backdrop-filter: var(--folio-panel-blur);
        -webkit-backdrop-filter: var(--folio-panel-blur);
        border-block-end: 1px solid var(--folio-border);
      }
      .host__index ul { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-4); margin: 0; padding: 0; list-style: none; }
      .host__index a {
        display: inline-flex;
        align-items: center;
        min-block-size: 52px;
        border-block-end: 2px solid transparent;
        margin-block-end: -1px;
        font-size: var(--folio-step--1);
        font-weight: 500;
        color: var(--folio-text-muted);
        text-decoration: none;
        transition: color var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease);
      }
      .host__index a:hover { color: var(--folio-text-title); }
      .host__index a[aria-current] { color: var(--folio-text-title); border-block-end-color: var(--folio-accent); }
      .host__index a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    }
    .host__unknown { color: var(--folio-accent); border: 1px dashed var(--folio-accent); padding: var(--folio-space-3); }
  `
})
export class SectionHost {
  readonly site = inject(SiteStore);

  readonly portfolio = input.required<PublicPortfolio>();
  readonly density = input<'teaser' | 'full'>('teaser');
  /** The kinds this page hosts. Empty means all of them. */
  readonly only = input<readonly SectionKind[]>([]);
  /** The sections this host draws, by key - one the owner composed, in its page's place. Empty means every one. */
  readonly keys = input<readonly string[]>([]);
  /** Draw a default section for each part of the person the owner filled in but never made a section for (About does; Home asks for it). */
  readonly defaults = input(false);

  /** Draw the in-page index above the sections (About), when there are two or more to move between. */
  readonly index = input(false);
  readonly indexed = computed(() => this.index() && this.shown().length > 1);
  /** The section in view, for the index's marker. */
  readonly active = signal<string | null>(null);

  readonly production = typeof ngDevMode === 'undefined' || !ngDevMode;
  private readonly styles = inject(CompositionStyles);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  constructor() {
    if (!this.inBrowser) return;
    // Which section is in view: the one crossing a line a third of the way down the screen.
    let spy: IntersectionObserver | null = null;
    inject(DestroyRef).onDestroy(() => spy?.disconnect());
    effect(() => {
      if (!this.indexed()) return;
      this.shown();
      setTimeout(() => {
        spy?.disconnect();
        if (typeof IntersectionObserver === 'undefined') return;
        spy = new IntersectionObserver(entries => {
          for (const e of entries) {
            if (!e.isIntersecting) continue;
            const id = (e.target as HTMLElement).getAttribute('aria-labelledby') ?? '';
            if (id.startsWith('section-')) this.active.set(id.slice('section-'.length));
          }
        }, { rootMargin: '-30% 0px -65% 0px' });
        this.host.nativeElement.querySelectorAll('[aria-labelledby^="section-"]').forEach(el => spy!.observe(el));
      });
    });
  }

  /** A section's name in the index: the owner's title, else the kind's. */
  titleOf(s: PortfolioSection): string {
    return s.title ?? copy(SECTION_TITLES[s.kind as SectionKind] ?? s.kind);
  }

  /** The class that lays this section out as the owner composed it; empty when they did not. */
  specClass(s: PortfolioSection): string {
    return this.styles.classFor({ layout: s.layout, style: s.style, card: s.card }) ?? '';
  }

  /** The landmark the style's semantic tag names; a section is a region unless it says otherwise. */
  role(s: PortfolioSection): string {
    return tagRole(s.style?.tag) ?? 'region';
  }

  /**
   * The owner's visible sections for this reader, with a default one in its usual place for each
   * part of the person the owner has filled in but never made a section for - and without any
   * section that would say "nothing yet" to a visitor: an empty list is the owner's to fill, not
   * the reader's to read.
   */
  readonly shown = computed<PortfolioSection[]>(() => {
    const only = this.only();
    const lens = this.site.lens();
    const owned = this.site.sections();
    const made = new Set(owned.map(s => s.kind));
    const list = owned
      .filter(s => s.isVisible)
      .filter(s => !s.lens?.visibleTo?.length || s.lens.visibleTo.includes(lens))
      .filter(s => this.site.onFace(s.faces));

    // A kind the owner made and hid stays hidden; only a kind with no section at all is added -
    // and only on the full profile (About). Home is a teaser: it shows what the owner put there,
    // and the CV-shaped lists stay one click away instead of doubling its length.
    for (const kind of this.density() === 'full' || this.defaults() ? DEFAULT_KINDS : []) {
      if (made.has(kind)) continue;
      const at = list.reduce((last, s, i) => (rank(s.kind) < rank(kind) ? i : last), -1);
      list.splice(at + 1, 0, { kind, key: `default-${kind.toLowerCase()}`, order: 0, isVisible: true });
    }

    const keys = this.keys();
    return list
      .filter(s => only.length === 0 || only.includes(s.kind as SectionKind))
      .filter(s => keys.length === 0 || keys.includes(s.key))
      .filter(s => this.hasContent(s.kind));
  });

  /** Whether a section of this kind has anything to show this reader, after the face's filter. */
  private hasContent(kind: string): boolean {
    const p = this.portfolio();
    switch (kind as SectionKind) {
      case 'About': return !!(this.site.faceBio() ?? p.bio)?.trim() || !!p.avatarId;
      case 'Experience': return p.experience.some(e => this.site.shows(e.disciplineIds));
      case 'Education': return p.education.some(e => this.site.shows(e.disciplineIds));
      case 'Certificates': return p.certificates.some(c => this.site.shows(c.disciplineIds));
      case 'Languages': return p.languages.length > 0;
      case 'Awards': return this.site.facedAwards().length > 0;
      case 'Skills': return p.skills.some(s => this.site.shows(s.disciplineIds));
      // Still on its way: drawn, saying so. Read and empty, or unreadable: not drawn.
      case 'Testimonials': return this.site.feedbackState() === 'loading' || this.site.testimonials().length > 0;
      default: return true;
    }
  }
}

/**
 * Whether the owner composed a section: gave it a layout, a motion, a style or a card of its own, or
 * - a Work band - narrowed it to some pieces. Home and About draw such a section as composed, by
 * this host; every other section is drawn the way the design sheet draws its kind.
 */
export function composedSection(s: PortfolioSection): boolean {
  if (s.layout || s.motion || s.style || s.card) return true;
  const f = s.filter;
  return s.kind === 'Work' && !!(f?.facets?.length || f?.disciplineIds?.length || f?.tagIds?.length);
}

/** The parts of the person a page draws even when the owner never made a section for them. */
const DEFAULT_KINDS: readonly SectionKind[] = ['About', 'Experience', 'Education', 'Certificates', 'Awards', 'Languages'];

/** The usual order of a profile, which places a default section beside its neighbours. */
const ORDER: readonly SectionKind[] = [
  'Work', 'About', 'Experience', 'Education', 'Certificates', 'Awards', 'Languages', 'Skills', 'Testimonials', 'Contact'
];

function rank(kind: string): number {
  const i = ORDER.indexOf(kind as SectionKind);
  return i < 0 ? ORDER.length : i;
}

declare const ngDevMode: boolean | undefined;
