import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { ApiProblem } from '../../core/api/models';

/**
 * The two states every page has before it has content - FRONTEND-DESIGN §18 control 3.
 * Loading says so without a spinner; a problem says what the server said, by its code, so
 * "portfolio.not_found" reads as a sentence and not as a status.
 */
@Component({
  selector: 'folio-page-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (problem(); as p) {
      <div class="state state--problem" role="alert">
        <h1 class="state__title">{{ headline(p) }}</h1>
        <p class="state__detail">{{ p.detail ?? p.title }}</p>
      </div>
    } @else {
      <p class="state state--loading" aria-busy="true">{{ loading() }}</p>
    }
  `,
  styles: `
    .state { padding-block: var(--folio-space-7); color: var(--folio-text-muted); }
    .state__title { font-size: var(--folio-step-3); color: var(--folio-text); margin-block-end: var(--folio-space-3); }
    .state__detail { margin: 0; }
  `
})
export class PageState {
  readonly problem = input<ApiProblem | null>(null);
  readonly loading = input('Loading…');

  headline(p: ApiProblem): string {
    switch (p.code) {
      case 'portfolio.not_found': return 'Nothing here yet.';
      case 'work.not_found': return 'No such piece of work.';
      case 'page.not_found': return 'No such page.';
      case 'thread.not_found': return 'No such throughline.';
      case 'network.unavailable': return 'The site could not be reached.';
      default: return 'Something went wrong.';
    }
  }
}
