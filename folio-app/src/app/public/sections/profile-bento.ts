import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Brand, Icon } from 'design';
import { MediaRef, PublicPortfolio, SectionKind } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';
import { Media } from '../media/media';
import { PROFICIENCY, employmentOf, label, orgBrand, orgLetters, period } from './labels';

/** One line of a card: a mark, the words, the date. */
interface Row { key: string; title: string; line: string; date: string; mark: MediaRef | null; brand: string | null; letters: string; name: string }

/**
 * Home's profile, as the v13 sheet draws it (section 05): one section, "Profile" and the way to
 * About, then a bento of cards on twelve columns - Experience (7) beside Works with (5), Education,
 * certificates and awards (8) beside Languages (4), and one reference across. Each card is there
 * only when the owner shows that part; a card whose partner is not there takes the whole row. The
 * rows are the sheet's: a 36px mark, the words, the date in the mono line.
 */
@Component({
  selector: 'folio-profile-bento',
  imports: [NgTemplateOutlet, RouterLink, Icon, Brand, Media, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="sec" aria-labelledby="profile-title">
      <header class="sec__h">
        <h2 class="h2" id="profile-title">{{ 'Profile' | t }}</h2>
        <a class="lnk" routerLink="/about" [queryParams]="site.carried()">{{ 'More about me' | t }} <folio-icon name="arrow" /></a>
      </header>

      <div class="bento">
        @if (experience().length) {
          <article class="bc" [class.bc--7]="stack().length" aria-labelledby="bento-exp">
            <div class="bc__h">
              <h3 class="h3" id="bento-exp">{{ 'Experience' | t }}</h3>
              @if (experienceTotal() > experience().length) {
                <a class="lnk lnk--s" routerLink="/about" [queryParams]="site.carried()" fragment="experience">{{ 'All' | t }} {{ experienceTotal() }} <folio-icon name="arrow" /></a>
              }
            </div>
            <div class="rows">
              @for (r of experience(); track r.key) { <ng-container *ngTemplateOutlet="row; context: { $implicit: r }" /> }
            </div>
          </article>
        }

        @if (stack().length) {
          <article class="bc" [class.bc--5]="experience().length" aria-labelledby="bento-stack">
            <div class="bc__h">
              <h3 class="h3" id="bento-stack">{{ 'Works with' | t }}</h3>
              <a class="lnk lnk--s" routerLink="/about" [queryParams]="site.carried()" fragment="skills">{{ 'Every skill' | t }} <folio-icon name="arrow" /></a>
            </div>
            <div class="stack">
              @for (s of stack(); track s.id) {
                <a routerLink="/about" [queryParams]="site.carried()" fragment="skills"><folio-brand class="tile--s" [icon]="s.icon" [mark]="s.mark" [name]="s.name" />{{ s.name }}</a>
              }
            </div>
          </article>
        }

        @if (record().length) {
          <article class="bc" [class.bc--8]="languages().length" aria-labelledby="bento-record">
            <div class="bc__h"><h3 class="h3" id="bento-record">{{ recordTitle() | t }}</h3></div>
            <div class="rows">
              @for (r of record(); track r.key) { <ng-container *ngTemplateOutlet="row; context: { $implicit: r }" /> }
            </div>
          </article>
        }

        @if (languages().length) {
          <article class="bc" [class.bc--4]="record().length" aria-labelledby="bento-lang">
            <div class="bc__h"><h3 class="h3" id="bento-lang">{{ 'Languages' | t }}</h3></div>
            <div class="lang-list">
              @for (l of languages(); track l.name) { <div>{{ l.name }}<span class="meta">{{ l.level }}</span></div> }
            </div>
          </article>
        }

        @if (reference(); as r) {
          <figure class="bc bc--quote">
            <blockquote><q>{{ r.body }}</q></blockquote>
            <figcaption class="bc__f">
              <span class="who"><i aria-hidden="true">{{ r.initials }}</i><span><b>{{ r.name }}</b>@if (r.role) {<span>{{ r.role }}</span>}</span></span>
              <a class="lnk lnk--s" routerLink="/about" [queryParams]="site.carried()" fragment="references">{{ referenceCount() > 1 ? (('All {n} references' | t: { n: referenceCount() })) : ('All references' | t) }} <folio-icon name="arrow" /></a>
            </figcaption>
          </figure>
        }
      </div>
    </section>

    <ng-template #row let-r>
      <div class="row-i">
        @if (r.mark) {
          <span class="tile tile--pic" aria-hidden="true"><folio-media [ref]="r.mark" sizes="36px" crop="1 / 1" /></span>
        } @else if (r.brand) {
          <folio-brand class="tile" [icon]="r.brand" [name]="r.name" />
        } @else {
          <span class="tile tile--t" aria-hidden="true">{{ r.letters }}</span>
        }
        <div><b>{{ r.title }}</b>@if (r.line) {<span class="co">{{ r.line }}</span>}</div>
        @if (r.date) { <span class="meta">{{ r.date }}</span> }
      </div>
    </ng-template>
  `,
  styles: `
    :host { display: block; }

    /* ---- the sheet's section: its heading row, then the content; 72 below (48 on a phone) ---- */
    .sec { display: grid; gap: 24px; padding-block: 0 72px; }
    .sec__h { display: flex; align-items: baseline; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
    .h2 { margin: 0; font-size: 1.875rem; font-weight: 600; letter-spacing: -0.03em; line-height: 1.1; color: var(--folio-text-title); }
    .h3 { margin: 0; font-size: 1.1875rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .lnk { display: inline-flex; align-items: center; gap: 6px; min-block-size: 24px; font-size: 0.9375rem; font-weight: 600; color: var(--folio-accent); text-decoration: none; }
    .lnk folio-icon { inline-size: 18px; block-size: 18px; transition: translate 150ms var(--folio-ease); }
    .lnk:hover { color: var(--folio-text-title); }
    .lnk:hover folio-icon { translate: 3px 0; }
    .lnk:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 6px; }
    .lnk--s { font-size: 0.875rem; }
    .lnk--s folio-icon { inline-size: 16px; block-size: 16px; }
    .meta { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }

    /* ---- the bento: twelve columns, every part a card ----------------------------------------- */
    .bento { display: grid; grid-template-columns: repeat(12, minmax(0, 1fr)); gap: 16px; }
    .bc { grid-column: span 12; display: grid; gap: 16px; align-content: start; min-inline-size: 0; margin: 0; padding: 24px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); }
    .bc--8 { grid-column: span 8; }
    .bc--7 { grid-column: span 7; }
    .bc--5 { grid-column: span 5; }
    .bc--4 { grid-column: span 4; }
    .bc__h { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; }

    /* Rows: a mark, the words, the date; hairlines between. */
    .rows { display: grid; }
    .row-i { display: grid; grid-template-columns: 36px minmax(0, 1fr) auto; gap: 14px; align-items: center; padding-block: 12px; border-block-start: 1px solid var(--folio-border); }
    .row-i:first-child { border-block-start: 0; padding-block-start: 0; }
    .row-i:last-child { padding-block-end: 0; }
    .row-i > div { min-inline-size: 0; }
    .row-i b { display: block; font-size: 0.96875rem; font-weight: 600; line-height: 1.3; color: var(--folio-text-title); }
    .row-i .co { display: block; font-size: 0.875rem; line-height: 1.4; color: var(--folio-text-muted); }
    .row-i .meta { white-space: nowrap; }
    .tile { display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; flex: none; overflow: hidden; border: 1px solid var(--folio-edge); border-radius: 9px; background: var(--folio-surface); color: var(--folio-text-title); --brand-size: 36px; }
    .tile--t { font-size: 0.75rem; font-weight: 600; letter-spacing: 0; }
    .tile--pic folio-media { inline-size: 100%; block-size: 100%; }

    /* Works with: the stack as small marked links. */
    .stack { display: flex; flex-wrap: wrap; gap: 8px; }
    .stack a { display: inline-flex; align-items: center; gap: 10px; block-size: 40px; padding: 0 12px 0 5px; border: 1px solid var(--folio-border); border-radius: 11px; background: var(--folio-bg); color: var(--folio-text-title); font-size: 0.875rem; font-weight: 500; text-decoration: none; transition: border-color 150ms var(--folio-ease); }
    .stack a:hover { border-color: var(--folio-control); }
    .stack a:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .tile--s { inline-size: 28px; block-size: 28px; border: 0; border-radius: 7px; background: var(--folio-raised); --brand-size: 28px; }

    /* Languages: the name, the level in the mono line. */
    .lang-list { display: grid; }
    .lang-list div { display: flex; justify-content: space-between; align-items: center; gap: 12px; padding-block: 10px; border-block-start: 1px solid var(--folio-border); font-size: 0.9375rem; font-weight: 500; color: var(--folio-text-title); }
    .lang-list div:first-child { border-block-start: 0; padding-block-start: 0; }
    .lang-list div:last-child { padding-block-end: 0; }

    /* One reference, across. */
    .bc--quote { gap: 18px; }
    .bc--quote blockquote { margin: 0; }
    .bc--quote q { quotes: '\\201C' '\\201D'; display: block; max-inline-size: 40ch; font-size: 1.5rem; font-weight: 500; line-height: 1.35; letter-spacing: -0.02em; color: var(--folio-text-title); text-wrap: pretty; }
    .bc__f { display: flex; align-items: center; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
    .who { display: flex; align-items: center; gap: 12px; font-size: 0.9375rem; min-inline-size: 0; }
    .who i { display: inline-grid; place-items: center; flex: none; inline-size: 40px; block-size: 40px; border-radius: 50%; background: var(--folio-raised); color: var(--folio-text-title); font-size: 0.8125rem; font-weight: 600; font-style: normal; }
    .who b { display: block; font-weight: 600; color: var(--folio-text-title); }
    .who span span { display: block; font-size: 0.875rem; color: var(--folio-text-muted); }

    :host-context([lang='ka']) .h2, :host-context([lang='ka']) .h3 { letter-spacing: -0.01em; line-height: 1.25; }

    /* ---- the tablet: two cards a row ---------------------------------------------------------- */
    @media (max-width: 900px) {
      .h2 { font-size: 1.625rem; }
      .h3 { font-size: 1.1875rem; }
      .bc--8, .bc--7, .bc--5, .bc--4 { grid-column: span 6; }
    }
    /* ---- the phone: one card a row ------------------------------------------------------------ */
    @media (max-width: 600px) {
      .sec { gap: 18px; padding-block-end: 48px; }
      .h2 { font-size: 1.375rem; }
      .h3 { font-size: 1.125rem; }
      .bento { gap: 12px; }
      .bc, .bc--8, .bc--7, .bc--5, .bc--4 { grid-column: span 12; padding: 20px; border-radius: 14px; gap: 14px; }
      .bc--quote q { font-size: 1.25rem; }
      .row-i { grid-template-columns: 36px minmax(0, 1fr); row-gap: 4px; }
      .row-i .meta { grid-column: 2; }
      .stack a { block-size: 36px; font-size: 0.84375rem; }
    }
  `
})
export class ProfileBento {
  readonly site = inject(SiteStore);

  readonly portfolio = input.required<PublicPortfolio>();
  /** The profile parts the owner shows, in their order - the cards follow the sheet's places. */
  readonly kinds = input.required<readonly SectionKind[]>();
  /** The stack, as Home already reads it for the face being viewed. */
  readonly stack = input<readonly { id: string; name: string; icon: string | null; mark: string | null }[]>([]);

  private has(kind: SectionKind): boolean { return this.kinds().includes(kind); }

  private letters(name: string): string {
    const words = name.replace(/[^\p{L}\p{N} ]/gu, ' ').split(/\s+/).filter(Boolean);
    return (words.length > 1 ? words.slice(0, 3).map(w => w[0]).join('') : (words[0] ?? '').slice(0, 2)).toUpperCase() || '·';
  }

  private month(date: string | null | undefined): string {
    if (!date) return '';
    const d = new Date(date + 'T00:00:00');
    return Number.isNaN(d.getTime()) ? '' : d.toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
  }

  readonly experienceAll = computed(() =>
    this.has('Experience') ? this.portfolio().experience.filter(e => this.site.shows(e.disciplineIds)) : []);
  readonly experienceTotal = computed(() => this.experienceAll().length);
  readonly experience = computed<Row[]>(() => (this.site.language(), this.experienceAll()).slice(0, 3).map((e, i) => ({
    key: 'e' + i, title: e.role, name: e.company,
    line: [e.company, employmentOf(e.type, e.company)].filter(Boolean).join(' · '),
    date: period(e.start, e.end),
    mark: e.logoId ? this.site.media().get(e.logoId) ?? null : null,
    brand: orgBrand(e.company), letters: orgLetters(e.company)
  })));

  /** Education, certificates and awards in one card: the first of each the owner shows, then the rest up to three. */
  readonly record = computed<Row[]>(() => {
    this.site.language();
    const p = this.portfolio();
    const edu = this.has('Education') ? p.education.filter(e => this.site.shows(e.disciplineIds)).map((e, i) => ({
      key: 'd' + i, title: e.program, name: e.institution, line: e.institution, date: period(e.start, e.end),
      mark: e.logoId ? this.site.media().get(e.logoId) ?? null : null, brand: orgBrand(e.institution), letters: orgLetters(e.institution)
    })) : [];
    const certs = this.has('Certificates') ? p.certificates.filter(c => this.site.shows(c.disciplineIds)).map((c, i) => ({
      key: 'c' + i, title: c.title, name: c.issuer, line: c.issuer, date: this.month(c.issuedOn),
      mark: c.imageId ? this.site.media().get(c.imageId) ?? null : null, brand: orgBrand(c.issuer), letters: orgLetters(c.issuer)
    })) : [];
    const awards = this.has('Awards') ? this.site.facedAwards().map((a, i) => ({
      // "Best Short · Tbilisi Shorts": the issuer after the title, unless the title already says it.
      key: 'a' + i, title: a.issuer && !a.title.toLowerCase().includes(a.issuer.toLowerCase()) ? `${a.title} · ${a.issuer}` : a.title, name: a.issuer,
      line: [a.note, a.workTitle ? copy('for {title}', this.site.language() ?? 'en', { title: a.workTitle }) : null].filter(Boolean).join(' · '),
      date: this.month(a.receivedOn), mark: null, brand: orgBrand(a.issuer), letters: orgLetters(a.issuer)
    })) : [];
    const first = [edu[0], certs[0], awards[0]].filter(Boolean) as Row[];
    const rest = [...edu.slice(1), ...certs.slice(1), ...awards.slice(1)];
    return [...first, ...rest].slice(0, 3);
  });

  /** "Education, certificates & awards" - only the parts the card holds. */
  readonly recordTitle = computed(() => {
    const keys = new Set(this.record().map(r => r.key[0]));
    const parts = [keys.has('d') ? 'Education' : null, keys.has('c') ? 'certificates' : null, keys.has('a') ? 'awards' : null].filter(Boolean) as string[];
    const words = parts.map((w, i) => i === 0 ? w.charAt(0).toUpperCase() + w.slice(1) : w);
    return words.length > 2 ? `${words.slice(0, -1).join(', ')} & ${words[words.length - 1]}` : words.join(' & ');
  });

  readonly languages = computed(() => {
    this.site.language();
    return this.has('Languages') ? this.portfolio().languages.map(l => ({ name: l.name, level: label(PROFICIENCY, l.proficiency) })) : [];
  });

  readonly referenceCount = computed(() => this.site.testimonials().filter(f => !!f.body).length);

  /** The first reference in the owner's order: who, their role, and the piece it is about. */
  readonly reference = computed(() => {
    if (!this.has('Testimonials')) return null;
    const f = this.site.testimonials().find(x => !!x.body);
    if (!f) return null;
    const piece = f.workItemId ? this.site.work().find(w => w.id === f.workItemId)?.title : null;
    const role = [f.authorContext, piece ? copy('about {title}', this.site.language() ?? 'en', { title: piece }) : null].filter(Boolean).join(' · ');
    return { body: f.body, name: f.authorName, role, initials: this.letters(f.authorName) };
  });
}
