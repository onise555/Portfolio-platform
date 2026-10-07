import { DestroyRef, Injectable, PLATFORM_ID, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { CanDeactivateFn } from '@angular/router';

/** A screen that can be left with work unsent. */
export interface Unsaved { askLeave(): boolean | Promise<boolean> }

/**
 * `canDeactivate` for every editing route: the screen decides, so a screen with nothing unsent
 * lets the owner go without a word.
 */
export const leaveUnsaved: CanDeactivateFn<Unsaved> = screen => screen?.askLeave?.() ?? true;

/**
 * The one question the admin asks before throwing work away. The shell draws it as a dialog -
 * not the browser's `confirm()`, which cannot say what would be lost and looks like an error -
 * and whoever asked waits for the answer.
 */
@Injectable({ providedIn: 'root' })
export class UnsavedPrompt {
  /** What is being asked, while it is; null when nothing is. */
  readonly question = signal<{ what: string; answer: (leave: boolean) => void } | null>(null);

  ask(what: string): Promise<boolean> {
    // A second question while one is open answers the first with "stay": one dialog at a time.
    this.question()?.answer(false);
    return new Promise<boolean>(resolve => this.question.set({
      what,
      answer: leave => { this.question.set(null); resolve(leave); }
    }));
  }
}

/**
 * What an editing screen needs to protect its unsent work, in one call from its constructor:
 *
 * ```ts
 * private readonly guard = unsavedGuard(() => this.dirty(), 'the changes to this piece');
 * // or, to name what is unsent: unsavedGuard(() => this.dirty(), () => `changes to ${this.unsentParts()}`)
 * askLeave() { return this.guard.ask(); }
 * ```
 *
 * In-app navigation asks through `UnsavedPrompt` (with `leaveUnsaved` on the route); closing or
 * reloading the tab gets the browser's own prompt, which is the only one a page may show then.
 */
export function unsavedGuard(dirty: () => boolean, what: string | (() => string) = 'your changes') {
  const say = () => (typeof what === 'function' ? what() : what);
  const prompt = inject(UnsavedPrompt);
  if (isPlatformBrowser(inject(PLATFORM_ID))) {
    const onUnload = (e: BeforeUnloadEvent) => { if (dirty()) e.preventDefault(); };
    window.addEventListener('beforeunload', onUnload);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('beforeunload', onUnload));
  }
  return {
    /** True to leave; asks only when something is unsent. */
    ask: (): boolean | Promise<boolean> => (dirty() ? prompt.ask(say()) : true),
    /** For an in-screen action that would discard the edits, such as switching the item. */
    confirmDiscard: (): Promise<boolean> => (dirty() ? prompt.ask(say()) : Promise.resolve(true))
  };
}
