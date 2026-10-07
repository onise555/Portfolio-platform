import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { RevisionTable } from '../studio/revision-table';
import { Snapshot, StudioApi, problemText } from '../studio/studio-api';

/**
 * The piece's own history: every publish that changed it, and the way back - the same list,
 * table and calls the History screen offers for a piece, here beside the piece.
 *
 * Restoring brings back the blocks and the words; the address, the state and the publication
 * date stay as they are. Because it replaces what the editor shows, the editor is asked first
 * (`beforeRestore`), so unsaved work above is not lost without a word; afterwards the editor
 * reads the piece again. Naming a revision keeps it past the retention window.
 */
@Component({
  selector: 'folio-work-history',
  imports: [RevisionTable],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Revisions</h2>
      <p class="note">A revision is kept each time a publish changes the piece. Restoring brings back its blocks and words; the address and whether it is published stay as they are.</p>
      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      @if (snapshots(); as list) {
        <folio-revision-table [snapshots]="list" [labelled]="true" [busy]="busy()" [errors]="errors()"
          restoreNote="Replaces this piece's blocks and words with this revision."
          emptyText="No revisions yet. One is kept each time a publish changes the piece."
          (restore)="restore($event)" (label)="label($event.snapshot, $event.label)" />
      } @else if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else {
        <p class="empty">Reading the revisions…</p>
      }
    </section>
  `
})
export class WorkHistoryPanel {
  private readonly api = inject(StudioApi);

  readonly workItemId = input.required<string>();
  /** Asked before a restore replaces the editor's content; false keeps everything as it is. */
  readonly beforeRestore = input<() => Promise<boolean>>(() => Promise.resolve(true));
  readonly restored = output<void>();

  readonly snapshots = signal<Snapshot[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly errors = signal<Record<string, string>>({});
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    effect(() => { this.workItemId(); untracked(() => void this.load()); });
  }

  async load(): Promise<void> {
    this.loadError.set(null);
    try {
      this.snapshots.set(await firstValueFrom(this.api.workRevisions(this.workItemId())));
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  async restore(s: Snapshot): Promise<void> {
    if (!(await this.beforeRestore()())) return;
    await this.act(s, async () => {
      await firstValueFrom(this.api.restoreWorkRevision(this.workItemId(), s.id));
      this.restored.emit();
      return `Revision #${s.revision} is back.`;
    });
  }

  async label(s: Snapshot, label: string | null): Promise<void> {
    await this.act(s, async () => {
      await firstValueFrom(this.api.labelWorkRevision(this.workItemId(), s.id, label));
      return label ? `Revision #${s.revision} is labelled "${label}" and kept.` : `Revision #${s.revision} has no label now.`;
    });
  }

  private async act(s: Snapshot, work: () => Promise<string>): Promise<void> {
    this.busy.set(s.id);
    this.note.set(null);
    this.errors.update(e => ({ ...e, [s.id]: '' }));
    try {
      this.note.set({ text: await work(), bad: false });
      await this.load();
    } catch (e) {
      this.errors.update(x => ({ ...x, [s.id]: problemText(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
