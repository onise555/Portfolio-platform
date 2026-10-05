import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { ChipOption, ChipPicker } from '../../shared/chip-picker';
import { FACET_STYLES } from './facet-styles';
import { CodeFacet, FACET_LIMITS, Technology, checkedOf, numberOf, textOf, valueOf } from './facets-api';

/**
 * The software facet: the stack, picked from the vocabulary by mark and name; the three
 * addresses; the team and the owner's part in it; and the repository's numbers, which are
 * optional as a group - a private repository has none to show.
 *
 * The team rule is the domain's: past a team of one the role is required, because silence
 * reads as solo. The form says so beside the field rather than waiting for the refusal.
 */
@Component({
  selector: 'folio-code-facet-form',
  imports: [ChipPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES,
  template: `
    <div class="field">
      <span class="field__label">Stack <em>at least one, at most {{ limits.techStack }}; the order you choose is the order shown</em></span>
      <folio-chip-picker [options]="techOptions()" [value]="value().technologyIds" [marks]="true" [max]="limits.techStack"
        label="Technologies" empty="No technology yet." (changed)="patch({ technologyIds: $event })" />
    </div>
    <div class="row row--3">
      <label class="field"><span class="field__label">Repository</span>
        <input class="input" type="url" [value]="value().repositoryUrl ?? ''" (change)="patch({ repositoryUrl: text($event) })" placeholder="https://github.com/…" /></label>
      <label class="field"><span class="field__label">Live</span>
        <input class="input" type="url" [value]="value().liveUrl ?? ''" (change)="patch({ liveUrl: text($event) })" /></label>
      <label class="field"><span class="field__label">Package</span>
        <input class="input" type="url" [value]="value().packageUrl ?? ''" (change)="patch({ packageUrl: text($event) })" placeholder="NuGet, npm" /></label>
    </div>
    <div class="row row--2">
      <label class="field"><span class="field__label">Team size <em>1 to 500; empty says nothing</em></span>
        <input class="input" type="number" min="1" max="500" [value]="value().teamSize ?? ''" (change)="patch({ teamSize: num($event) })" /></label>
      <label class="field"><span class="field__label">Your role <em>{{ roleNeeded() ? 'required for a team' : 'up to ' + limits.role + ' characters' }}</em></span>
        <input class="input" [attr.maxlength]="limits.role" [value]="value().myRole ?? ''" (change)="patch({ myRole: text($event) })" /></label>
    </div>

    <label class="check"><input type="checkbox" [checked]="!!value().stats" (change)="toggleStats(checked($event))" /> Show the repository’s numbers</label>
    @if (value().stats; as s) {
      <div class="row--4">
        <label class="field"><span class="field__label">Stars</span><input class="input" type="number" min="0" [value]="s.stars" (change)="stat('stars', num($event) ?? 0)" /></label>
        <label class="field"><span class="field__label">Forks</span><input class="input" type="number" min="0" [value]="s.forks" (change)="stat('forks', num($event) ?? 0)" /></label>
        <label class="field"><span class="field__label">Tests</span><input class="input" type="number" min="0" [value]="s.testCount ?? ''" (change)="stat('testCount', num($event))" /></label>
        <label class="field"><span class="field__label">Guardrails</span><input class="input" type="number" min="0" [value]="s.guardrailCount ?? ''" (change)="stat('guardrailCount', num($event))" /></label>
      </div>
      <div class="row row--2">
        <label class="field"><span class="field__label">Main language</span><input class="input" [value]="s.primaryLanguage ?? ''" (change)="stat('primaryLanguage', text($event))" /></label>
        <label class="field"><span class="field__label">Last commit</span><input class="input" type="date" [value]="s.lastCommit ?? ''" (change)="stat('lastCommit', raw($event) || null)" /></label>
      </div>
    }
  `
})
export class CodeFacetForm {
  readonly value = input.required<CodeFacet>();
  readonly technologies = input.required<Technology[]>();
  readonly changed = output<CodeFacet>();

  readonly limits = FACET_LIMITS.code;
  readonly text = textOf;
  readonly num = numberOf;
  readonly raw = valueOf;
  readonly checked = checkedOf;

  readonly techOptions = computed<ChipOption[]>(() => this.technologies().map(t => ({ id: t.id, name: t.name, icon: t.icon ?? null, note: t.category })));
  readonly roleNeeded = computed(() => (this.value().teamSize ?? 0) > 1);

  patch(change: Partial<CodeFacet>): void { this.changed.emit({ ...this.value(), ...change }); }

  toggleStats(on: boolean): void {
    this.patch({ stats: on ? { stars: 0, forks: 0, primaryLanguage: null, lastCommit: null, testCount: null, guardrailCount: null } : null });
  }

  stat(key: keyof NonNullable<CodeFacet['stats']>, v: string | number | null): void {
    const s = this.value().stats;
    if (s) this.patch({ stats: { ...s, [key]: v } });
  }
}
