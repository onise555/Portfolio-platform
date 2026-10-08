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

  toggle(): void {
    this.set(this.mode() === 'dark' ? 'light' : 'dark');
  }

  set(mode: ThemeMode): void {
    this.mode.set(mode);
    const root = this.document.documentElement;
    if (mode === 'dark') root.setAttribute('data-theme', 'dark');
    else root.removeAttribute('data-theme');
    if (!this.inBrowser) return;
    try { localStorage.setItem(KEY, mode); } catch { /* private mode: the choice lasts the visit */ }
  }
}
