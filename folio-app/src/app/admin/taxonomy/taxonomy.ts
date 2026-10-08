import { ChangeDetectionStrategy, Component, computed, inject, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { TaxonomyTable } from './taxonomy-table';
import { KIND_KEYS, KindKey } from './taxonomy-kinds';
import { unsavedGuard } from '../shared/unsaved';

const TAB_LABELS: Record<KindKey, string> = {
  technologies: 'Technologies', tools: 'Tools', tags: 'Tags', disciplines: 'Practices'
};

/**
 * The words the site files work under: technologies, tools, tags and practices, one tab each.
 * They are shared by every piece and every portfolio on the instance, so a correction here is a
 * correction everywhere, and an entry still in use cannot be deleted until the pieces that name it
 * let go of it - or it is merged into another.
 *
 * The open tab lives in the address (`?tab=tools`), so a reload, the back button and a link sent
 * to oneself all land on the same list. Each tab reads its list when it is opened, not before.
 * A form with changes open in a tab asks before another tab, or another screen, replaces it.
 */
@Component({
  selector: 'folio-admin-taxonomy',
  imports: [RouterLink, TaxonomyTable],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Tags &amp; categories</h1>
          <p class="screen__lead">One vocabulary for the whole site. Renaming an entry renames it on every piece that uses it.</p>
        </div>
      </header>

      <nav class="tabs" aria-label="Vocabularies">
        @for (k of kinds; track k) {
          <a class="tabs__tab" routerLink="." [queryParams]="{ tab: k }" [class.tabs__tab--on]="k === tab()"
             [attr.aria-current]="k === tab() ? 'page' : null" (click)="go($event, k)">{{ labels[k] }}</a>
        }
      </nav>

      @switch (tab()) {
        @case ('technologies') { <folio-taxonomy-table kind="technologies" /> }
        @case ('tools') { <folio-taxonomy-table kind="tools" /> }
        @case ('tags') { <folio-taxonomy-table kind="tags" /> }
        @case ('disciplines') { <folio-taxonomy-table kind="disciplines" /> }
      }
    </div>
  `,
  styles: `
    .tabs { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .tabs__tab {
      padding: var(--folio-space-2) var(--folio-space-3);
      margin-block-end: -1px;
      border-block-end: 2px solid transparent;
      color: var(--folio-text-muted);
      text-decoration: none;
      font-size: var(--folio-step--1);
      font-weight: 500;
      white-space: nowrap;
    }
    .tabs__tab:hover { color: var(--folio-text); }
    .tabs__tab--on { color: var(--folio-text); border-block-end-color: var(--folio-text); }
    .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
  `
})
export class Taxonomy {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly table = viewChild(TaxonomyTable);

  readonly kinds = KIND_KEYS;
  readonly labels = TAB_LABELS;

  private readonly param = toSignal(this.route.queryParamMap.pipe(map(p => p.get('tab'))), { initialValue: null });
  readonly tab = computed<KindKey>(() => {
    const t = this.param();
    return (KIND_KEYS as readonly string[]).includes(t ?? '') ? (t as KindKey) : 'technologies';
  });

  private readonly guard = unsavedGuard(() => !!this.table()?.dirty(), 'the changes in the open form');
  askLeave() { return this.guard.ask(); }

  /** A tab change stays on this route, so the route's guard does not see it: ask here. */
  async go(e: MouseEvent, k: KindKey): Promise<void> {
    if (k === this.tab() || !this.table()?.dirty()) return;
    e.preventDefault();
    if (await this.guard.confirmDiscard()) await this.router.navigate([], { relativeTo: this.route, queryParams: { tab: k } });
  }
}
