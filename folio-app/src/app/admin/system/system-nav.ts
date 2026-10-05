import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

/** The strip between the System screens, the way the history screens have theirs. */
@Component({
  selector: 'folio-system-nav',
  imports: [RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="tabs" aria-label="System">
      @for (t of tabs; track t.path) {
        <a [routerLink]="'/admin/system/' + t.path" routerLinkActive="on" ariaCurrentWhenActive="page">{{ t.label }}</a>
      }
    </nav>
  `,
  styles: `
    .tabs { display: flex; flex-wrap: wrap; gap: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); padding-block-end: var(--folio-space-2); }
    .tabs a { display: inline-flex; align-items: center; min-block-size: 36px; padding: 0 var(--folio-space-3); border-radius: var(--folio-radius-2); text-decoration: none; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .tabs a:hover { color: var(--folio-text); }
    .tabs a:focus-visible { outline: 2px solid var(--folio-accent); }
    .tabs a.on { background: color-mix(in oklab, var(--folio-text) 8%, transparent); color: var(--folio-text); font-weight: 500; }
  `
})
export class SystemNav {
  readonly tabs = [
    { path: 'integrations', label: 'Integrations' },
    { path: 'audit', label: 'Audit log' },
    { path: 'outbox', label: 'Outbox' },
    { path: 'errors', label: 'Error codes' },
    { path: 'schema', label: 'Composition schema' },
    { path: 'architecture', label: 'Architecture' }
  ];
}
