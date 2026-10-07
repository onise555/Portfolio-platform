import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { ChipOption, ChipPicker } from '../shared/chip-picker';
import { Tag, WorkApi, WorkItemDto } from './work-api';

/**
 * A piece's tags, chosen from the shared vocabulary as chips and saved as one list. Tags are what
 * a Work band filters by and what `?tags=` finds, so they are kept apart from the basics: a
 * retag does not touch the title somebody else may be editing. A tag that is not in the
 * vocabulary yet can be added from the filter: it joins the shared list and is chosen at once.
 *
 * The piece is read again whenever another panel saves; the picks made here and not yet saved
 * survive that read - the chips follow the server only while they still match what it held.
 */
@Component({
  selector: 'folio-work-tags',
  imports: [ChipPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Tags</h2>
      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      <folio-chip-picker [options]="options()" [value]="chosen()" label="Tags" noun="tag" [create]="create" empty="No tags yet." (changed)="chosen.set($event)" />
      @if (!tags().length && loaded()) { <p class="note">No tags exist yet. Open Add, type a tag and add it.</p> }
      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
      <div class="actions">
        <button class="button" type="button" (click)="save()" [disabled]="busy() || !changed()">Save the tags</button>
        @if (changed()) { <span class="note">Unsaved changes.</span> }
      </div>
    </section>
  `
})
export class WorkTagsPanel {
  private readonly api = inject(WorkApi);

  readonly item = input.required<WorkItemDto>();
  readonly saved = output<void>();

  readonly tags = signal<Tag[]>([]);
  readonly loaded = signal(false);
  readonly problem = signal<string | null>(null);
  readonly chosen = signal<string[]>([]);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly options = computed<ChipOption[]>(() => this.tags().map(t => ({ id: t.id, name: t.name, note: '#' + t.slug })));
  readonly changed = computed(() => [...this.chosen()].sort().join() !== [...this.item().tagIds].sort().join());
  /** The list the chips were last set from. */
  private base: string[] = [];

  /** Adds a tag to the shared vocabulary, for the picker's "Add as a new tag". */
  readonly create = async (name: string): Promise<ChipOption | null> => {
    const id = await firstValueFrom(this.api.createTag(name));
    const tags = await firstValueFrom(this.api.tags());
    this.tags.set(tags);
    const made = tags.find(t => t.id === id);
    return made ? { id: made.id, name: made.name, note: '#' + made.slug } : null;
  };

  constructor() {
    effect(() => {
      const next = [...this.item().tagIds];
      untracked(() => {
        if (!this.changedFrom(this.base)) this.chosen.set(next);
        this.base = next;
      });
    });
    void this.load();
  }

  async save(): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.setTags(this.item().id, this.chosen()));
      this.note.set({ text: 'The tags are saved.', bad: false });
      this.saved.emit();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }

  private changedFrom(list: string[]): boolean {
    return [...this.chosen()].sort().join() !== [...list].sort().join();
  }

  private async load(): Promise<void> {
    try { this.tags.set(await firstValueFrom(this.api.tags())); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(`The tags could not be read: ${p.detail || p.title}`);
    } finally { this.loaded.set(true); }
  }
}
