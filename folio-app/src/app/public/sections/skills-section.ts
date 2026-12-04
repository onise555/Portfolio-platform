import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PortfolioSection, Skill } from '../../core/api/models';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { SiteStore } from '../../core/site/site';
import { SECTION_TITLES, SKILL_LEVEL, SKILL_TIER, label } from './labels';
import { Brand, Icon } from 'design';
import { TPipe } from '../copy-pipe';

/** How far along a level is, out of five - for the marks beside a skill, never a bar or a percentage. */
const LEVEL_RANK: Record<string, number> = { Learning: 1, Familiar: 2, Proficient: 3, Advanced: 4, Expert: 5 };

/**
 * `SectionKind.Skills`. Every field of `SkillDto`: the name with its real mark in its own colours,
 * the tier, the level, the note, the evidence as links to the work that proves it, and the
 * disciplines. On Home, one line per practice - Backend, Frontend, Game, Film - each a row of
 * chips; on About, the chips grouped by tier (Core, then Also), each with five quiet marks for
 * its level and the word for screen readers, and under each group the pieces that prove them.
 *
 * §7: the lens decides order and emphasis. An engineer sees the stack sorted by level; a
 * recruiter and a client see the owner's own order, which is the tier.
 */
@Component({
  selector: 'folio-skills-section',
  imports: [RouterLink, Icon, Brand, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'ordered().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
    </header>

    <div class="section__body">
      @if (teaser()) {
        <dl class="skills__lines spec-items">
          @for (col of columns(); track col.name) {
            <div class="skills__line">
              <dt>{{ col.name }}</dt>
              <dd>
                @for (s of col.skills; track s.technologyId) {
                  <span class="chip" [class.chip--core]="s.tier === 'Primary'">
                    <folio-brand [icon]="tech(s)?.icon ?? null" [mark]="markOf(s)" [name]="s.technologyName ?? ''" />{{ s.technologyName }}
                  </span>
                }
              </dd>
            </div>
          }
        </dl>
        @if (skills().length > 0) {
          <a class="section__more" routerLink="/about" queryParamsHandling="preserve" fragment="section-{{ section().key }}">{{ 'All skills' | t }} <folio-icon name="arrow" /></a>
        }
      } @else {
        @for (g of tiers(); track g.name) {
          <section class="tier" [attr.aria-label]="g.name">
            @if (tiers().length > 1) { <h3 class="tier__name">{{ g.name }}</h3> }
            <ul class="chips spec-items">
              @for (s of g.skills; track s.technologyId) {
                <li>
                  @if (tech(s)?.websiteUrl; as url) {
                    <a class="chip chip--full" [href]="url" rel="noopener" target="_blank">
                      <folio-brand [icon]="tech(s)?.icon ?? null" [mark]="markOf(s)" [name]="s.technologyName ?? ''" />
                      <span class="chip__name">{{ s.technologyName }}</span>
                      @if (rank(s); as r) { <span class="level" role="img" [attr.aria-label]="level(s)" [attr.title]="level(s)">@for (n of five; track n) {<i [class.on]="n <= r"></i>}</span> }
                    </a>
                  } @else {
                    <span class="chip chip--full">
                      <folio-brand [icon]="tech(s)?.icon ?? null" [mark]="markOf(s)" [name]="s.technologyName ?? ''" />
                      <span class="chip__name">{{ s.technologyName }}</span>
                      @if (rank(s); as r) { <span class="level" role="img" [attr.aria-label]="level(s)" [attr.title]="level(s)">@for (n of five; track n) {<i [class.on]="n <= r"></i>}</span> }
                    </span>
                  }
                </li>
              }
            </ul>
            @if (proven(g.skills).length) {
              <dl class="proof">
                @for (s of proven(g.skills); track s.technologyId) {
                  <div class="proof__line">
                    <dt>{{ s.technologyName }}</dt>
                    <dd>
                      @if (s.evidenceWork?.length) {
                        <span class="proof__work">
                          @for (w of s.evidenceWork; track w.id; let last = $last) {
                            <a [routerLink]="['/work', w.slug]" queryParamsHandling="preserve">{{ w.title }}</a>{{ last ? '' : ', ' }}
                          }
                        </span>
                      }
                      @if (s.note) { <span class="proof__note">{{ s.note }}</span> }
                    </dd>
                  </div>
                }
              </dl>
            }
          </section>
        }
      }
    </div>
  `,
  styles: `
    /* A chip: the brand's own tile and the name; a hairline edge, the small radius. */
    .chip {
      --brand-size: 24px;
      display: inline-flex;
      align-items: center;
      gap: var(--folio-space-2);
      min-block-size: 36px;
      padding: 5px var(--folio-space-3) 5px 5px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-tile);
      background: var(--folio-surface);
      font-size: var(--folio-step--1);
      font-weight: 500;
      color: var(--folio-text);
      text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .chip folio-brand { border-radius: var(--folio-radius-1); }
    a.chip:hover { border-color: var(--folio-control); color: var(--folio-text-title); }
    a.chip:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .chip__name { white-space: nowrap; }

    /* The level: five small marks, the reached ones in ink. Read as a word by a screen reader. */
    .level { display: inline-flex; gap: 3px; margin-inline-start: var(--folio-space-1); }
    .level i { inline-size: 5px; block-size: 5px; border-radius: 50%; background: var(--folio-border); }
    .level i.on { background: var(--folio-text-muted); }

    /* About: a tier, its chips, and the pieces that prove them. */
    .tier { display: grid; gap: var(--folio-space-3); }
    .tier + .tier { margin-block-start: var(--folio-space-5); }
    .tier__name { margin: 0; font-size: var(--folio-step--1); font-weight: 600; color: var(--folio-text-muted); }
    .chips { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); margin: 0; padding: 0; list-style: none; }

    .proof { display: grid; margin: var(--folio-space-2) 0 0; border-block-start: 1px solid var(--folio-border); }
    .proof__line {
      display: grid;
      grid-template-columns: minmax(7rem, 2fr) minmax(0, 5fr);
      gap: var(--folio-space-1) var(--folio-space-3);
      padding-block: var(--folio-space-2);
      border-block-end: 1px solid var(--folio-border);
      font-size: var(--folio-step--1);
    }
    @media (max-width: 599px) { .proof__line { grid-template-columns: minmax(0, 1fr); } }
    .proof__line dt { font-weight: 600; color: var(--folio-text-title); }
    .proof__line dd { margin: 0; display: grid; gap: 2px; color: var(--folio-text-muted); }
    .proof__work a { color: var(--folio-text); font-weight: 600; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .proof__work a:hover { color: var(--folio-accent); }

    /* Home: one line per practice - the practice, then its chips; the core ones in ink. */
    .skills__lines { display: grid; margin: 0; border-block-start: 1px solid var(--folio-border); }
    .skills__line {
      display: grid;
      grid-template-columns: 7rem minmax(0, 1fr);
      gap: var(--folio-space-2) var(--folio-space-3);
      padding-block: var(--folio-space-3);
      border-block-end: 1px solid var(--folio-border);
    }
    @media (max-width: 599px) { .skills__line { grid-template-columns: minmax(0, 1fr); } }
    .skills__line dt { color: var(--folio-text-muted); font-size: var(--folio-step--1); padding-block-start: 0.5em; }
    .skills__line dd { margin: 0; display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .skills__line .chip { color: var(--folio-text-muted); }
    .skills__line .chip--core { color: var(--folio-text-title); }
  `
})
export class SkillsSection {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);

  readonly section = input.required<PortfolioSection>();
  readonly skills = input.required<readonly Skill[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Skills;
  readonly teaser = computed(() => this.density() === 'teaser');
  readonly five = [1, 2, 3, 4, 5];

  /** About: the core skills, then the rest - each in the lens's order, which `ordered` already is. */
  readonly tiers = computed(() => {
    const core = this.ordered().filter(s => s.tier === 'Primary');
    const also = this.ordered().filter(s => s.tier !== 'Primary');
    return [
      { name: label(SKILL_TIER, 'Primary'), skills: core },
      { name: label(SKILL_TIER, 'Secondary'), skills: also }
    ].filter(g => g.skills.length > 0);
  });

  /**
   * The skills by practice, in the face's order of disciplines - or the vocabulary's when the
   * portfolio has one face. A skill filed under two practices stands in both lines; one filed
   * under none stands in a last line of its own. Five names a line at most.
   */
  readonly columns = computed(() => {
    const all = this.site.vocabulary()?.disciplines ?? [];
    const face = this.site.disciplineIds();
    const order = face ? face.map(id => all.find(d => d.id === id)).filter((d): d is (typeof all)[number] => !!d) : all;
    const skills = this.ordered();
    const columns = order
      .map(d => ({ name: d.name, skills: skills.filter(s => s.disciplineIds?.includes(d.id)).slice(0, 5) }))
      .filter(c => c.skills.length > 0);
    const loose = skills.filter(s => !s.disciplineIds || s.disciplineIds.length === 0).slice(0, 5);
    if (loose.length > 0) columns.push({ name: columns.length > 0 ? 'General' : 'Skills', skills: loose });
    return columns;
  });

  readonly ordered = computed(() => {
    const skills = this.skills().filter(s => this.site.shows(s.disciplineIds));
    const rank = ['Expert', 'Advanced', 'Proficient', 'Familiar', 'Learning'];
    if (this.site.lens() === 'Engineer') {
      skills.sort((a, b) => rank.indexOf(a.level ?? '') - rank.indexOf(b.level ?? ''));
    } else {
      // The owner's order: core before the rest, then by level within a tier.
      skills.sort((a, b) =>
        Number(b.tier === 'Primary') - Number(a.tier === 'Primary')
        || rank.indexOf(a.level ?? '') - rank.indexOf(b.level ?? ''));
    }
    return skills;
  });

  /** The skills in a group with something to show for themselves: a piece of work or a note. */
  proven(skills: readonly Skill[]): Skill[] {
    return skills.filter(s => (s.evidenceWork?.length ?? 0) > 0 || !!s.note);
  }

  /** The technology behind the skill, from the vocabulary: its mark and its site. */
  /** The technology's own mark as a full address, else null and the icon key stands. */
  markOf(s: Skill): string | null {
    const url = this.tech(s)?.markUrl;
    return url ? this.api.mediaUrl(url) : null;
  }

  tech(s: Skill) {
    return this.site.vocabulary()?.technologies.find(t => t.id === s.technologyId) ?? null;
  }

  level(s: Skill): string {
    return label(SKILL_LEVEL, s.level);
  }

  rank(s: Skill): number {
    return LEVEL_RANK[s.level ?? ''] ?? 0;
  }

  disciplines(s: Skill): string[] {
    return this.site.disciplineNames(s.disciplineIds);
  }
}
