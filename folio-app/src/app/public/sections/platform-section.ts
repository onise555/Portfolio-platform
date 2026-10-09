import { DatePipe, DecimalPipe } from '@angular/common';
import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SiteStore } from '../../core/site/site';
import { TPipe } from '../copy-pipe';

/**
 * The page as its own case study: `GET /api/v1/public/architecture`, drawn.
 *
 * The backend describes itself - its layers and what each is for, the rules a test enforces
 * rather than a convention, the four suites and their counts, and when they last ran green.
 * None of it is typed here: a number nobody types is a number that cannot drift, which is the
 * platform's own rule (ADR-14). Nor is a verdict: the API counts the checks, it does not say they
 * passed, so this page does not either. The whole of it is the colophon, `/architecture`. Rendered after the owner's sections on Home, never on About,
 * because it is about the site and not about the person. The rules fold away: nine sentences
 * are for whoever asks, the count is for everyone.
 */
@Component({
  selector: 'folio-platform-section',
  imports: [DecimalPipe, DatePipe, Icon, RouterLink, TPipe],
  host: { role: 'region', 'aria-labelledby': 'section-platform', id: 'platform' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './section.css',
  template: `
    @if (site.architecture(); as a) {
      <h2 class="section__heading" id="section-platform"><folio-icon class="section__icon" name="check" />{{ 'How this site is built' | t }}</h2>

      <div class="section__body platform">
        <p class="platform__summary">{{ a.summary }}</p>

        <ol class="platform__layers">
          @for (l of a.layers; track l.name) {
            <li class="platform__layer">
              <span class="platform__name">{{ short(l.name) }}</span>
              <span class="platform__what">{{ l.responsibility }}</span>
            </li>
          }
        </ol>

        <p class="platform__checks">
          <b>{{ a.totalChecks | number }}</b> {{ 'checks across {n} suites' | t: { n: a.verification.length } }}@if (a.lastVerifiedAt) {{{ ', last run' | t }} {{ a.lastVerifiedAt | date: 'd MMMM yyyy' }}}.
          @for (s of a.verification; track s.suite; let last = $last) {
            <span class="platform__suite">{{ short(s.suite) }} {{ s.checks | number }}</span>{{ last ? '' : ', ' }}
          }
        </p>

        <details class="platform__rules">
          <summary>{{ '{n} rules that a test enforces, not a convention' | t: { n: a.enforcedRules.length } }}</summary>
          <ul>
            @for (r of a.enforcedRules; track r.rule) {
              <li><span>{{ r.rule }}</span><small>{{ r.enforcedBy }}</small></li>
            }
          </ul>
        </details>

        <a class="section__more" routerLink="/architecture" [queryParams]="site.carried()">{{ 'More on how this site is built' | t }}</a>
      </div>
    }
  `,
  styles: `
    .platform { display: grid; gap: var(--folio-space-4); }
    /* The page's own case study is set apart from the owner's sections: one panel on the
       surface colour, the rail heading inside it, no hairline above - the panel's edge is the
       line. 40px inside at the top and bottom, 24px at the sides, the page's radius. */
    :host {
      margin-block-start: var(--folio-space-5);
      padding: var(--folio-space-5) var(--folio-space-4);
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge);
      border: 1px solid var(--folio-border);
      border-block-start: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
    }
    @media (min-width: 1024px) { :host { padding-inline: var(--folio-space-5); } }
    .platform__summary { margin: 0; color: var(--folio-text-muted); max-inline-size: 60ch; }

    /* The layers, in dependency order, as a row of four - or a column on a phone. */
    .platform__layers {
      display: grid;
      gap: var(--folio-space-3);
      margin: var(--folio-space-2) 0 0;
      padding: 0;
      list-style: none;
    }
    @media (min-width: 768px) { .platform__layers { grid-template-columns: repeat(auto-fit, minmax(0, 1fr)); } }
    .platform__layer { display: grid; gap: var(--folio-space-1); align-content: start; padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .platform__name { font-family: var(--folio-font-display); font-weight: 600; font-size: var(--folio-step-0); }
    .platform__what { color: var(--folio-text-muted); font-size: var(--folio-step--1); line-height: 1.5; }

    .platform__checks { margin: 0; max-inline-size: 60ch; color: var(--folio-text-muted); }
    .platform__checks b { color: var(--folio-text); font-weight: 600; font-size: var(--folio-step-1); }
    .platform__suite { color: var(--folio-text); font-variant-numeric: tabular-nums; }

    .platform__rules summary { cursor: pointer; font-weight: 500; color: var(--folio-text); }
    .platform__rules ul { display: grid; gap: var(--folio-space-2); margin: var(--folio-space-3) 0 0; padding: 0; list-style: none; }
    .platform__rules li { display: flex; flex-wrap: wrap; justify-content: space-between; gap: var(--folio-space-2) var(--folio-space-3); padding-block: var(--folio-space-2); border-block-end: 1px solid var(--folio-border); font-size: var(--folio-step--1); }
    .platform__rules small { color: var(--folio-text-muted); font-size: inherit; }
  `
})
export class PlatformSection {
  readonly site = inject(SiteStore);

  /** "Folio.Domain" reads as "Domain" beside three siblings that all start the same way. */
  short(name: string): string {
    return name.replace(/^Folio\./, '').replace(/\.Tests$/, '');
  }
}
