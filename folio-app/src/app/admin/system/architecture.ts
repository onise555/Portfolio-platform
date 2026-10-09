import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { Architecture, SystemApi } from './system-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * The architecture the running system reports about itself: the layers and what each may depend
 * on, the rules the guardrails enforce and by what, and the last verified run, suite by suite.
 * The public colophon reads the same route; this is the owner's view of it, without the page
 * around it. Nothing here is typed by hand - the numbers are the test runner's.
 */
@Component({
  selector: 'folio-admin-architecture',
  imports: [SectionTabs, DatePipe, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Architecture</h1>
          <p class="screen__lead">What the system says about how it is built, and how it was last proved.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else if (arch(); as a) {
        <section class="panel">
          <p class="summary">{{ a.summary }}</p>
          <p class="note">{{ a.totalChecks | number }} checks@if (a.lastVerifiedAt) { · last verified {{ a.lastVerifiedAt | date: 'd MMM yyyy, HH:mm' }} }</p>
        </section>

        <section class="panel">
          <h2 class="panel__title">Layers</h2>
          <table class="table">
            <thead><tr><th>Layer</th><th>Responsible for</th><th>Depends on</th></tr></thead>
            <tbody>
              @for (l of a.layers; track l.name) {
                <tr><td><strong>{{ l.name }}</strong></td><td>{{ l.responsibility }}</td><td>{{ l.dependsOn.join(', ') || 'nothing' }}</td></tr>
              }
            </tbody>
          </table>
        </section>

        <section class="panel">
          <h2 class="panel__title">Enforced rules</h2>
          <table class="table">
            <thead><tr><th>Rule</th><th>Enforced by</th></tr></thead>
            <tbody>
              @for (r of a.enforcedRules; track r.rule) { <tr><td>{{ r.rule }}</td><td>{{ r.enforcedBy }}</td></tr> }
            </tbody>
          </table>
        </section>

        <section class="panel">
          <h2 class="panel__title">Verification</h2>
          <table class="table">
            <thead><tr><th>Suite</th><th>Checks</th></tr></thead>
            <tbody>
              @for (s of a.verification; track s.suite) { <tr><td>{{ s.suite }}</td><td>{{ s.checks | number }}</td></tr> }
            </tbody>
          </table>
        </section>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `.summary { margin: 0; line-height: 1.6; max-inline-size: 62ch; }`
})
export class ArchitectureScreen {
  private readonly api = inject(SystemApi);

  readonly arch = signal<Architecture | null>(null);
  readonly problem = signal<string | null>(null);

  constructor() { this.load(); }

  load(): void {
    this.problem.set(null);
    firstValueFrom(this.api.architecture()).then(v => this.arch.set(v), (e: Partial<ApiProblem>) =>
      this.problem.set(e.detail || e.title || 'The architecture could not be read.'));
  }
}
