import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { ApiProblem } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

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
 * A problem is the sheet's "could not read" frame (section 11): what could not be read, in this
 * page's own words, the one sentence after it - nothing is lost - and "Try again". A refusal the
 * API worded keeps its words; the header's links are the way onward, as on every page. Too many
 * requests says to wait a minute rather than to try again now. Every word in the reader's
 * language.
 */
@Component({
  selector: 'folio-page-state',
  imports: [NgTemplateOutlet, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (problem(); as p) {
      <section class="state" role="alert" aria-labelledby="state-title">
        <h1 class="state__title" id="state-title">{{ headline(p) }}</h1>
        <p class="state__detail">{{ detail(p) }}</p>
        <button type="button" class="folio-button folio-button--secondary" (click)="again()">{{ 'Try again' | t }}</button>
      </section>
    } @else {
      <div [class]="'skeleton skeleton--' + shape()" aria-busy="true">
        <p class="folio-visually-hidden" role="status">{{ loading() | t }}</p>
        @switch (shape()) {
          @case ('home') {
            <!-- The sheet's "loading · Home": Home's two cards on their stair, the portrait and the words. -->
            <div class="sk-intro">
              <div class="sk-intro__left"><div class="sk-pcard"><span class="folio-skeleton sk-pcard__img"></span></div></div>
              <div class="sk-intro__right">
                <div class="sk-tcard">
                  <span class="folio-skeleton sk-t sk-t--meta"></span>
                  <span class="folio-skeleton sk-t sk-t--line"></span>
                  <span class="folio-skeleton sk-t sk-t--line sk--w70"></span>
                  <span class="folio-skeleton sk-t sk-t--lede"></span>
                  <div class="sk-row"><span class="folio-skeleton sk-t sk-t--btn"></span><span class="folio-skeleton sk-t sk-t--btn sk-t--btn2"></span></div>
                </div>
              </div>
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
            <!-- About's own outline: the side (the portrait, the facts card) beside the main column
                 (the bio, then section cards), 300 and 48 apart as About is. -->
            <div class="sk-head"><span class="folio-skeleton sk--title"></span><span class="folio-skeleton sk--button sk--button-small"></span></div>
            <div class="sk-about">
              <div class="sk-stack sk-about__side">
                <span class="folio-skeleton sk--portrait sk--portrait-full"></span>
                <div class="sk-card">@for (n of four; track n) { <span class="folio-skeleton sk--line" [class.sk--w60]="n % 2 === 1"></span> }</div>
              </div>
              <div class="sk-stack sk-about__main">
                <span class="folio-skeleton sk--lead"></span><span class="folio-skeleton sk--lead"></span><span class="folio-skeleton sk--lead sk--w60"></span>
                @for (c of two; track c) {
                  <div class="sk-card"><span class="folio-skeleton sk--section-title"></span><ng-container *ngTemplateOutlet="rows" /></div>
                }
              </div>
            </div>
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
    /* ---- a problem: the sheet's .state - 18 apart, 80 above and below (48 on a phone), 46ch ---- */
    .state { display: grid; gap: 18px; justify-items: start; padding-block: 80px; max-inline-size: 46ch; font-size: 1.0625rem; }
    .state__title { margin: 0; font-size: 2.5rem; font-weight: 600; line-height: 1.05; letter-spacing: -0.035em; color: var(--folio-text-title); text-wrap: balance; }
    .state__detail { margin: 0; color: var(--folio-text-muted); line-height: 1.55; text-wrap: pretty; }
    :host-context([lang='ka']) .state__title { letter-spacing: -0.02em; line-height: 1.12; }
    @media (max-width: 599.98px) {
      .state { padding-block: 48px; }
      .state__title { font-size: 1.875rem; }
    }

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
    .sk--portrait-full { inline-size: 100%; border-radius: 16px; }
    .sk--lead { block-size: 1.3rem; inline-size: 100%; }
    .sk--button-small { block-size: var(--folio-control-height-small); inline-size: 7rem; border-radius: 9px; }
    .sk-card { display: grid; gap: 12px; padding: 22px 24px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); }
    .sk-about { display: grid; gap: 20px; align-items: start; }
    @media (min-width: 901px) { .sk-about { grid-template-columns: 300px minmax(0, 1fr); gap: 48px; } }
    @media (min-width: 601px) and (max-width: 900px) { .sk-about__side { grid-template-columns: 176px minmax(0, 1fr); } }
    @media (max-width: 600px) { .sk-about__side .sk--portrait-full { inline-size: 96px; } }

    /* Home's opening in skeleton - the stair, the cards and their padding are Home's own. */
    .skeleton--home { padding-block: 24px 48px; }
    .sk-intro { display: grid; gap: 16px; align-items: start; }
    .sk-intro__left { display: grid; }
    .sk-pcard { inline-size: 100%; padding: 8px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); box-shadow: var(--folio-shadow-card); }
    .sk-pcard__img { aspect-ratio: 4 / 5; border-radius: 8px; }
    .sk-tcard { display: grid; gap: 16px; padding: 18px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-card); background: var(--folio-surface); }
    .sk-t--meta { block-size: 12px; inline-size: 40%; }
    .sk-t--line { block-size: 46px; inline-size: 100%; }
    .sk-t--lede { block-size: 44px; inline-size: 80%; }
    .sk-t--btn { block-size: 44px; inline-size: 140px; border-radius: 10px; }
    .sk-t--btn2 { inline-size: 120px; }
    .sk--w70 { inline-size: 70%; }
    @media (min-width: 600px) { .sk-tcard { padding: 24px; gap: 18px; } }
    @media (min-width: 760px) {
      .sk-intro { grid-template-columns: minmax(0, 5fr) minmax(0, 7fr); column-gap: 32px; }
      .sk-intro__left { margin-block-start: 24px; }
      .sk-intro__right { margin-block-start: 64px; }
    }
    @media (min-width: 960px) {
      .sk-intro { column-gap: 56px; }
      .sk-intro__left { margin-block-start: 32px; }
      .sk-intro__right { margin-block-start: 96px; }
    }
    @media (max-width: 599.98px) {
      .sk-pcard { inline-size: 96px; padding: 4px; border-radius: 12px; }
      .sk-tcard { padding: 0; border: 0; background: transparent; gap: 14px; }
      .sk-t--line { block-size: 34px; }
    }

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
  /** What this page could not read, as the sheet says it: "The work could not be read just now." */
  readonly unreadable = input('This page could not be read just now.');
  readonly shape = input<PageShape>('text');
  /** What "Try again" does on this page; without one it asks the site's shared reads again. */
  readonly retry = input<(() => void) | null>(null);

  readonly six = [0, 1, 2, 3, 4, 5];
  readonly two = [0, 1];
  readonly four = [0, 1, 2, 3];
  readonly three = [0, 1, 2];

  headline(p: ApiProblem): string {
    return this.say(this.headlineKey(p));
  }

  /** The sentence under the headline; never the headline twice. */
  detail(p: ApiProblem): string {
    if (p.status === 429) return this.say('Too many requests reached the site at once. Wait a minute, then try again.');
    // The server did not answer, or failed: what was being read, and that nothing is lost.
    if (p.status === 0) return this.say('The server did not answer. Nothing is lost.');
    if (p.status >= 500) return this.say('Something went wrong on the server. Nothing is lost.');
    return this.say(p.detail && p.detail !== p.title ? p.detail : 'Try again in a moment.');
  }

  private headlineKey(p: ApiProblem): string {
    if (p.status === 429) return 'A moment, please.';
    if (p.status === 0 || p.status >= 500) return this.unreadable();
    switch (p.code) {
      case 'portfolio.not_found': return 'Nothing here yet.';
      case 'work.not_found': return 'No such piece of work.';
      case 'page.not_found': return 'No such page.';
      case 'thread.not_found': return 'No such throughline.';
      default: return p.title || 'Something went wrong.';
    }
  }

  /** In the reader's language; a sentence the API wrote and the dictionary does not know stays as written. */
  private say(text: string): string {
    return copy(text, this.site.language() ?? 'en');
  }

  again(): void {
    const own = this.retry();
    if (own) own(); else this.site.retry();
  }
}
