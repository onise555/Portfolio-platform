import { ChangeDetectionStrategy, Component, Signal, computed, input, output, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Observable, catchError, concat, map, of, switchMap } from 'rxjs';
import { ApiProblem } from '../../core/api/models';

/**
 * A value that comes from the API: loading, ready or failed, never one null that could mean
 * any of the three. Every data-bound view in the audience screens is one of these.
 */
export type Remote<T> =
  | { state: 'loading' }
  | { state: 'ready'; value: T }
  | { state: 'error'; problem: ApiProblem };

/**
 * A `Remote<T>` that follows its inputs: when `deps` changes, or `reload()` is called, the
 * value goes back to loading and the fetch runs again. A fetch that answers `null` for its
 * inputs (no portfolio yet, no id in the route) stays loading. Call inside an injection
 * context, as it uses `toSignal`.
 */
export function remote<D, T>(deps: () => D, fetch: (d: D) => Observable<T> | null): { value: Signal<Remote<T>>; reload: () => void } {
  const tick = signal(0);
  const loading: Remote<T> = { state: 'loading' };
  const value = toSignal(
    toObservable(computed(() => ({ d: deps(), n: tick() }))).pipe(
      switchMap(({ d }) => {
        const source = fetch(d);
        if (!source) return of(loading);
        return concat(
          of(loading),
          source.pipe(
            map((v): Remote<T> => ({ state: 'ready', value: v })),
            catchError((e: ApiProblem) => of<Remote<T>>({ state: 'error', problem: e }))
          )
        );
      })
    ),
    { initialValue: loading }
  );
  return { value, reload: () => tick.update(n => n + 1) };
}

/** The two states a list has before it has rows: loading, or a problem with the way to retry. */
@Component({
  selector: 'folio-remote-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (problem(); as p) {
      <div class="remote remote--problem" role="alert">
        <p class="remote__text">{{ p.detail || p.title }}</p>
        <button class="button button--quiet" type="button" (click)="retry.emit()">Try again</button>
      </div>
    } @else {
      <p class="remote remote--loading" aria-busy="true">{{ loading() }}</p>
    }
  `,
  styles: `
    .remote { color: var(--folio-text-muted); margin: 0; display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-3); }
    .remote__text { margin: 0; color: var(--folio-accent); }
    .button { display: inline-flex; align-items: center; font: inherit; font-weight: 500; font-size: var(--folio-step--1); padding: 0 var(--folio-space-3); min-block-size: 44px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: transparent; color: var(--folio-text); cursor: pointer; }
    .button:hover { border-color: var(--folio-text); }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class RemoteState {
  readonly problem = input<ApiProblem | null>(null);
  readonly loading = input('Loading…');
  readonly retry = output<void>();
}
