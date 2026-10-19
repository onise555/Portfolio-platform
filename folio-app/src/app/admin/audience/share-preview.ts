import { DatePipe, isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injectable, PLATFORM_ID, computed, effect, inject, input, signal, viewChild
} from '@angular/core';
import { ThemeApplier, WorkCard } from 'design';
import { AudienceLens, PortfolioSection, SectionKind, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { cardCover } from '../../public/media/cover';
import { Media } from '../../public/media/media';
import { AboutSection } from '../../public/sections/about-section';
import { AwardsSection } from '../../public/sections/awards-section';
import { CertificatesSection } from '../../public/sections/certificates-section';
import { ContactSection } from '../../public/sections/contact-section';
import { EducationSection } from '../../public/sections/education-section';
import { ExperienceSection } from '../../public/sections/experience-section';
import { FACET, facetKinds, label, paragraphs } from '../../public/sections/labels';
import { LanguagesSection } from '../../public/sections/languages-section';
import { SkillsSection } from '../../public/sections/skills-section';
import { TestimonialsSection } from '../../public/sections/testimonials-section';
import { AdminSession } from '../admin-session';
import { PreviewThemeApplier } from '../shared/composition/composition-preview';
import { count } from '../shared/plural';
import { ShareSettings, shareProfile, shareWork } from './share-scope';

/**
 * The public store, as the share page leaves it: the face off (the link's data arrives already
 * narrowed, and narrowing it again by the owner's default face would hide what was chosen).
 */
@Injectable()
export class ShareSiteStore extends SiteStore {
  constructor() {
    super();
    this.unfaced.set(true);
  }
}

const WIDTHS = { phone: 375, desktop: 1280 } as const;

/**
 * What the person a share link is sent to will see, drawn before anything is sent.
 *
 * The page is the public share page (`public/pages/share.ts`) rebuilt on the admin's own data:
 * the same letter, header, work cards and person sections, with the real public components -
 * `folio-work-card` from the design library, the public sections and media - and the site's
 * theme laid on this frame alone. Which pieces appear and in what order, and how the person is
 * narrowed, come from `share-scope.ts`, the copy of the server's rules. The profile is the public
 * read of the portfolio, so a portfolio that is not public yet previews its work and not the
 * rest, and says so.
 *
 * Above it, "Who sees what" says the same in one line. The frame is drawn at a phone's width or a
 * desktop's and scaled to fit; links inside it do nothing, since nothing here is live.
 */
@Component({
  selector: 'folio-share-preview',
  imports: [
    WorkCard, Media, AboutSection, SkillsSection, ExperienceSection, EducationSection, CertificatesSection,
    AwardsSection, LanguagesSection, TestimonialsSection, ContactSection, DatePipe
  ],
  providers: [
    { provide: SiteStore, useClass: ShareSiteStore },
    { provide: ThemeApplier, useClass: PreviewThemeApplier }
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="sp" aria-label="Preview of what the reader sees">
      <div class="sp__who">
        <p class="field__label">Who sees what</p>
        <p class="note">{{ summary() }}</p>
        @if (openUrl(); as u) {
          <div class="actions"><a class="button button--quiet" [href]="u" target="_blank" rel="noopener">Open as the recipient</a>
            <span class="note">opens the real page; it counts as a view</span></div>
        }
      </div>

      <div class="actions" role="group" aria-label="Preview width">
        <button class="button button--quiet" type="button" [attr.aria-pressed]="width() === 'phone'" (click)="width.set('phone')">Phone</button>
        <button class="button button--quiet" type="button" [attr.aria-pressed]="width() === 'desktop'" (click)="width.set('desktop')">Desktop</button>
        <span class="note">{{ frameWidth() }} px wide@if (scale() < 1) {, shown at {{ percent() }}%}</span>
      </div>

      <div class="sp__viewport" #viewport>
        <div class="sp__frame" data-folio-preview [style.inline-size.px]="frameWidth()" [style.zoom]="scale()" (click)="inert($event)">
          <article class="share">
            @if (settings().introMessage; as letter) {
              <section class="share__letter" aria-label="A note for you">
                @for (para of paragraphs(letter); track $index) { <p>{{ para }}</p> }
                <p class="share__from">{{ name() }}</p>
              </section>
            }

            <header class="share__head">
              <div class="share__who">
                @if (portrait(); as a) { <folio-media class="share__portrait" [ref]="a" sizes="72px" crop="1 / 1" /> }
                <!-- The reader's page title, drawn as it will look; not a heading here, where the
                     admin screen has its own h1 and this is a picture of another page. -->
                <p class="share__name">{{ name() }}</p>
              </div>
              @if (profile()?.headline || settings().headline; as line) { <p class="share__headline">{{ line }}</p> }
              @if (profile(); as p) {
                <p class="share__facts">
                  @if (p.location) { <span>{{ p.location }}</span> }
                  @if (p.contact.email) { <a [href]="'mailto:' + p.contact.email">{{ p.contact.email }}</a> }
                </p>
              }
            </header>

            @if (pieces().length) {
              <section class="share__work">
                <h2 class="share__title">{{ settings().highlighted.length ? 'What I would show you first' : 'The work' }}</h2>
                <div class="share__grid">
                  @for (w of pieces(); track w.id; let first = $first) {
                    @let c = cover(w);
                    <folio-work-card
                      [title]="w.title" [summary]="w.summary" [kind]="kinds(w)" [kinds]="facetKinds(w.facets)" [facts]="w.facts ?? []"
                      [href]="'#'" [coverUrl]="c?.url ?? null" [coverAlt]="c?.alt ?? ''" [coverWidth]="c?.width ?? null" [coverHeight]="c?.height ?? null"
                      [coverSources]="c?.sources ?? []" [coverColor]="c?.color ?? null" [coverBlur]="c?.blur ?? null"
                      [publishedAt]="w.publishedAt ?? null" [language]="w.primaryLanguage" [lead]="first && pieces().length > 1" />
                  }
                </div>
              </section>
            } @else {
              <p class="sp__none">No piece of work reaches this reader. Widen the practices, kinds or tags, or let the link see pieces not on the site yet.</p>
            }

            @if (profile(); as p) {
              <folio-about-section [section]="section('About')" [portfolio]="p" density="full" />
              @if (p.experience.length) { <folio-experience-section [section]="section('Experience')" [entries]="p.experience" density="full" /> }
              @if (p.education.length) { <folio-education-section [section]="section('Education')" [entries]="p.education" density="full" /> }
              @if (p.certificates.length) { <folio-certificates-section [section]="section('Certificates')" [entries]="p.certificates" density="full" /> }
              @if (site.awards().length) { <folio-awards-section [section]="section('Awards')" [awards]="site.awards()" density="full" /> }
              @if (p.languages.length) { <folio-languages-section [section]="section('Languages')" [languages]="p.languages" density="full" /> }
              @if (p.skills.length) { <folio-skills-section [section]="section('Skills')" [skills]="p.skills" density="full" /> }
              @if (site.testimonials().length) {
                <folio-testimonials-section [section]="section('Testimonials')" [feedback]="site.testimonials()" [state]="site.feedbackState()" density="full" />
              }
              <folio-contact-section [section]="section('Contact')" [contact]="p.contact" density="full" />
            } @else if (site.problem()) {
              <p class="sp__none">Your profile is not public yet, so the part below the work - history, skills, contact - cannot be previewed here.</p>
            } @else {
              <p class="sp__none">Reading your profile…</p>
            }

            <footer class="share__foot">
              <p>Sent by {{ name() }}. This page was made for you and is not listed anywhere@if (settings().expiresAt; as until) {; it stays open until {{ until | date: 'd MMMM yyyy' }}}.</p>
            </footer>
          </article>
        </div>
      </div>
    </section>
  `,
  styles: `
    .sp { display: grid; gap: var(--folio-space-3); min-inline-size: 0; }
    .sp__who { display: grid; gap: var(--folio-space-1); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .sp__who p { margin: 0; }
    [aria-pressed='true'] { border-color: var(--folio-text); font-weight: 600; }
    .sp__viewport { overflow: auto; max-block-size: 75vh; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .sp__frame {
      container: share-preview / inline-size;
      box-sizing: border-box; padding-inline: var(--folio-space-4);
      background: var(--folio-bg); color: var(--folio-text); font-family: var(--folio-font-text, inherit);
    }
    .sp__none { color: var(--folio-text-muted); font-size: var(--folio-step--1); padding-block: var(--folio-space-4); margin: 0; }

    /* The share page's own rules (public/pages/share.ts), with its breakpoint answering to the frame. */
    .share__letter { max-inline-size: 52ch; padding-block: var(--folio-space-5) 0; }
    .share__letter p { margin: 0 0 var(--folio-space-3); font-size: var(--folio-step-1); line-height: 1.5; }
    .share__from { color: var(--folio-text-muted); font-size: var(--folio-step-0); }
    .share__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5) var(--folio-space-5); max-inline-size: 60ch; }
    .share__who { display: flex; align-items: center; gap: var(--folio-space-3); }
    .share__portrait { inline-size: 72px; border-radius: 50%; box-shadow: 0 0 0 1px var(--folio-border); flex-shrink: 0; }
    .share__who { min-inline-size: 0; }
    .share__name { margin: 0; min-inline-size: 0; font-family: var(--folio-font-display); font-size: var(--folio-step-4); font-weight: 600; line-height: 1.1;
      letter-spacing: var(--folio-tracking-title); color: var(--folio-text-title); text-wrap: balance; overflow-wrap: anywhere; }
    .share__headline { margin: 0; font-size: var(--folio-step-1); line-height: 1.45; color: var(--folio-text-muted); }
    .share__facts { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .share__work { padding-block: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .share__title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-4); }
    .share__grid { display: grid; grid-template-columns: minmax(0, 1fr); gap: var(--folio-space-5) var(--folio-space-4); }
    .share__grid > .lead { grid-column: auto; }
    @container share-preview (min-width: 768px) {
      .share__grid { grid-template-columns: repeat(3, minmax(0, 1fr)); align-items: start; }
      .share__grid > .lead { grid-column: span 2; grid-row: span 2; }
    }
    .share__foot { padding-block: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .share__foot p { margin: 0; }
  `
})
export class SharePreview {
  readonly site = inject(SiteStore);
  private readonly session = inject(AdminSession);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  /** The link's settings, as the form holds them now or as a saved link has them. */
  readonly settings = input.required<ShareSettings>();
  /** Every piece the owner has (`allWork`), drafts included. */
  readonly work = input<readonly WorkItemSummary[]>([]);
  /** Practice names, for the summary's focus. */
  readonly practices = input<readonly { id: string; name: string }[]>([]);
  /** The real address, when it is known - only right after creation, since the token is shown once. */
  readonly openUrl = input<string | null>(null);

  readonly width = signal<'phone' | 'desktop'>('phone');
  readonly frameWidth = computed(() => WIDTHS[this.width()]);
  private readonly available = signal(0);
  /** The frame is drawn at its real width and scaled down to the space there is. */
  readonly scale = computed(() => { const a = this.available(); return a ? Math.min(1, a / this.frameWidth()) : 1; });
  readonly percent = computed(() => Math.round(this.scale() * 100));
  private readonly viewport = viewChild<ElementRef<HTMLElement>>('viewport');

  readonly pieces = computed(() => shareWork(this.work(), this.settings()));
  readonly profile = computed(() => {
    const p = this.site.portfolio();
    return p ? shareProfile(p, this.settings(), this.pieces()) : null;
  });
  readonly name = computed(() => this.profile()?.fullName ?? this.session.portfolio()?.fullName ?? '');
  readonly portrait = computed(() => {
    const p = this.profile();
    return p?.avatarId ? p.media.find(m => m.id === p.avatarId) ?? null : null;
  });

  /** "4 pieces: A, B, C and 1 more · as an engineer · your intro · expires in 30 days · drafts: no · opens on “A”". */
  readonly summary = computed(() => {
    const s = this.settings();
    const list = this.pieces();
    const names = list.slice(0, 3).map(w => `“${w.title}”`);
    const more = list.length > 3 ? ` and ${list.length - 3} more` : '';
    const parts = [
      list.length ? `${count(list.length, 'piece')}: ${names.join(', ')}${more}` : 'No pieces',
      s.lens && s.lens !== 'None' ? `as ${/^[aeiou]/i.test(s.lens) ? 'an' : 'a'} ${s.lens.toLowerCase()}` : 'no lens',
      s.introMessage ? 'your intro on top' : 'no intro',
      expiry(s.expiresAt),
      `pieces not on the site yet: ${s.includesDrafts ? 'yes' : 'no'}`
    ];
    if (s.focus) parts.push(`leaning towards ${this.practices().find(p => p.id === s.focus)?.name ?? 'one practice'}`);
    if (s.headline || s.bio) parts.push('your own pitch');
    if (list.length) parts.push(`opens on “${list[0].title}”`);
    return parts.join(' · ');
  });

  constructor() {
    effect(() => {
      const lens = this.settings().lens;
      if (lens) this.site.lens.set(lens as AudienceLens);
    });
    if (this.inBrowser && typeof ResizeObserver !== 'undefined') {
      const observer = new ResizeObserver(entries => this.available.set(entries[0]?.contentRect.width ?? 0));
      effect(() => {
        const el = this.viewport()?.nativeElement;
        observer.disconnect();
        if (el) observer.observe(el);
      });
      inject(DestroyRef).onDestroy(() => observer.disconnect());
    }
  }

  /** Nothing in the preview leads anywhere: the cards' links would leave the admin. */
  inert(e: Event): void {
    if ((e.target as Element | null)?.closest?.('a')) e.preventDefault();
  }

  section(kind: SectionKind): PortfolioSection {
    return { kind, key: `share-${kind.toLowerCase()}`, order: 0, isVisible: true };
  }

  cover(w: WorkItemSummary) { return cardCover(w.coverImage, this.inBrowser); }
  kinds(w: WorkItemSummary): string { return w.facets.map(f => label(FACET, f)).join(', '); }
  facetKinds = facetKinds;
  paragraphs = paragraphs;
}

function expiry(iso: string | null): string {
  if (!iso) return 'no expiry set';
  const ms = Date.parse(iso) - Date.now();
  if (Number.isNaN(ms)) return 'no expiry set';
  if (ms <= 0) return 'already expired';
  const days = Math.ceil(ms / 86_400_000);
  return days <= 1 ? 'expires within a day' : `expires in ${days} days`;
}
