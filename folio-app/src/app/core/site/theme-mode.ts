import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark';
const KEY = 'folio-theme';

/**
 * Light or dark, the reader's choice. The site is light by default - the owner's call - and the
 * night is one press away in the header. The choice is kept in this browser; index.html reads it
 * before the first paint, so a reader who chose the night never sees a flash of day.
 */
@Injectable({ providedIn: 'root' })
export class ThemeModeStore {
  private readonly document = inject(DOCUMENT);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly mode = signal<ThemeMode>(
    this.document.documentElement.getAttribute('data-theme') === 'dark' ? 'dark' : 'light'
  );

  /** The header's press: the new theme rises from the bottom over the old one (the sheet's dusk). */
  toggle(): void {
    this.set(this.mode() === 'dark' ? 'light' : 'dark', true);
  }

  set(mode: ThemeMode, animate = false): void {
    const view = this.inBrowser ? this.document.defaultView : null;
    const doc = this.document as Document & {
      startViewTransition?: (update: () => Promise<void> | void) => { ready: Promise<void>; finished: Promise<void> };
    };
    const still = view?.matchMedia('(prefers-reduced-motion: reduce)').matches ?? true;
    if (!animate || mode === this.mode() || !doc.startViewTransition || still) {
      this.apply(mode);
      return;
    }
    const root = this.document.documentElement;
    root.classList.add('theme-wipe');
    // One frame inside the update, so the header's icon has turned before the new picture is taken.
    const wipe = doc.startViewTransition(() => {
      this.apply(mode);
      return new Promise<void>(done => view!.requestAnimationFrame(() => done()));
    });
    wipe.ready.catch(() => { /* a hidden tab skips the picture; the theme is applied either way */ });
    wipe.finished.catch(() => undefined).finally(() => root.classList.remove('theme-wipe'));
  }

  private apply(mode: ThemeMode): void {
    this.mode.set(mode);
    const root = this.document.documentElement;
    if (mode === 'dark') root.setAttribute('data-theme', 'dark');
    else root.removeAttribute('data-theme');
    if (!this.inBrowser) return;
    try { localStorage.setItem(KEY, mode); } catch { /* private mode: the choice lasts the visit */ }
  }
}
