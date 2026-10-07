import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, Injectable, computed, effect, inject, input, signal } from '@angular/core';
import { ThemeApplier, ThemeTokens, themeCss } from 'design';
import { Block, LayoutSpec, MediaRef, PortfolioSection } from '../../../core/api/models';
import { SiteStore, index } from '../../../core/site/site';
import { CompositionStyles, tagRole } from '../../../public/composition/composition';
import { FolioMotion } from '../../../public/composition/motion';
import { AboutSection } from '../../../public/sections/about-section';
import { AwardsSection } from '../../../public/sections/awards-section';
import { CertificatesSection } from '../../../public/sections/certificates-section';
import { ContactSection } from '../../../public/sections/contact-section';
import { EducationSection } from '../../../public/sections/education-section';
import { ExperienceSection } from '../../../public/sections/experience-section';
import { LanguagesSection } from '../../../public/sections/languages-section';
import { SkillsSection } from '../../../public/sections/skills-section';
import { TestimonialsSection } from '../../../public/sections/testimonials-section';
import { WorkSection } from '../../../public/sections/work-section';
import { BlockHost } from '../../../public/work/blocks';

/** The preview's breakpoints answer to the pane's width: a container query, under its own class names. */
@Injectable()
export class PreviewCompositionStyles extends CompositionStyles {
  protected override readonly prefix: string = 'fprev';
  protected override readonly at: string = '@container folio-preview';
}

/**
 * The public site's theme, inside the pane only. The site store writes its theme on load; written
 * to `:root` it would recolour the whole admin, so here it is written for `[data-folio-preview]`.
 */
@Injectable()
export class PreviewThemeApplier extends ThemeApplier {
  private readonly doc = inject(DOCUMENT);

  override inline(tokens: ThemeTokens): void {
    const doc = this.doc;
    if (!doc.head) return;
    let style = doc.getElementById('folio-preview-theme') as HTMLStyleElement | null;
    if (!style) {
      style = doc.createElement('style');
      style.id = 'folio-preview-theme';
      doc.head.appendChild(style);
    }
    style.textContent = themeCss(tokens).replaceAll(':root', '[data-folio-preview]');
  }

  override apply(): void { /* the admin's own root is never themed by a preview */ }
}

/** The public store, with the one section being edited as the whole list of sections. */
@Injectable()
export class PreviewSiteStore extends SiteStore {
  readonly draft = signal<PortfolioSection | null>(null);
  override readonly sections = computed<PortfolioSection[]>(() => { const d = this.draft(); return d ? [d] : []; });
}

/**
 * The change before it is saved: the real public section (or case-study blocks) drawn with the
 * draft design, in the site's theme, at a phone's width or a desktop's.
 *
 * The public components are reused as they are, with the services they read swapped for this
 * pane: the site store serves the published portfolio's content with the draft section in place
 * of the saved ones, the composition styles write their breakpoints as container queries so the
 * pane's width - not the admin window's - decides which layout is in force, and the theme lands
 * on the pane alone. The content is the public site's, so a portfolio that is not reachable
 * publicly has nothing to preview, and says so. The section is shown to every reader here, whoever
 * its lens is for. The pane is only built when opened, because it reads the public site.
 */
@Component({
  selector: 'folio-composition-preview',
  imports: [
    AboutSection, AwardsSection, CertificatesSection, ContactSection, EducationSection, ExperienceSection,
    LanguagesSection, SkillsSection, TestimonialsSection, WorkSection, BlockHost, FolioMotion
  ],
  providers: [
    { provide: SiteStore, useClass: PreviewSiteStore },
    { provide: CompositionStyles, useClass: PreviewCompositionStyles },
    { provide: ThemeApplier, useClass: PreviewThemeApplier }
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <div class="spec">
      <div class="actions" role="group" aria-label="Preview width">
        <span class="field__label">Preview <em>not saved; shown to every reader</em></span>
        <button class="button button--quiet" type="button" [attr.aria-pressed]="width() === 'phone'" (click)="width.set('phone')">Phone</button>
        <button class="button button--quiet" type="button" [attr.aria-pressed]="width() === 'desktop'" (click)="width.set('desktop')">Desktop</button>
        <span class="note">{{ width() === 'phone' ? '375' : '1280' }} px wide</span>
      </div>
      <div class="preview__scroll">
        <div class="preview__frame" data-folio-preview [style.inline-size.px]="width() === 'phone' ? 375 : 1280">
          @if (blocks(); as list) {
            <folio-block-host [blocks]="list" [media]="mediaMap()" [layout]="layout()" />
          } @else if (shown(); as s) {
            @if (site.portfolio(); as p) {
              @switch (s.kind) {
                @case ('Work') { <folio-work-section [section]="s" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('About') { <folio-about-section [section]="s" [portfolio]="p" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Skills') { <folio-skills-section [section]="s" [skills]="p.skills" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Experience') { <folio-experience-section [section]="s" [entries]="p.experience" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Education') { <folio-education-section [section]="s" [entries]="p.education" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Certificates') { <folio-certificates-section [section]="s" [entries]="p.certificates" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Awards') { <folio-awards-section [section]="s" [awards]="site.awards()" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Languages') { <folio-languages-section [section]="s" [languages]="p.languages" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Testimonials') { <folio-testimonials-section [section]="s" [feedback]="site.testimonials()" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @case ('Contact') { <folio-contact-section [section]="s" [contact]="p.contact" density="full" [class]="specClass(s)" [attr.role]="role(s)" [attr.data-emphasis]="s.lens?.emphasis" [folioMotion]="s.motion" motionTarget="items" /> }
                @default { <p class="note">No preview for the kind "{{ s.kind }}" yet.</p> }
              }
            } @else if (site.problem(); as e) {
              <p class="note note--bad">The public site could not be read, so there is nothing to preview: {{ e.detail || e.title }}</p>
            } @else {
              <p class="note">Reading the public site…</p>
            }
          }
        </div>
      </div>
    </div>
  `,
  styles: `
    .preview__scroll { overflow: auto; max-block-size: 40rem; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .preview__frame {
      container: folio-preview / inline-size;
      box-sizing: border-box; padding: var(--folio-space-4);
      background: var(--folio-bg); color: var(--folio-text); font-family: var(--folio-font-text, inherit);
    }
    [aria-pressed='true'] { border-color: var(--folio-text); font-weight: 600; }
  `
})
export class CompositionPreview {
  readonly site = inject(SiteStore) as PreviewSiteStore;
  private readonly styles = inject(CompositionStyles);

  /** The section as it would be saved; its lens is lifted so the preview always shows it. */
  readonly section = input<PortfolioSection | null>(null);
  /** Or a case study's blocks, laid out by `layout`. */
  readonly blocks = input<readonly Block[] | null>(null);
  readonly layout = input<LayoutSpec | null>(null);
  readonly media = input<readonly MediaRef[]>([]);

  readonly width = signal<'phone' | 'desktop'>('phone');

  readonly shown = computed<PortfolioSection | null>(() => {
    const s = this.section();
    return s ? { ...s, isVisible: true, lens: { visibleTo: [], emphasis: s.lens?.emphasis ?? null } } : null;
  });
  /** The public site's media, with the piece's own on top, so a block's pictures are found. */
  readonly mediaMap = computed<ReadonlyMap<string, MediaRef>>(() => new Map([...this.site.media(), ...index(this.media())]));

  constructor() {
    effect(() => this.site.draft.set(this.shown()));
  }

  specClass(s: PortfolioSection): string {
    return this.styles.classFor({ layout: s.layout, style: s.style, card: s.card }) ?? '';
  }

  role(s: PortfolioSection): string {
    return tagRole(s.style?.tag) ?? 'region';
  }
}
