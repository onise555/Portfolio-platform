import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { ApiProblem } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { TPipe } from '../copy-pipe';

/** The shape a page's content will take, drawn as quiet blocks while it is on its way. */
export type PageShape = 'home' | 'grid' | 'study' | 'list' | 'text' | 'sheet' | 'profile' | 'contact';

/**
 * The two states every page has before it has content - FRONTEND-DESIGN §18 control 3.
 *
 * Loading is the page's own outline in skeleton blocks - the hero and a row of cards on Home, a
 * grid on the index, the title, the picture and the column on a case study, the portrait and the
 * rows on About, the form and its aside on Contact, the sheet on the CV - each block the size of
 * what it stands for, so nothing jumps when the words arrive. No "Loading…" on the screen; a
 * screen reader hears one line saying what is coming.
 *
 * A problem says what went wrong in a sentence (the API's, or the one `PortfolioApi` wrote for a
 * status that had none), offers to try again, and gives three ways onward so a reader is never
 * left at a dead end. Too many requests says to wait a minute rather than to try again now.
 */
@Component({
  selector: 'folio-page-state',
  imports: [RouterLink, Icon, NgTemplateOutlet, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (problem(); as p) {
      <section class="state" role="alert" aria-labelledby="state-title">
        <h1 class="state__title" id="state-title">{{ headline(p) }}</h1>
        <p class="state__detail">{{ detail(p) }}</p>
        <div class="state__actions">
          <button type="button" class="folio-button folio-button--primary" (click)="again()"><folio-icon name="refresh" />{{ 'Try again' | t }}</button>
        </div>
        <nav class="state__onward" [attr.aria-label]="'Onward' | t">
          <a class="folio-link" routerLink="/" [queryParams]="site.carried()">Home <folio-icon name="arrow" /></a>
          <a class="folio-link" routerLink="/work" [queryParams]="site.carried()">{{ 'The work' | t }} <folio-icon name="arrow" /></a>
          <a class="folio-link" routerLink="/contact" [queryParams]="site.carried()">Contact <folio-icon name="arrow" /></a>
        </nav>
      </section>
    } @else {
      <div [class]="'skeleton skeleton--' + shape()" aria-busy="true">
        <p class="folio-visually-hidden" role="status">{{ loading() }}</p>
        @switch (shape()) {
          @case ('home') {
            <div class="sk-stack">
              <span class="folio-skeleton sk--display"></span>
              <span class="folio-skeleton sk--display sk--w60"></span>
              <span class="folio-skeleton sk--line sk--w60"></span>
              <span class="folio-skeleton sk--line sk--w40"></span>
              <div class="sk-row"><span class="folio-skeleton sk--button"></span><span class="folio-skeleton sk--button"></span></div>
            </div>
            <div class="sk-grid sk-grid--lead">
              @for (n of three; track n) { <div class="sk-card"><span class="folio-skeleton sk--cover"></span><span class="folio-skeleton sk--line sk--w40"></span><span class="folio-skeleton sk--card-title"></span></div> }
            </div>
          }
          @case ('grid') {
            <span class="folio-skeleton sk--title"></span>
            <div class="sk-row">@for (n of four; track n) { <span class="folio-skeleton sk--chip"></span> }</div>
            <div class="sk-grid">
              @for (n of six; track n) { <div class="sk-card"><span class="folio-skeleton sk--cover"></span><span class="folio-skeleton sk--line sk--w40"></span><span class="folio-skeleton sk--card-title"></span><span class="folio-skeleton sk--line sk--w80"></span></div> }
            </div>
          }
          @case ('study') {
            <div class="sk-stack sk-stack--narrow">
              <span class="folio-skeleton sk--line sk--w30"></span>
              <span class="folio-skeleton sk--title"></span>
              <span class="folio-skeleton sk--line sk--w60"></span>
            </div>
            <span class="folio-skeleton sk--hero"></span>
            <div class="sk-split">
              <div class="sk-stack">@for (n of six; track n) { <span class="folio-skeleton sk--line" [class.sk--w80]="n % 3 === 2"></span> }</div>
              <div class="sk-stack"><span class="folio-skeleton sk--line sk--w40"></span><span class="folio-skeleton sk--line sk--w60"></span><span class="folio-skeleton sk--line sk--w40"></span></div>
            </div>
          }
          @case ('profile') {
            <div class="sk-head"><span class="folio-skeleton sk--title"></span><span class="folio-skeleton sk--button"></span></div>
            <div class="sk-opening">
              <span class="folio-skeleton sk--portrait"></span>
              <div class="sk-stack">
                <span class="folio-skeleton sk--section-title"></span>
                <span class="folio-skeleton sk--line sk--w40"></span>
                @for (n of four; track n) { <span class="folio-skeleton sk--line" [class.sk--w60]="n === 3"></span> }
              </div>
            </div>
            <ng-container *ngTemplateOutlet="rows" />
          }
          @case ('list') {
            <span class="folio-skeleton sk--title"></span>
            <ng-container *ngTemplateOutlet="rows" />
          }
          @case ('contact') {
            <div class="sk-stack sk-stack--narrow"><span class="folio-skeleton sk--title"></span><span class="folio-skeleton sk--line sk--w60"></span></div>
            <div class="sk-contact">
              <div class="sk-stack">
                <div class="sk-row"><span class="folio-skeleton sk--segment"></span></div>
                @for (n of three; track n) { <span class="folio-skeleton sk--label"></span><span class="folio-skeleton sk--field"></span> }
                <span class="folio-skeleton sk--label"></span><span class="folio-skeleton sk--area"></span>
                <span class="folio-skeleton sk--button"></span>
              </div>
              <div class="sk-stack">
                <span class="folio-skeleton sk--section-title sk--w80"></span>
                <span class="folio-skeleton sk--line sk--w40"></span>
                <div class="sk-row">@for (n of four; track n) { <span class="folio-skeleton sk--tile"></span> }</div>
              </div>
            </div>
          }
          @case ('sheet') {
            <div class="sk-row"><span class="folio-skeleton sk--chip"></span><span class="folio-skeleton sk--chip"></span><span class="folio-skeleton sk--button"></span></div>
            <div class="sk-sheet">
              <span class="folio-skeleton sk--title"></span>
              <span class="folio-skeleton sk--line sk--w60"></span>
              @for (n of six; track n) { <span class="folio-skeleton sk--line" [class.sk--w80]="n % 2 === 1"></span> }
            </div>
          }
          @default {
            <span class="folio-skeleton sk--title"></span>
            @for (n of six; track n) { <span class="folio-skeleton sk--line" [class.sk--w60]="n === 5"></span> }
          }
        }
      </div>
    }

    <ng-template #rows>
      <div class="sk-rows">
        @for (n of four; track n) {
          <div class="sk-list-row">
            <span class="folio-skeleton sk--tile"></span>
            <div class="sk-stack sk-stack--tight"><span class="folio-skeleton sk--line sk--w60"></span><span class="folio-skeleton sk--line sk--w40"></span></div>
            <span class="folio-skeleton sk--date"></span>
          </div>
        }
      </div>
    </ng-template>
  `,
  styles: `
    /* ---- a problem ---- */
    .state { display: grid; gap: var(--folio-space-3); justify-items: start; padding-block: var(--folio-space-7); max-inline-size: 52ch; }
    .state__title { margin: 0; font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); text-wrap: balance; }
    .state__detail { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step-1); line-height: 1.5; text-wrap: pretty; }
    .state__actions { margin-block-start: var(--folio-space-2); }
    .state__onward { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-4); margin-block-start: var(--folio-space-3); }
    .state__onward a { min-block-size: 44px; }

    /* ---- loading: the page's own outline ---- */
    .skeleton { display: grid; gap: var(--folio-space-4); padding-block: var(--folio-space-5) var(--folio-section); }
    .sk-stack { display: grid; gap: var(--folio-space-2); align-content: start; min-inline-size: 0; }
    .sk-stack--narrow { max-inline-size: 40rem; }
    .sk-stack--tight { gap: 6px; }
    .sk-row { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; }
    .sk-head { display: flex; justify-content: space-between; align-items: center; gap: var(--folio-space-3); }

    .sk--display { block-size: clamp(2.2rem, 5vw, 3.2rem); inline-size: min(36rem, 90%); }
    .sk--title { block-size: clamp(2rem, 4vw, 2.5rem); inline-size: min(20rem, 70%); }
    .sk--section-title { block-size: 1.6rem; inline-size: 12rem; }
    .sk--card-title { block-size: 1.2rem; inline-size: 70%; }
    .sk--line { block-size: 0.9rem; inline-size: 100%; }
    .sk--label { block-size: 0.8rem; inline-size: 7rem; margin-block-start: var(--folio-space-2); }
    .sk--w30 { inline-size: 30%; }
    .sk--w40 { inline-size: 40%; }
    .sk--w60 { inline-size: 60%; }
    .sk--w80 { inline-size: 80%; }
    .sk--button { block-size: var(--folio-control-height); inline-size: 9rem; border-radius: var(--folio-radius-control); }
    .sk--chip { block-size: var(--folio-control-height-small); inline-size: 5.5rem; border-radius: var(--folio-radius-pill); }
    .sk--segment { block-size: var(--folio-control-height); inline-size: min(22rem, 100%); border-radius: var(--folio-radius-control); }
    .sk--field { block-size: var(--folio-control-height); inline-size: 100%; border-radius: var(--folio-radius-control); }
    .sk--area { block-size: 8rem; inline-size: 100%; border-radius: var(--folio-radius-control); }
    .sk--tile { block-size: 44px; inline-size: 44px; border-radius: var(--folio-radius-tile); flex-shrink: 0; }
    .sk--date { block-size: 0.8rem; inline-size: 5rem; }
    .sk--cover { aspect-ratio: 4 / 3; border-radius: var(--folio-radius-media); }
    .sk--hero { aspect-ratio: 16 / 9; border-radius: var(--folio-radius-media); }
    .sk--portrait { aspect-ratio: 4 / 5; inline-size: min(60%, 240px); border-radius: var(--folio-radius-media); }

    .sk-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); margin-block-start: var(--folio-space-3); }
    .sk-card { display: grid; gap: var(--folio-space-2); align-content: start; }
    .sk-split { display: grid; gap: var(--folio-space-5); }
    .sk-opening { display: grid; gap: var(--folio-space-4); padding-block: var(--folio-space-4) var(--folio-space-5); }
    .sk-contact { display: grid; gap: var(--folio-space-5); }
    .sk-rows { display: grid; border-block-start: 1px solid var(--folio-border); }
    .sk-list-row { display: grid; grid-template-columns: 44px minmax(0, 1fr) auto; gap: var(--folio-space-3); align-items: start; padding-block: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); }
    .sk-sheet {
      display: grid; gap: var(--folio-space-3);
      inline-size: min(100%, 210mm);
      aspect-ratio: 210 / 297;
      align-content: start;
      padding: clamp(var(--folio-space-4), 6vw, var(--folio-space-6));
      background: var(--folio-surface);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-1);
    }

    @media (min-width: 768px) {
      .sk-grid--lead { grid-template-columns: repeat(3, minmax(0, 1fr)); }
      .sk-grid--lead > :first-child { grid-column: span 2; grid-row: span 2; }
      .sk-grid--lead > :first-child .sk--cover { aspect-ratio: 16 / 10; }
    }
    @media (min-width: 960px) {
      .sk-split { grid-template-columns: minmax(0, 8fr) minmax(0, 4fr); }
      .sk-opening { grid-template-columns: minmax(0, 4fr) minmax(0, 8fr); }
      .sk--portrait { inline-size: min(100%, 360px); }
      .sk-contact { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); gap: var(--folio-space-6); }
    }
  `
})
export class PageState {
  readonly site = inject(SiteStore);

  readonly problem = input<ApiProblem | null>(null);
  /** The one line a screen reader hears while the page is on its way. */
  readonly loading = input('Loading');
  readonly shape = input<PageShape>('text');
  /** What "Try again" does on this page; without one it asks the site's shared reads again. */
  readonly retry = input<(() => void) | null>(null);

  readonly six = [0, 1, 2, 3, 4, 5];
  readonly four = [0, 1, 2, 3];
  readonly three = [0, 1, 2];

  headline(p: ApiProblem): string {
    if (p.status === 429) return 'A moment, please.';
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
    if (p.status === 429) return 'Too many requests reached the site at once. Wait a minute, then try again.';
    return p.detail && p.detail !== p.title ? p.detail : 'Try again in a moment.';
  }

  again(): void {
    const own = this.retry();
    if (own) own(); else this.site.retry();
  }
}
