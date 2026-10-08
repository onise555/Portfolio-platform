import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { copyText } from '../auth/password-tools';

/**
 * Ten recovery codes, shown the one time the server hands them over: when the authenticator app
 * is turned on, and when a new set is made. Each works once, in place of the app's code, at
 * sign-in. They are numbered so a person crossing one off on paper can say which; they can be
 * copied as a block or saved as a text file, and the sheet stays until the owner says they have
 * kept them, because the server never shows them again.
 */
@Component({
  selector: 'folio-recovery-codes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="rc" role="region" aria-label="Recovery codes">
      <p class="note note--ok" role="status">{{ lead() }}</p>
      <ol class="rc__list">
        @for (c of codes(); track c) { <li><code>{{ c }}</code></li> }
      </ol>
      <p class="field__help">Each works once, in place of the app's code, when you sign in. Keep them apart from the phone, in a password manager or on paper. They are not shown again.</p>
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="copyAll()">{{ copied() ? 'Copied' : 'Copy all ten' }}</button>
        <button class="button button--quiet" type="button" (click)="save()">Save as a text file</button>
        <button class="button" type="button" (click)="kept.emit()">I have kept them</button>
      </div>
      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
    </div>
  `,
  styles: `
    .rc { display: grid; gap: var(--folio-space-3); padding: 16px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-raised); }
    @media (min-width: 600px) { .rc { padding: 20px 22px; } }
    .rc__list { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px 20px; counter-reset: rc; }
    .rc__list li { display: flex; align-items: baseline; gap: 10px; min-inline-size: 0; counter-increment: rc; }
    .rc__list li::before { content: counter(rc, decimal-leading-zero); font-size: 0.75rem; color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
    .rc__list code { font-family: var(--folio-font-mono); font-size: 0.9375rem; letter-spacing: 0.04em; color: var(--folio-text-title); user-select: all; overflow-wrap: anywhere; }
  `
})
export class RecoveryCodesSheet {
  readonly codes = input.required<string[]>();
  readonly lead = input('Ten recovery codes, shown this once.');
  /** What the file says they are for: the site's name. */
  readonly issuer = input('Folio');
  readonly kept = output<void>();

  readonly copied = signal(false);
  readonly problem = signal<string | null>(null);

  async copyAll(): Promise<void> {
    if (await copyText(this.codes().join('\n'))) {
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 2000);
    } else {
      this.problem.set('The clipboard is not available here; select the codes and copy them instead.');
    }
  }

  save(): void {
    const day = new Date().toISOString().slice(0, 10);
    const text = [`Recovery codes for ${this.issuer()}`, `Made ${day}. Each works once, in place of the authenticator app's code.`, '',
      ...this.codes().map((c, i) => `${String(i + 1).padStart(2, '0')}  ${c}`), ''].join('\n');
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = `recovery-codes-${day}.txt`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
