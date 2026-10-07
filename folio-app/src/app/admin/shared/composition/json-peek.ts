import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

/**
 * A spec as the API holds it, read-only, folded away. For debugging and for a support thread,
 * never for editing: every value it shows has a control in the form above it. Copy puts the
 * text on the clipboard so it can be pasted into a bug report as it stands.
 */
@Component({
  selector: 'folio-json-peek',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    <details class="spec__disclose">
      <summary class="field__label">Advanced: view JSON <em>read-only</em></summary>
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="copy()">Copy</button>
        @if (copied(); as c) { <span class="note" role="status">{{ c }}</span> }
      </div>
      <pre class="peek">{{ text() }}</pre>
    </details>
  `,
  styles: `
    .peek { margin: var(--folio-space-2) 0 0; padding: var(--folio-space-3); background: var(--folio-bg); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; word-break: break-word; max-block-size: 20rem; overflow: auto; }
  `
})
export class JsonPeek {
  readonly value = input<unknown>(null);
  readonly copied = signal<string | null>(null);
  readonly text = computed(() => (this.value() == null ? 'null' : JSON.stringify(this.value(), null, 2)));

  async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.text());
      this.copied.set('Copied.');
    } catch {
      this.copied.set('The browser did not allow copying; select the text instead.');
    }
  }
}
