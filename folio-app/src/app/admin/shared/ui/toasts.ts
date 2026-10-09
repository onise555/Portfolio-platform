import { ChangeDetectionStrategy, Component, Injectable, inject, signal } from '@angular/core';
import { Icon } from 'design';

/** One short message after an action: what happened, and - where it can be - a way back. */
export interface Toast {
  id: number;
  text: string;
  tone: 'ok' | 'bad';
  /** "Undo" (or another word) and what it does; the toast closes when it is pressed. */
  action?: { label: string; run: () => void };
}

/**
 * The admin's toasts. A screen says `toasts.ok('Saved')` or `toasts.bad('Not saved: …')`; the
 * host draws them in the bottom-right corner, four seconds each (eight with an action, so there
 * is time to reach Undo), and a pointer or focus on one holds it.
 */
@Injectable({ providedIn: 'root' })
export class Toasts {
  readonly list = signal<Toast[]>([]);
  private next = 1;
  private readonly timers = new Map<number, ReturnType<typeof setTimeout>>();

  ok(text: string, action?: Toast['action']): number { return this.show({ text, tone: 'ok', action }); }
  bad(text: string, action?: Toast['action']): number { return this.show({ text, tone: 'bad', action }); }

  show(t: Omit<Toast, 'id'>): number {
    const id = this.next++;
    this.list.update(l => [...l.slice(-2), { ...t, id }]);
    this.arm(id, t.action ? 8000 : 4000);
    return id;
  }

  dismiss(id: number): void {
    clearTimeout(this.timers.get(id));
    this.timers.delete(id);
    this.list.update(l => l.filter(t => t.id !== id));
  }

  /** Held while the pointer or the focus is on it; let go, it runs out again. */
  hold(id: number): void { clearTimeout(this.timers.get(id)); this.timers.delete(id); }
  release(id: number): void { if (this.list().some(t => t.id === id)) this.arm(id, 3000); }

  private arm(id: number, ms: number): void {
    clearTimeout(this.timers.get(id));
    this.timers.set(id, setTimeout(() => this.dismiss(id), ms));
  }
}

/**
 * Where the toasts are drawn. Mounted once, in the shell: `<folio-admin-toasts />`.
 * A live region, so a screen reader hears each as it arrives.
 */
@Component({
  selector: 'folio-admin-toasts',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ol class="toasts" aria-live="polite" aria-relevant="additions">
      @for (t of toasts.list(); track t.id) {
        <li class="toast" [class.toast--bad]="t.tone === 'bad'" (mouseenter)="toasts.hold(t.id)" (mouseleave)="toasts.release(t.id)"
            (focusin)="toasts.hold(t.id)" (focusout)="toasts.release(t.id)">
          <folio-icon class="toast__i" [name]="t.tone === 'bad' ? 'alert' : 'check'" />
          <span class="toast__text">{{ t.text }}</span>
          @if (t.action; as a) {
            <button class="toast__act" type="button" (click)="a.run(); toasts.dismiss(t.id)">{{ a.label }}</button>
          }
          <button class="toast__close" type="button" (click)="toasts.dismiss(t.id)"><folio-icon name="close" label="Dismiss" /></button>
        </li>
      }
    </ol>
  `,
  styles: `
    .toasts {
      position: fixed; z-index: 70; inset-inline: var(--folio-space-3); inset-block-end: var(--folio-space-3);
      display: grid; gap: var(--folio-space-2); justify-items: end;
      margin: 0; padding: 0; list-style: none; pointer-events: none;
    }
    @media (min-width: 600px) { .toasts { inset-inline-start: auto; inset-inline-end: var(--folio-space-4); inset-block-end: var(--folio-space-4); } }
    /* The sheet's toast: the ink, the paper's colour for the words, a mark for what happened. */
    .toast {
      pointer-events: auto;
      display: flex; align-items: center; gap: 10px;
      inline-size: min(26rem, 100%); min-block-size: 44px; padding: 4px 4px 4px 12px;
      border: 0; border-radius: 10px;
      background: var(--folio-text-title); color: var(--folio-bg);
      box-shadow: var(--folio-shadow-float);
      font-size: 14px; font-weight: 500; line-height: 1.4;
      animation: toast-in var(--folio-duration-medium) var(--folio-ease) both;
    }
    @keyframes toast-in { from { translate: 0 8px; opacity: 0; } to { translate: 0 0; opacity: 1; } }
    .toast__i { flex-shrink: 0; font-size: 16px; }
    .toast__text { flex: 1; min-inline-size: 0; padding-block: 6px; }
    .toast__act, .toast__close {
      display: inline-grid; place-items: center; min-block-size: 36px; padding: 0 12px; flex-shrink: 0;
      border: 0; border-radius: var(--folio-radius-control, 8px); background: none; cursor: pointer;
      font: inherit; font-size: 14px; font-weight: 600; color: inherit; text-decoration: underline; text-underline-offset: 3px;
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    .toast__close { inline-size: 36px; padding: 0; color: inherit; opacity: 0.7; font-size: 16px; text-decoration: none; }
    .toast__act:hover, .toast__close:hover { background: color-mix(in oklab, var(--folio-bg) 14%, transparent); opacity: 1; }
    .toast__act:focus-visible, .toast__close:focus-visible { outline: 2px solid var(--folio-bg); outline-offset: -2px; }
    @media (prefers-reduced-motion: reduce) { .toast { animation: none; } }
  `
})
export class ToastHost {
  readonly toasts = inject(Toasts);
}
