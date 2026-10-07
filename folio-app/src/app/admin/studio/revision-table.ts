import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { AdminSession } from '../admin-session';
import { STUDIO_LIMITS, Snapshot } from './studio-api';

/**
 * One history as a table: revision, label, when and by whom, and what can be done to a row -
 * name it, or put it back. Shared by the portfolio's, each piece's and each theme's history, which
 * the API keeps the same shape for.
 *
 * The first row is what is there now, so it says so instead of offering a restore that would
 * change nothing. Restoring asks twice, because it overwrites what is there now; the second
 * button says what will happen in the words the API uses for that history (`restoreNote`).
 * Labelling is offered only where the API has a label route (`labelled`): a label is what keeps a
 * revision past the retention window, so it is worth one click. Who wrote a revision is named from
 * `authors` (user id to name) when the host has them, and as "you" for the signed-in owner. The
 * parent makes the calls and passes back which row is busy and what went wrong where, so the
 * refusal shows beside the row it belongs to.
 */
@Component({
  selector: 'folio-revision-table',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @if (snapshots().length) {
      <table class="table">
        <thead><tr><th>Revision</th><th>Label</th><th>Written</th><th></th></tr></thead>
        <tbody>
          @for (s of snapshots(); track s.id; let first = $first) {
            <tr>
              <td>#{{ s.revision }}</td>
              <td>
                @if (editing() === s.id) {
                  <span class="actions">
                    <input class="input" [value]="draft()" (input)="draft.set(asInput($event).value)" [attr.maxlength]="limit"
                      aria-label="Label" placeholder="before the rewrite" />
                    <button class="button" type="button" (click)="saveLabel(s)" [disabled]="busy() === s.id || draft().trim().length > limit">Save</button>
                    <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
                  </span>
                } @else {
                  {{ s.label || '—' }}
                  @if (labelled()) {
                    <button class="button button--quiet" type="button" (click)="startLabel(s)">{{ s.label ? 'Rename' : 'Label' }}</button>
                  }
                }
              </td>
              <td>{{ s.createdAt | date: 'd MMM yyyy, HH:mm' }}@if (author(s); as a) { <br /><small class="note">by {{ a }}</small> }</td>
              <td class="actions">
                @if (first) {
                  <span class="note">Current version</span>
                } @else if (confirming() === s.id) {
                  <span class="note">{{ restoreNote() }}</span>
                  <button class="button button--danger" type="button" (click)="restore.emit(s); confirming.set(null)" [disabled]="busy() === s.id">Yes, restore #{{ s.revision }}</button>
                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                } @else {
                  <button class="button button--quiet" type="button" (click)="confirming.set(s.id)" [disabled]="busy() !== null">Restore</button>
                }
                @if (errors()[s.id]; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
              </td>
            </tr>
          }
        </tbody>
      </table>
    } @else {
      <p class="empty">{{ emptyText() }}</p>
    }
  `
})
export class RevisionTable {
  private readonly session = inject(AdminSession);

  readonly snapshots = input.required<Snapshot[]>();
  readonly labelled = input(false);
  readonly busy = input<string | null>(null);
  readonly errors = input<Record<string, string>>({});
  readonly restoreNote = input('This replaces what is there now.');
  readonly emptyText = input('No revisions yet. One is written on every publish that changes something.');
  /** Names by user id, when the host has them; without them only "you" is named. */
  readonly authors = input<Record<string, string>>({});

  readonly restore = output<Snapshot>();
  readonly label = output<{ snapshot: Snapshot; label: string | null }>();

  readonly limit = STUDIO_LIMITS.snapshotLabel;
  readonly confirming = signal<string | null>(null);
  readonly editing = signal<string | null>(null);
  readonly draft = signal('');

  startLabel(s: Snapshot): void {
    this.draft.set(s.label ?? '');
    this.editing.set(s.id);
  }

  saveLabel(s: Snapshot): void {
    const text = this.draft().trim();
    this.label.emit({ snapshot: s, label: text || null });
    this.editing.set(null);
  }

  /** Who wrote it: a name the host passed, "you" for the signed-in owner, or nothing. */
  author(s: Snapshot): string | null {
    const named = this.authors()[s.authorId];
    if (named) return named;
    return s.authorId && s.authorId === this.session.user()?.userId ? 'you' : null;
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
