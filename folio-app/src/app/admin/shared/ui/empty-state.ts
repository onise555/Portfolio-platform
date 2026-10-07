import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Icon, IconName } from 'design';

/**
 * What a list says when there is nothing in it: a mark in a small tile, one title, one line that
 * says what the thing is, and the button for the first step (projected).
 *
 * ```html
 * <folio-admin-empty icon="folder" title="No work yet" line="A piece is a project, a film or a game - start with one.">
 *   <a class="button" routerLink="/admin/work/new">New piece</a>
 * </folio-admin-empty>
 * ```
 */
@Component({
  selector: 'folio-admin-empty',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="empty__mark" aria-hidden="true"><folio-icon [name]="icon()" /></span>
    <div class="empty__words">
      <p class="empty__title">{{ title() }}</p>
      @if (line(); as l) { <p class="empty__line">{{ l }}</p> }
    </div>
    <div class="empty__act"><ng-content /></div>
  `,
  styles: `
    :host {
      display: grid; justify-items: start; gap: var(--folio-space-3);
      padding: var(--folio-space-5) var(--folio-space-4);
      border: 1px dashed var(--folio-border); border-radius: 10px;
    }
    .empty__mark {
      display: inline-grid; place-items: center; inline-size: 44px; block-size: 44px;
      border-radius: var(--folio-radius-control, 8px); background: var(--folio-raised);
      color: var(--folio-text-muted); font-size: 20px;
    }
    .empty__words { display: grid; gap: 4px; }
    .empty__title { margin: 0; font-size: var(--folio-step-1); font-weight: 600; line-height: 1.25; color: var(--folio-text-title); }
    .empty__line { margin: 0; max-inline-size: 52ch; color: var(--folio-text-muted); font-size: 0.9375rem; line-height: 1.5; }
    .empty__act:empty { display: none; }
    .empty__act { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
  `
})
export class EmptyState {
  readonly icon = input<IconName>('inbox');
  readonly title = input.required<string>();
  readonly line = input<string | null>(null);
}
