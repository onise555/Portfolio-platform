import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiProblem } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';

/** The shape a page's content will take, drawn as quiet blocks while it is on its way. */
export type PageShape = 'home' | 'grid' | 'study' | 'list' | 'text' | 'sheet';

/**
 * The two states every page has before it has content - FRONTEND-DESIGN §18 control 3.
 *
 * Loading is the page's own outline in quiet blocks - the hero and a row of cards on Home, a grid
 * on the index, the title, the picture and the column on a case study - so nothing jumps when the
 * words arrive, and a screen reader hears one line saying what is coming. A problem says what went
 * wrong in a sentence (the API's, or the one `PortfolioApi` wrote for a status that had none),
 * offers to try again, and gives three ways onward so a reader is never left at a dead end.
 */
@Component({
  selector: 'folio-page-state',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (problem(); as p) {
      <div class="state state--problem" role="alert">
        <h1 class="state__title">{{ headline(p) }}</h1>
        <p class="state__detail">{{ detail(p) }}</p>
        <p class="state__actions">
          <button type="button" class="folio-button folio-button--primary" (click)="again()">Try again</button>
        </p>
        <nav class="state__onward" aria-label="Onward">
          <a routerLink="/" [queryParams]="site.carried()">Home</a>
          <a routerLink="/work" [queryParams]="site.carried()">The work</a>
          <a routerLink="/contact" [queryParams]="site.carried()">Contact</a>
        </nav>
      </div>
    } @else {
      <div [class]="'skeleton skeleton--' + shape()" aria-busy="true">
        <p class="sr" role="status">{{ loading() }}</p>
        @switch (shape()) {
          @case ('home') {
            <div class="sk sk--name"></div>
            <div class="sk sk--line sk--w60"></div>
            <div class="sk sk--line sk--w40"></div>
            <div class="sk-row"><div class="sk sk--button"></div><div class="sk sk--button"></div></div>
            <div class="sk-grid sk-grid--lead"><div class="sk sk--card"></div><div class="sk sk--card"></div><div class="sk sk--card"></div></div>
          }
          @case ('grid') {
            <div class="sk sk--title"></div>
            <div class="sk-row"><div class="sk sk--chip"></div><div class="sk sk--chip"></div><div class="sk sk--chip"></div></div>
            <div class="sk-grid">
              @for (n of six; track n) { <div class="sk-card"><div class="sk sk--cover"></div><div class="sk sk--line sk--w60"></div><div class="sk sk--line sk--w80"></div></div> }
            </div>
          }
          @case ('study') {
            <div class="sk sk--line sk--w30"></div>
            <div class="sk sk--title"></div>
            <div class="sk sk--line sk--w60"></div>
            <div class="sk sk--hero"></div>
            <div class="sk-split">
              <div class="sk-col">@for (n of six; track n) { <div class="sk sk--line" [class.sk--w80]="n % 3 === 2"></div> }</div>
              <div class="sk-col"><div class="sk sk--line sk--w40"></div><div class="sk sk--line sk--w60"></div><div class="sk sk--line sk--w40"></div></div>
            </div>
          }
          @case ('list') {
            <div class="sk sk--title"></div>
            @for (n of three; track n) { <div class="sk-col sk-col--item"><div class="sk sk--line sk--w40"></div><div class="sk sk--line sk--w80"></div><div class="sk sk--line sk--w60"></div></div> }
          }
          @case ('sheet') {
            <div class="sk sk--sheet"></div>
          }
          @default {
            <div class="sk sk--title"></div>
            @for (n of six; track n) { <div class="sk sk--line" [class.sk--w60]="n === 5"></div> }
          }
        }
      </div>
    }
  `,
  styles: `
    .state { padding-block: var(--folio-space-7); color: var(--folio-text-muted); display: grid; gap: var(--folio-space-3); max-inline-size: 52ch; }
    .state__title { font-size: var(--folio-step-3); color: var(--folio-text); }
    .state__detail, .state__actions { margin: 0; }
    .state__onward { display: flex; flex-wrap: wrap; gap: var(--folio-space-1) var(--folio-space-4); }
    .state__onward a { display: inline-flex; align-items: center; min-block-size: 44px; color: var(--folio-text); }

    .skeleton { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5) var(--folio-space-6); }
    .sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; margin: 0; }
    .sk {
      border-radius: var(--folio-radius-1);
      background: color-mix(in oklab, var(--folio-text) 8%, transparent);
      animation: folio-sk 1.6s ease-in-out infinite;
    }
    @keyframes folio-sk { 50% { opacity: 0.55; } }
    @media (prefers-reduced-motion: reduce) { .sk { animation: none; } }
    .sk--name { block-size: 3rem; inline-size: min(28rem, 80%); }
    .sk--title { block-size: 2.4rem; inline-size: min(22rem, 70%); }
    .sk--line { block-size: 0.9rem; inline-size: 100%; }
    .sk--w30 { inline-size: 30%; }
    .sk--w40 { inline-size: 40%; }
    .sk--w60 { inline-size: 60%; }
    .sk--w80 { inline-size: 80%; }
    .sk--button { block-size: 44px; inline-size: 9rem; border-radius: 999px; }
    .sk--chip { block-size: 44px; inline-size: 5rem; border-radius: 999px; }
    .sk--card, .sk--cover { aspect-ratio: 3 / 2; border-radius: var(--folio-radius-2); }
    .sk--hero { aspect-ratio: 16 / 9; border-radius: var(--folio-radius-2); margin-block: var(--folio-space-3); }
    .sk--sheet { block-size: 70vh; border-radius: var(--folio-radius-2); }
    .sk-row { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .sk-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(20rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); margin-block-start: var(--folio-space-4); }
    .sk-card, .sk-col { display: grid; gap: var(--folio-space-2); align-content: start; }
    .sk-col--item { padding-block: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .sk-split { display: grid; gap: var(--folio-space-5); }
    @media (min-width: 768px) {
      .sk-grid--lead { grid-template-columns: repeat(3, minmax(0, 1fr)); }
      .sk-grid--lead > :first-child { grid-column: span 2; grid-row: span 2; aspect-ratio: auto; }
    }
    @media (min-width: 1024px) { .sk-split { grid-template-columns: minmax(0, 8fr) minmax(0, 4fr); } }
  `
})
export class PageState {
  readonly site = inject(SiteStore);

  readonly problem = input<ApiProblem | null>(null);
  readonly loading = input('Loading…');
  readonly shape = input<PageShape>('text');
  /** What "Try again" does on this page; without one it asks the site's shared reads again. */
  readonly retry = input<(() => void) | null>(null);

  readonly six = [0, 1, 2, 3, 4, 5];
  readonly three = [0, 1, 2];

  headline(p: ApiProblem): string {
    switch (p.code) {
      case 'portfolio.not_found': return 'Nothing here yet.';
      case 'work.not_found': return 'No such piece of work.';
      case 'page.not_found': return 'No such page.';
      case 'thread.not_found': return 'No such throughline.';
      default: return p.title || 'Something went wrong.';
    }
  }

  /** The sentence under the headline; never the headline twice. */
  detail(p: ApiProblem): string {
    return p.detail && p.detail !== p.title ? p.detail : 'Try again in a moment.';
  }

  again(): void {
    const own = this.retry();
    if (own) own(); else this.site.retry();
  }
}
