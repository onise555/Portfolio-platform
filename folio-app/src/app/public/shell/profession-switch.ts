import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { SiteStore } from '../../core/site/site';

/**
 * The one control the site is built around: which face of the portfolio this is.
 *
 * "Fullstack developer", "Game developer", "Film director" - the owner's professions, in the
 * owner's order, one pressed. Choosing one changes the address (`?as=game`), so the choice is a
 * link and the back button undoes it, and every section narrows to that face's disciplines.
 * Not rendered when the owner defined no professions: then the portfolio has one face.
 */
@Component({
  selector: 'folio-profession-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.professions().length > 1) {
      <div class="faces" role="group" [attr.aria-label]="label()">
        @for (p of site.professions(); track p.slug) {
          <button
            type="button"
            class="faces__option"
            [class.faces__option--active]="site.profession()?.slug === p.slug"
            [attr.aria-pressed]="site.profession()?.slug === p.slug"
            (click)="site.chooseProfession(p.slug)">
            {{ short() ? shortTitle(p.title) : p.title }}
          </button>
        }
      </div>
    }
  `,
  styles: `
    .faces {
      display: inline-flex;
      flex-wrap: wrap;
      gap: 2px;
      padding: 2px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      background: color-mix(in oklab, var(--folio-surface) 60%, transparent);
    }

    .faces__option {
      font-size: var(--folio-step--1);
      letter-spacing: 0.04em;
      padding: var(--folio-space-1) var(--folio-space-3);
      background: transparent;
      color: var(--folio-text-muted);
      border: 0;
      border-radius: calc(var(--folio-radius-2) - 2px);
      cursor: pointer;
      white-space: nowrap;
      transition:
        color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease);
    }

    .faces__option:hover { color: var(--folio-text); }
    /* The pressed one keeps paper-on-ink under the pointer too: :hover outranks a class. */
    .faces__option--active, .faces__option--active:hover { color: var(--folio-bg); background: var(--folio-text); }
  `
})
export class ProfessionSwitch {
  readonly site = inject(SiteStore);
  readonly label = input('Show me as');
  /** In the header the first word is enough: "Fullstack", "Game", "Film". */
  readonly short = input(false);

  shortTitle(title: string): string {
    return title.split(/[\s,]+/)[0];
  }
}
