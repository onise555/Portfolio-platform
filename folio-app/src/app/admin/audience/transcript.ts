import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Conversation, PendingAction, ToolOutcome } from './audience-api';

/**
 * A conversation as it reads: the turns in order, then the action the assistant wants
 * confirmed with its arguments laid out, the outcome of the last action run, and what it
 * cited. Shared by the owner's read of a visitor's transcript and the copilot, which adds the
 * buttons.
 */
@Component({
  selector: 'folio-transcript',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let c = conversation();
    <ol class="turns">
      @for (t of c.turns; track t.order) {
        <li class="turn" [class.turn--me]="t.role !== 'Assistant'">
          <span class="turn__who">{{ t.role === 'Assistant' ? c.face : t.role }} <span class="note">{{ t.at | date: 'HH:mm' }}</span></span>
          <p class="turn__text">{{ t.text }}</p>
        </li>
      } @empty { <li class="empty">Nothing said yet.</li> }
    </ol>
    @if (c.pending; as p) {
      <section class="action" aria-label="Pending action">
        <h3 class="action__title">Wants to {{ p.tool }} <span class="note">asked {{ p.requestedAt | date: 'd MMM, HH:mm' }}</span></h3>
        <pre class="action__args">{{ pretty(p.arguments) }}</pre>
        @if (p.outcome; as o) { <p class="note note--ok">{{ outcomeText(o) }}</p> }
        <ng-content select="[actions]" />
      </section>
    }
    @if (c.outcome; as o) {
      <p class="note note--ok">Done: {{ outcomeText(o) }}@if (o.url) { <a [href]="o.url">{{ o.url }}</a> }</p>
    }
    @if (c.citations?.length) {
      <section class="cites">
        <h3 class="cites__title">Cited</h3>
        <ul class="cites__list">@for (u of c.citations; track u) { <li>{{ u }}</li> }</ul>
      </section>
    }
  `,
  styles: `
    :host { display: grid; gap: var(--folio-space-3); }
    .turns { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); }
    .turn { display: grid; gap: var(--folio-space-1); max-inline-size: 62ch; }
    .turn--me { justify-self: end; text-align: end; }
    .turn__who { font-size: var(--folio-step--1); font-weight: 500; }
    .turn__text { margin: 0; white-space: pre-wrap; line-height: 1.5; padding: var(--folio-space-2) var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .turn--me .turn__text { background: color-mix(in oklab, var(--folio-text) 6%, transparent); text-align: start; }
    .action { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-accent); border-radius: var(--folio-radius-2); }
    .action__title { font-size: var(--folio-step-0); margin: 0; }
    .action__args { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; overflow-wrap: anywhere; }
    .cites__title { font-size: var(--folio-step--1); color: var(--folio-text-muted); font-weight: 500; margin: 0 0 var(--folio-space-1); }
    .cites__list { margin: 0; padding-inline-start: 1.2em; font-size: var(--folio-step--1); }
  `
})
export class Transcript {
  readonly conversation = input.required<Conversation>();

  pretty(args: string): string {
    try { return JSON.stringify(JSON.parse(args), null, 2); } catch { return args; }
  }

  outcomeText(o: ToolOutcome | PendingAction['outcome']): string {
    return o ? `${o.tool}: ${o.summary}` : '';
  }
}
