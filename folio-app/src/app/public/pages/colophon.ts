import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';

/**
 * The colophon - `/architecture`. How this site is built, from the running system rather than
 * from a page somebody wrote: `/api/v1/public/architecture` answers with the layers and what each
 * may depend on, the rules the build enforces and what enforces each, and the verification
 * suites with how many checks each ran and when. An engineer's lens links it from the header;
 * the footer links it for everyone. While the read is on its way the page's outline stands in;
 * when it fails the page says so and "Try again" asks for it once more.
 */
@Component({
  selector: 'folio-colophon',
  imports: [DatePipe, PageState, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.architecture(); as a) {
      <header class="col__head">
        <h1 class="col__title">{{ 'How this site is built' | t }}</h1>
        <p class="col__summary">{{ a.summary | t }}</p>
      </header>

      <section class="col__part" aria-labelledby="layers-title">
        <h2 id="layers-title">{{ 'Layers' | t }}</h2>
        <ol class="layers">
          @for (l of a.layers; track l.name) {
            <li class="layer">
              <b>{{ l.name }}</b>
              <span>{{ l.responsibility | t }}</span>
              <span class="small">@if (l.dependsOn.length) {{{ 'Depends on {list}' | t: { list: l.dependsOn.join(', ') } }}} @else {{{ 'Depends on nothing' | t }}}</span>
            </li>
          }
        </ol>
      </section>

      <section class="col__part" aria-labelledby="rules-title">
        <h2 id="rules-title">{{ 'Rules the build enforces' | t }}</h2>
        <dl class="rules">
          @for (r of a.enforcedRules; track r.rule) {
            <div class="rule"><dt>{{ r.rule | t }}</dt><dd>{{ r.enforcedBy }}</dd></div>
          }
        </dl>
      </section>

      <section class="col__part" aria-labelledby="checks-title">
        <h2 id="checks-title">{{ 'Verification' | t }}</h2>
        <p class="col__total">
          {{ '{n} checks' | t: { n: a.totalChecks } }}@if (a.lastVerifiedAt) {{{ ', last run' | t }} <time [attr.datetime]="a.lastVerifiedAt">{{ a.lastVerifiedAt | date: 'd MMMM yyyy' }}</time>}.
        </p>
        <ul class="suites">
          @for (s of a.verification; track s.suite) { <li><span>{{ s.suite }}</span><b>{{ s.checks }}</b></li> }
        </ul>
      </section>
    } @else {
      <folio-page-state [problem]="site.architectureProblem()" loading="Reading how this site is built" shape="list" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter)); margin-inline: auto; padding: var(--folio-space-5) var(--folio-gutter) var(--folio-section); }
    .col__head { display: grid; gap: var(--folio-space-3); max-inline-size: 46rem; padding-block-end: var(--folio-space-5); }
    .col__title { margin: 0; font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); text-wrap: balance; }
    .col__summary { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); line-height: 1.5; text-wrap: pretty; }
    /* Each part as a section: the title in a rail on a wide screen, the content beside it. */
    .col__part { display: grid; gap: var(--folio-space-4) var(--folio-space-5); padding-block: calc(var(--folio-section) / 2); border-block-start: 1px solid var(--folio-border); }
    @media (min-width: 960px) { .col__part { grid-template-columns: minmax(0, 4fr) minmax(0, 8fr); } .col__part > :not(h2) { grid-column: 2; } }
    .col__part h2 { margin: 0; font-size: var(--folio-step-2); line-height: 1.2; letter-spacing: -0.01em; color: var(--folio-text-title); }
    .layers, .rules { margin: 0; padding: 0; list-style: none; display: grid; border-block-start: 1px solid var(--folio-border); }
    .layer, .rule { display: grid; gap: 2px; padding-block: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); }
    .layer b, .rule dt { font-weight: 600; color: var(--folio-text-title); }
    .layer span { color: var(--folio-text); }
    .small { color: var(--folio-text-faint); font-size: var(--folio-step--1); }
    .rule dd { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .col__total { margin: 0; color: var(--folio-text-muted); }
    .suites { margin: 0; padding: 0; list-style: none; display: grid; max-inline-size: 32rem; border-block-start: 1px solid var(--folio-border); }
    .suites li { display: flex; justify-content: space-between; gap: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); padding-block: var(--folio-space-2); }
    .suites b { font-family: var(--folio-font-mono); font-weight: 500; color: var(--folio-text-title); font-variant-numeric: tabular-nums; }
  `
})
export class Colophon {
  readonly site = inject(SiteStore);
  private readonly seo = inject(SeoWriter);

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(null, { title: `How this site is built – ${p.fullName}`, description: this.site.architecture()?.summary ?? p.headline }, this.site.media());
    });
  }
}
