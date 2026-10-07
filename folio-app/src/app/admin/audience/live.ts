import { DestroyRef, PLATFORM_ID, inject } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';

/**
 * Keeps a screen current without a reload: `refresh` runs when the owner comes back to the tab
 * (focus or the tab becoming visible again) and every `everyMs` while it is in view. A hidden
 * tab asks nothing, and two triggers arriving together (focus and visibility fire as a pair)
 * run it once. Call from a constructor; it stops when the screen is left.
 */
export function whileWatched(refresh: () => void, everyMs = 60_000): void {
  if (!isPlatformBrowser(inject(PLATFORM_ID))) return;
  let last = Date.now();
  const run = () => {
    if (document.visibilityState !== 'visible' || Date.now() - last < 5_000) return;
    last = Date.now();
    refresh();
  };
  const timer = setInterval(run, everyMs);
  document.addEventListener('visibilitychange', run);
  window.addEventListener('focus', run);
  inject(DestroyRef).onDestroy(() => {
    clearInterval(timer);
    document.removeEventListener('visibilitychange', run);
    window.removeEventListener('focus', run);
  });
}
