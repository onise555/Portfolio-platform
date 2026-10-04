import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { WritableSignal } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';

/**
 * A data-bound view has three states, never one null: it is loading, it is ready with a value,
 * or it failed with the server's problem. Every list and every read on the system screens is
 * one of these, and `load` is the one way they move between the states.
 */
export type Remote<T> =
  | { state: 'loading' }
  | { state: 'ready'; value: T }
  | { state: 'error'; problem: ApiProblem };

export const loading = { state: 'loading' } as const;

/** Runs the call and settles the signal; a failure is kept as the problem, not thrown. */
export async function load<T>(target: WritableSignal<Remote<T>>, call: Observable<T>): Promise<void> {
  target.set(loading);
  try {
    target.set({ state: 'ready', value: await firstValueFrom(call) });
  } catch (e) {
    target.set({ state: 'error', problem: asProblem(e) });
  }
}

/** The value when ready, for `@if (ready(x()); as v)` in a template; null otherwise. */
export function ready<T>(r: Remote<T>): T | null {
  return r.state === 'ready' ? r.value : null;
}

/** Whatever was thrown, as the problem the screens show: the server's sentence first. */
export function asProblem(e: unknown): ApiProblem {
  const p = (e ?? {}) as Partial<ApiProblem>;
  return {
    status: p.status ?? 0,
    title: p.title ?? 'That did not go through.',
    detail: p.detail ?? null,
    code: p.code ?? 'client.unknown',
    traceId: p.traceId
  };
}

/** The one sentence a refusal is shown as: the detail names cause and remedy; the title is the fallback. */
export function say(e: unknown): string {
  const p = asProblem(e);
  if (p.code === 'network.unavailable') return 'The API did not answer; check that it is running and try again.';
  if (p.code === 'auth.required') return 'The session has ended; sign in again to continue.';
  return p.detail || p.title;
}

/**
 * The loading and failed states of a remote value, drawn the same way on every screen. The
 * ready state is the screen's own: it comes right after this, guarded by `ready()`.
 */
@Component({
  selector: 'folio-remote-note',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @switch (remote().state) {
      @case ('loading') { <p class="empty">{{ what() ? 'Loading ' + what() + '…' : 'Loading…' }}</p> }
      @case ('error') {
        <p class="note note--bad" role="alert">
          {{ message() }}
          <button type="button" class="retry" (click)="retry.emit()">Try again</button>
        </p>
      }
    }
  `,
  styles: `
    .empty { color: var(--folio-text-muted); }
    .note { margin: 0; font-size: var(--folio-step--1); }
    .note--bad { color: var(--folio-accent); }
    .retry { font: inherit; color: var(--folio-text); background: none; border: 0; padding: 0 var(--folio-space-2); min-block-size: 44px; cursor: pointer; text-decoration: underline; text-underline-offset: 0.18em; }
    .retry:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
  `
})
export class RemoteNote {
  readonly remote = input.required<Remote<unknown>>();
  readonly what = input<string>('');
  readonly retry = output<void>();

  message(): string {
    const r = this.remote();
    return r.state === 'error' ? say(r.problem) : '';
  }
}
