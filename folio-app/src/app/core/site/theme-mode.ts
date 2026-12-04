import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark';
const KEY = 'folio-theme';

/**
 * Light or dark, the reader's choice. Until the reader chooses, the site opens the way the owner's
 * theme says (its DefaultScheme: light, dark, or the reader's device); the other is one press away
 * in the header. The choice is kept in this browser; index.html reads it, and the owner's opening
 * from `data-opens` on the root, before the first paint, so neither flashes the other.
 */
@Injectable({ providedIn: 'root' })
export class ThemeModeStore {
  private readonly document = inject(DOCUMENT);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly mode = signal<ThemeMode>(
    this.document.documentElement.getAttribute('data-theme') === 'dark' ? 'dark' : 'light'
  );

  /**
   * The owner's opening palette, for a reader who has not chosen one. On the server it is part of
   * the render: a theme that opens dark is dark in the HTML. `data-opens` tells index.html's
   * first-paint script, which also resolves "the reader's device" - the server cannot see it - and
   * gives way to a choice already kept in this browser.
   */
  followOwner(scheme: string | null | undefined): void {
    const opens = scheme === 'Dark' ? 'dark' : scheme === 'System' ? 'system' : 'light';
    this.document.documentElement.setAttribute('data-opens', opens);
    if (this.chosen()) return;
    const view = this.inBrowser ? this.document.defaultView : null;
    const night = opens === 'dark' || (opens === 'system' && !!view?.matchMedia('(prefers-color-scheme: dark)').matches);
    const mode: ThemeMode = night ? 'dark' : 'light';
    // Not kept: the owner's opening is not the reader's choice, and keeping it would make it one.
    if (mode !== this.mode()) this.apply(mode, false);
  }

  /** Whether the reader chose a palette in this browser. Never on the server, which cannot know. */
  private chosen(): boolean {
    if (!this.inBrowser) return false;
    try {
      const kept = localStorage.getItem(KEY);
      return kept === 'light' || kept === 'dark';
    } catch {
      return false;
    }
  }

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
      // No edge: the colours still change in one step, nothing fading on its own afterwards.
      const root = this.document.documentElement;
      root.classList.add('theme-still');
      this.apply(mode);
      if (!view) { root.classList.remove('theme-still'); return; }
      void view.getComputedStyle(root).color;
      view.requestAnimationFrame(() => root.classList.remove('theme-still'));
      return;
    }
    const root = this.document.documentElement;
    root.classList.add('theme-wipe');
    // The update is synchronous. Rendering is held while it runs, so waiting in it for a frame (as
    // the first version did) waited for the browser's 4s timeout and lost the edge. With every
    // transition off under .theme-wipe, the header's icon has turned when the new picture is taken.
    const wipe = doc.startViewTransition(() => {
      this.apply(mode);
    });
    wipe.ready.catch(() => { /* a hidden tab skips the picture; the theme is applied either way */ });
    wipe.finished.catch(() => undefined).finally(() => root.classList.remove('theme-wipe'));
  }

  private apply(mode: ThemeMode, keep = true): void {
    this.mode.set(mode);
    const root = this.document.documentElement;
    if (mode === 'dark') root.setAttribute('data-theme', 'dark');
    else root.removeAttribute('data-theme');
    if (!this.inBrowser || !keep) return;
    try { localStorage.setItem(KEY, mode); } catch { /* private mode: the choice lasts the visit */ }
  }
}
