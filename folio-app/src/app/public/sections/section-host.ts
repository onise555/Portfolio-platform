import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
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
import { WorkSection } from './work-section';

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
    ExperienceSection, LanguagesSection, SkillsSection, TestimonialsSection, WorkSection, FolioMotion
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = portfolio();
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
          <folio-awards-section [section]="s" [awards]="site.awards()" [density]="density()" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" />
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
    .host__unknown { color: var(--folio-accent); border: 1px dashed var(--folio-accent); padding: var(--folio-space-3); }
  `
})
export class SectionHost {
  readonly site = inject(SiteStore);

  readonly portfolio = input.required<PublicPortfolio>();
  readonly density = input<'teaser' | 'full'>('teaser');
  /** The kinds this page hosts. Empty means all of them. */
  readonly only = input<readonly SectionKind[]>([]);

  readonly production = typeof ngDevMode === 'undefined' || !ngDevMode;
  private readonly styles = inject(CompositionStyles);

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
      .filter(s => !s.lens?.visibleTo?.length || s.lens.visibleTo.includes(lens));

    // A kind the owner made and hid stays hidden; only a kind with no section at all is added -
    // and only on the full profile (About). Home is a teaser: it shows what the owner put there,
    // and the CV-shaped lists stay one click away instead of doubling its length.
    for (const kind of this.density() === 'full' ? DEFAULT_KINDS : []) {
      if (made.has(kind)) continue;
      const at = list.reduce((last, s, i) => (rank(s.kind) < rank(kind) ? i : last), -1);
      list.splice(at + 1, 0, { kind, key: `default-${kind.toLowerCase()}`, order: 0, isVisible: true });
    }

    return list
      .filter(s => only.length === 0 || only.includes(s.kind as SectionKind))
      .filter(s => this.hasContent(s.kind));
  });

  /** Whether a section of this kind has anything to show this reader, after the face's filter. */
  private hasContent(kind: string): boolean {
    const p = this.portfolio();
    switch (kind as SectionKind) {
      case 'Experience': return p.experience.some(e => this.site.shows(e.disciplineIds));
      case 'Education': return p.education.some(e => this.site.shows(e.disciplineIds));
      case 'Certificates': return p.certificates.some(c => this.site.shows(c.disciplineIds));
      case 'Languages': return p.languages.length > 0;
      case 'Awards': return this.site.awards().length > 0;
      case 'Skills': return p.skills.some(s => this.site.shows(s.disciplineIds));
      // Still on its way: drawn, saying so. Read and empty, or unreadable: not drawn.
      case 'Testimonials': return this.site.feedbackState() === 'loading' || this.site.testimonials().length > 0;
      default: return true;
    }
  }
}

/** The parts of the person a page draws even when the owner never made a section for them. */
const DEFAULT_KINDS: readonly SectionKind[] = ['Experience', 'Education', 'Certificates', 'Awards', 'Languages'];

/** The usual order of a profile, which places a default section beside its neighbours. */
const ORDER: readonly SectionKind[] = [
  'Work', 'About', 'Experience', 'Education', 'Certificates', 'Awards', 'Languages', 'Skills', 'Testimonials', 'Contact'
];

function rank(kind: string): number {
  const i = ORDER.indexOf(kind as SectionKind);
  return i < 0 ? ORDER.length : i;
}

declare const ngDevMode: boolean | undefined;
