import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PortfolioSection, Skill } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SECTION_TITLES, SKILL_LEVEL, SKILL_TIER, label, SECTION_ICONS } from './labels';
import { Icon } from 'design';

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
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.section--teaser]': 'teaser()', '[class.section--empty]': 'tiers().length === 0 && !!site.profession()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      @if (teaser()) {
        <dl class="skills__lines">
          @for (col of columns(); track col.name) {
            <div class="skills__line">
              <dt>{{ col.name }}</dt>
              <dd>
                @for (s of col.skills; track s.technologyId; let last = $last) {
                  <span [class.skills__name--core]="s.tier === 'Primary'">{{ s.technologyName }}</span>{{ last ? '' : ', ' }}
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
        @for (tier of tiers(); track tier.name) {
          <h3 class="skills__tier">{{ tier.label }}</h3>
          <ul class="rows">
            @for (s of tier.skills; track s.technologyId) {
              <li class="row skills__row">
                <p class="row__title">{{ s.technologyName }}</p>
                <p class="meta">
                  <span>{{ level(s) }}</span>
                  @for (d of disciplines(s); track d) {
                    <span>{{ d }}</span>
                  }
                </p>
                @if (s.note) {
                  <p class="row__text">{{ s.note }}</p>
                }
                @if (s.evidenceWork?.length) {
                  <p class="skills__evidence">
                    Proved in
                    @for (w of s.evidenceWork; track w.id; let last = $last) {
                      <a [routerLink]="['/work', w.slug]">{{ w.title }}</a>{{ last ? '' : ', ' }}
                    }
                  </p>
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
    .skills__tier {
      font-family: var(--folio-font-text);
      font-size: var(--folio-step--1);
      font-weight: 500;
      color: var(--folio-text-muted);
      margin: 0 0 var(--folio-space-3);
    }
    .skills__tier + .rows { margin-block-end: var(--folio-space-5); }
    .skills__row { grid-template-columns: minmax(0, 1fr); }
    .skills__evidence { margin: var(--folio-space-1) 0 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }

    /* Home: one line per practice - the practice, then its names; the core ones in ink. */
    .skills__lines { display: grid; gap: var(--folio-space-2); margin: 0; }
    .skills__line {
      display: grid;
      grid-template-columns: 7rem minmax(0, 1fr);
      gap: var(--folio-space-3);
      padding-block: var(--folio-space-2);
      border-block-end: 1px solid var(--folio-border);
    }
    .skills__line dt { color: var(--folio-text-muted); font-size: var(--folio-step--1); padding-block-start: 0.15em; }
    .skills__line dd { margin: 0; color: var(--folio-text-muted); }
    .skills__line .skills__name--core { color: var(--folio-text); font-weight: 500; }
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

  readonly tiers = computed(() =>
    (['Primary', 'Secondary'] as const)
      .map(name => ({ name, label: label(SKILL_TIER, name), skills: this.ordered().filter(s => s.tier === name) }))
      .filter(t => t.skills.length > 0)
  );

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
    if (loose.length > 0) columns.push({ name: columns.length > 0 ? 'Also' : 'Skills', skills: loose });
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

  level(s: Skill): string {
    return label(SKILL_LEVEL, s.level);
  }

  disciplines(s: Skill): string[] {
    return this.site.disciplineNames(s.disciplineIds);
  }
}
