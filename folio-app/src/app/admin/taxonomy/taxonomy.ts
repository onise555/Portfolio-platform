import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { TaxonomyApi } from './taxonomy-api';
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
          <p class="screen__lead">The words everything else points at, one vocabulary for the whole site. Renaming an entry renames it everywhere; nothing is deleted while it is used, so merge it into another instead.</p>
        </div>
      </header>

      <nav class="tabs" aria-label="Vocabularies">
        @for (k of kinds; track k) {
          <a class="tabs__tab" routerLink="." [queryParams]="{ tab: k }" [class.tabs__tab--on]="k === tab()"
             [attr.aria-current]="k === tab() ? 'page' : null" (click)="go($event, k)">{{ labels[k] }}@if (sizes()[k] !== undefined) { <small>{{ sizes()[k] }}</small> }</a>
        }
      </nav>

      @switch (tab()) {
        @case ('technologies') { <folio-taxonomy-table kind="technologies" (sized)="size('technologies', $event)" /> }
        @case ('tools') { <folio-taxonomy-table kind="tools" (sized)="size('tools', $event)" /> }
        @case ('tags') { <folio-taxonomy-table kind="tags" (sized)="size('tags', $event)" /> }
        @case ('disciplines') { <folio-taxonomy-table kind="disciplines" (sized)="size('disciplines', $event)" /> }
      }
    </div>
  `,
  styles: `
    .tabs { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .tabs__tab {
      position: relative;
      display: inline-flex; align-items: center; gap: 6px;
      padding: var(--folio-space-2) var(--folio-space-3);
      margin-block-end: -1px;
      border-block-end: 2px solid transparent;
      color: var(--folio-text-muted);
      text-decoration: none;
      font-size: var(--folio-step--1);
      font-weight: 500;
      white-space: nowrap;
    }
    /* Drawn about 40 high on the hairline, pressed at 44 centred on it: the 2px underline lies
       outside the padding box an inset is read against, so the area's end reaches 2px further. */
    .tabs__tab::before { content: ""; position: absolute; inset-inline: 0;
      inset-block-start: min(0px, calc((100% - 42px) / 2)); inset-block-end: min(-2px, calc((100% - 42px) / 2 - 2px)); }
    .tabs__tab small { font-family: var(--folio-font-mono); font-size: 11px; font-variant-numeric: tabular-nums; color: var(--folio-text-faint); }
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

  /** How many entries each vocabulary holds, for its tab; the open tab's table keeps its own number fresh. */
  readonly sizes = signal<Partial<Record<KindKey, number>>>({});
  private readonly api = inject(TaxonomyApi);

  constructor() {
    const lists: Record<KindKey, () => Promise<unknown[]>> = {
      technologies: () => firstValueFrom(this.api.technologies()),
      tools: () => firstValueFrom(this.api.tools()),
      tags: () => firstValueFrom(this.api.tags()),
      disciplines: () => firstValueFrom(this.api.disciplines())
    };
    for (const k of KIND_KEYS) {
      lists[k]().then(list => this.size(k, list.length), () => { /* the tab stays without a number */ });
    }
  }

  size(k: KindKey, n: number): void {
    this.sizes.update(s => ({ ...s, [k]: n }));
  }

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
