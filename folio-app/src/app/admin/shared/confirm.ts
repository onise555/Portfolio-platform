import { Injectable, signal } from '@angular/core';

/** The question the shell draws: a title, what will happen, and the two answers. */
export interface ConfirmQuestion {
  title: string;
  text: string | null;
  yes: string;
  no: string;
  danger: boolean;
  answer: (yes: boolean) => void;
}

/**
 * A yes-or-no question before something that cannot be taken back in one click - the sheet's
 * dialog (section 14: "Move “Relay” to the bin?" with what it means, Keep it / Move to bin).
 * Any screen asks; the shell draws it once, the safe answer focused, Escape and a click outside
 * meaning no. The focus goes back where it was when the question is answered.
 *
 * ```ts
 * if (await this.confirm.ask({ title: `Move “${w.title}” to the bin?`, text: '…', yes: 'Move to bin', danger: true })) …
 * ```
 */
@Injectable({ providedIn: 'root' })
export class AdminConfirm {
  readonly question = signal<ConfirmQuestion | null>(null);

  ask(q: { title: string; text?: string; yes: string; no?: string; danger?: boolean }): Promise<boolean> {
    // One question at a time: one still open is answered no.
    this.question()?.answer(false);
    const back = typeof document !== 'undefined' ? document.activeElement as HTMLElement | null : null;
    return new Promise<boolean>(resolve => {
      this.question.set({
        title: q.title,
        text: q.text ?? null,
        yes: q.yes,
        no: q.no ?? 'Keep it',
        danger: q.danger ?? false,
        answer: (yes: boolean) => {
          this.question.set(null);
          resolve(yes);
          setTimeout(() => back?.focus?.());
        }
      });
    });
  }
}
