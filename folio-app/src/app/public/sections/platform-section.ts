import { DecimalPipe } from '@angular/common';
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
  imports: [DecimalPipe, Icon, RouterLink, TPipe],
  host: { role: 'region', 'aria-labelledby': 'section-platform', id: 'platform' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.architecture(); as a) {
      <!-- The sheet's .arch (section 05): the heading and its sentence, the four layers on a soft
           ground, the numbers - every one counted by the API - and the way to the whole of it. -->
      <div class="arch">
        <div class="arch__h">
          <h2 class="h3" id="section-platform">{{ 'How this site is built' | t }}</h2>
          <p>{{ a.summary | t }}</p>
        </div>
        <div class="arch__layers">
          @for (l of a.layers; track l.name) {
            <div><b>{{ short(l.name) }}</b><span>{{ l.responsibility | t }}</span></div>
          }
        </div>
        <div class="arch__n">
          <span><b>{{ a.totalChecks | number }}</b>{{ 'tests' | t }}</span>
          @if (guardrails(a); as g) { <span><b>{{ g | number }}</b>{{ 'guardrail checks' | t }}</span> }
          @if (a.endpoints) { <span><b>{{ a.endpoints | number }}</b>{{ 'endpoints' | t }}</span> }
          @if (a.errorCodes) { <span><b>{{ a.errorCodes | number }}</b>{{ 'error codes' | t }}</span> }
        </div>
        <a class="lnk lnk--s" routerLink="/architecture" [queryParams]="site.carried()">{{ 'More on how this site is built' | t }} <folio-icon name="arrow" /></a>
      </div>
    }
  `,
  styles: `
    :host { display: block; padding-block: 0 72px; }
    .arch { display: grid; gap: 20px; padding: 28px; border: 1px solid var(--folio-border); border-radius: 16px; background: var(--folio-surface); }
    .arch__h { display: grid; gap: 8px; max-inline-size: 60ch; }
    .h3 { margin: 0; font-size: 1.375rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); }
    .arch__h p { margin: 0; font-size: 0.96875rem; line-height: 1.55; color: var(--folio-text-muted); }
    .arch__layers { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
    .arch__layers div { display: grid; gap: 4px; align-content: start; padding: 14px 16px; border-radius: 12px; background: var(--folio-raised); }
    .arch__layers b { font-size: 0.9375rem; font-weight: 700; color: var(--folio-text-title); }
    .arch__layers span { font-size: 0.84375rem; line-height: 1.45; color: var(--folio-text-muted); }
    .arch__n { display: flex; flex-wrap: wrap; gap: 8px 28px; align-items: baseline; font-size: 0.90625rem; color: var(--folio-text-muted); }
    .arch__n b { margin-inline-end: 6px; font-size: 1.5rem; font-weight: 500; letter-spacing: -0.02em; color: var(--folio-text-title); font-variant-numeric: tabular-nums; }
    .lnk { justify-self: start; display: inline-flex; align-items: center; gap: 6px; min-block-size: 24px; font-size: 0.875rem; font-weight: 600; color: var(--folio-accent); text-decoration: none; }
    .lnk folio-icon { inline-size: 16px; block-size: 16px; transition: translate 150ms var(--folio-ease); }
    .lnk:hover { color: var(--folio-text-title); }
    .lnk:hover folio-icon { translate: 3px 0; }
    .lnk:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 6px; }
    :host-context([lang='ka']) .h3 { letter-spacing: -0.01em; line-height: 1.25; }
    @media (max-width: 900px) { .h3 { font-size: 1.25rem; } .arch__layers { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @media (max-width: 600px) {
      :host { padding-block-end: 48px; }
      .arch { padding: 20px; border-radius: 14px; }
      .h3 { font-size: 1.125rem; }
    }
    /* A narrow phone: one layer a row, so a layer's sentence is never a column of single words. */
    @media (max-width: 480px) { .arch__layers { grid-template-columns: minmax(0, 1fr); } }
  `
})
export class PlatformSection {
  readonly site = inject(SiteStore);

  /** "Folio.Domain" reads as "Domain" beside three siblings that all start the same way. */
  /** The guardrail suite's own count, from the same verification the total is. */
  guardrails(a: { verification: readonly { suite: string; checks: number }[] }): number | null {
    return a.verification.find(v => /Guardrails/.test(v.suite))?.checks ?? null;
  }

  short(name: string): string {
    return name.replace(/^Folio\./, '').replace(/\.Tests$/, '');
  }
}
