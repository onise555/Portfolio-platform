import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PortfolioSection, Skill } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SECTION_TITLES, SKILL_LEVEL, SKILL_TIER, label, SECTION_ICONS } from './labels';
import { Brand, Icon } from 'design';

/**
 * `SectionKind.Skills`. Every field of `SkillDto`: the name, the tier, the level, the note,
 * the evidence as links to the work that proves it, and the disciplines as labels. On Home,
 * the skills in columns by practice - Backend, Frontend, Game, Film - the core ones first; on
 * About, both tiers in full.
 *
 * §7: the lens decides order and emphasis. An engineer sees the stack sorted by level; a
 * recruiter and a client see the owner's own order, which is the tier.
 */
@Component({
  selector: 'folio-skills-section',
  imports: [RouterLink, Icon, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'groups().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      @if (teaser()) {
        <dl class="skills__lines spec-items">
          @for (col of columns(); track col.name) {
            <div class="skills__line">
              <dt>{{ col.name }}</dt>
              <dd>
                @for (s of col.skills; track s.technologyId) {
                  <span class="skills__chip" [class.skills__chip--core]="s.tier === 'Primary'">
                    <folio-brand [icon]="tech(s)?.icon ?? null" [name]="s.technologyName ?? ''" />{{ s.technologyName }}
                  </span>
                }
              </dd>
            </div>
          } @empty {
            <p class="section__empty">No skills listed yet.</p>
          }
        </dl>
        @if (skills().length > 0) {
          <a class="section__more" routerLink="/about" queryParamsHandling="preserve" fragment="section-{{ section().key }}">All skills</a>
        }
      } @else {
        <!-- About: the skills by practice, one line each - the name, how well, and the piece
             that proves it. Core skills carry the word; nothing is a bar or a percentage. -->
        @for (g of groups(); track g.name) {
          <h3 class="skills__group">{{ g.name }}</h3>
          <ul class="skills__list spec-items">
            @for (s of g.skills; track s.technologyId) {
              <li class="skills__item">
                <span class="skills__name">
                  @if (tech(s)?.websiteUrl; as site) {
                    <a class="skills__mark" [href]="site" rel="noopener" target="_blank"><folio-brand [icon]="tech(s)?.icon ?? null" [name]="s.technologyName ?? ''" /></a>
                  } @else {
                    <folio-brand class="skills__mark" [icon]="tech(s)?.icon ?? null" [name]="s.technologyName ?? ''" />
                  }
                  <span class="skills__word">
                    {{ s.technologyName }}
                    @if (s.tier === 'Primary') { <span class="skills__core">Core</span> }
                  </span>
                </span>
                <span class="skills__level">{{ level(s) }}</span>
                <span class="skills__proof">
                  @if (s.evidenceWork?.length) {
                    @for (w of s.evidenceWork; track w.id; let last = $last) {
                      <a [routerLink]="['/work', w.slug]">{{ w.title }}</a>{{ last ? '' : ', ' }}
                    }
                  }
                </span>
                @if (s.note) {
                  <p class="skills__note">{{ s.note }}</p>
                }
              </li>
            }
          </ul>
        } @empty {
          <p class="section__empty">No skills listed yet.</p>
        }
      }
    </div>
  `,
  styles: `
    /* About: a practice, then its skills as tiles on a grid - the mark, the name, how well,
       and what proves it. No rules between them; the tile's edge is the line. */
    .skills__group {
      font-family: var(--folio-font-text);
      font-size: var(--folio-step--1);
      font-weight: 500;
      color: var(--folio-text-muted);
      margin: 0 0 var(--folio-space-2);
    }
    .skills__list {
      list-style: none;
      margin: 0 0 var(--folio-space-4);
      padding: 0;
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(12.5rem, 100%), 1fr));
      gap: var(--folio-space-2);
    }
    .skills__list:last-child { margin-block-end: 0; }
    .skills__item {
      display: grid;
      grid-template-columns: 32px minmax(0, 1fr);
      grid-template-areas: 'mark name' 'mark level' 'proof proof' 'note note';
      column-gap: var(--folio-space-2);
      row-gap: 1px;
      align-items: center;
      padding: var(--folio-space-2) var(--folio-space-3);
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
    }
    .skills__name { display: contents; }
    .skills__mark { --brand-size: 32px; grid-area: mark; align-self: center; text-decoration: none; display: inline-grid; }
    a.skills__mark:hover folio-brand { border-color: var(--folio-text); }
    .skills__word { grid-area: name; font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step--1); line-height: 1.2; }
    .skills__core {
      margin-inline-start: 0.5em;
      font-family: var(--folio-font-text);
      font-size: var(--folio-step--1);
      font-weight: 500;
      color: var(--folio-accent);
      vertical-align: 0.05em;
    }
    .skills__level { grid-area: level; color: var(--folio-text-muted); font-size: var(--folio-step--1); line-height: 1.2; }
    .skills__proof { grid-area: proof; margin-block-start: var(--folio-space-1); padding-block-start: var(--folio-space-1); border-block-start: 1px solid var(--folio-border); color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .skills__proof:empty { display: none; }
    .skills__proof a { color: var(--folio-text); }
    .skills__note { grid-area: note; margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }

    /* Home: one line per practice - the practice, then its names; the core ones in ink. */
    .skills__lines { display: grid; gap: var(--folio-space-2); margin: 0; }
    .skills__line {
      display: grid;
      grid-template-columns: 7rem minmax(0, 1fr);
      gap: var(--folio-space-3);
      padding-block: var(--folio-space-2);
      border-block-end: 1px solid var(--folio-border);
    }
    .skills__line dt { color: var(--folio-text-muted); font-size: var(--folio-step--1); padding-block-start: 0.5em; }
    .skills__line dd { margin: 0; display: flex; flex-wrap: wrap; gap: var(--folio-space-1); }
    /* Home: each skill a small chip with its mark; the core ones in ink, the rest muted. */
    .skills__chip {
      display: inline-flex; align-items: center; gap: 0.4em;
      --brand-size: 22px;
      padding: 3px var(--folio-space-2) 3px 3px;
      border: 1px solid var(--folio-border);
      border-radius: 999px;
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
    }
    .skills__chip folio-brand { border-radius: 50%; font-size: 9px; }
    .skills__chip--core { color: var(--folio-text); font-weight: 500; }
  `
})
export class SkillsSection {
  readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly skills = input.required<readonly Skill[]>();
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Skills;
  readonly icon = SECTION_ICONS.Skills;
  readonly teaser = computed(() => this.density() === 'teaser');

  readonly primary = computed(() => this.ordered().filter(s => s.tier === 'Primary'));

  /**
   * About: every skill once, under the first practice it is filed under in the face's order;
   * the ones filed under none close the list as "Also". Core first within a practice, then by
   * level - the owner's order, which `ordered` already is.
   */
  readonly groups = computed(() => {
    const all = this.site.vocabulary()?.disciplines ?? [];
    const face = this.site.disciplineIds();
    const order = face ? face.map(id => all.find(d => d.id === id)).filter((d): d is (typeof all)[number] => !!d) : all;
    const placed = new Set<string>();
    const groups = order.map(d => ({
      name: d.name,
      skills: this.ordered().filter(s => s.disciplineIds?.includes(d.id) && !placed.has(s.technologyId) && placed.add(s.technologyId))
    })).filter(g => g.skills.length > 0);
    const loose = this.ordered().filter(s => !placed.has(s.technologyId));
    if (loose.length > 0) groups.push({ name: groups.length > 0 ? 'General' : 'Skills', skills: loose });
    return groups;
  });

  /**
   * The skills by practice, in the face's order of disciplines - or the vocabulary's when the
   * portfolio has one face. A skill filed under two practices stands in both columns; one
   * filed under none stands in a last column of its own. Five names a column at most.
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

  private readonly ordered = computed(() => {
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

  /** The technology behind the skill, from the vocabulary: its mark and its site. */
  tech(s: Skill) {
    return this.site.vocabulary()?.technologies.find(t => t.id === s.technologyId) ?? null;
  }

  level(s: Skill): string {
    return label(SKILL_LEVEL, s.level);
  }

  disciplines(s: Skill): string[] {
    return this.site.disciplineNames(s.disciplineIds);
  }
}
