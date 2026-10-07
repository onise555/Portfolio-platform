import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { PageState } from './page-state';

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
  imports: [DatePipe, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (site.architecture(); as a) {
      <header class="col__head">
        <h1 class="col__title">How this site is built</h1>
        <p class="col__summary">{{ a.summary }}</p>
      </header>

      <section class="col__part" aria-labelledby="layers-title">
        <h2 id="layers-title">Layers</h2>
        <ol class="layers">
          @for (l of a.layers; track l.name) {
            <li class="layer">
              <b>{{ l.name }}</b>
              <span>{{ l.responsibility }}</span>
              <span class="small">@if (l.dependsOn.length) {Depends on {{ l.dependsOn.join(', ') }}} @else {Depends on nothing}</span>
            </li>
          }
        </ol>
      </section>

      <section class="col__part" aria-labelledby="rules-title">
        <h2 id="rules-title">Rules the build enforces</h2>
        <dl class="rules">
          @for (r of a.enforcedRules; track r.rule) {
            <div class="rule"><dt>{{ r.rule }}</dt><dd>{{ r.enforcedBy }}</dd></div>
          }
        </dl>
      </section>

      <section class="col__part" aria-labelledby="checks-title">
        <h2 id="checks-title">Verification</h2>
        <p class="col__total">
          {{ a.totalChecks }} checks@if (a.lastVerifiedAt) {, last run <time [attr.datetime]="a.lastVerifiedAt">{{ a.lastVerifiedAt | date: 'd MMMM yyyy' }}</time>}.
        </p>
        <ul class="suites">
          @for (s of a.verification; track s.suite) { <li><span>{{ s.suite }}</span><b>{{ s.checks }}</b></li> }
        </ul>
      </section>
    } @else {
      <folio-page-state [problem]="site.architectureProblem()" loading="Reading how this site is built…" shape="list" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding: var(--folio-space-5) var(--folio-space-4) var(--folio-space-6); }
    .col__head { display: grid; gap: var(--folio-space-3); max-inline-size: 62ch; margin-block-end: var(--folio-space-5); }
    .col__title { font-size: var(--folio-step-4); }
    .col__summary { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); line-height: 1.5; }
    .col__part { padding-block: var(--folio-space-4); border-block-start: 1px solid var(--folio-border); display: grid; gap: var(--folio-space-3); }
    .col__part h2 { font-size: var(--folio-step-2); }
    .layers { margin: 0; padding: 0; list-style: none; display: grid; grid-template-columns: repeat(auto-fill, minmax(min(16rem, 100%), 1fr)); gap: var(--folio-space-4); }
    .layer { display: grid; gap: 2px; }
    .small { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .rules { margin: 0; display: grid; gap: var(--folio-space-2); max-inline-size: 72ch; }
    .rule { display: grid; gap: 2px; }
    .rule dt { font-weight: 500; }
    .rule dd { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .col__total { margin: 0; }
    .suites { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-1); max-inline-size: 28rem; }
    .suites li { display: flex; justify-content: space-between; gap: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); padding-block: var(--folio-space-1); font-variant-numeric: tabular-nums; }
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
