import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { WorkApi, WorkItemDto } from './work-api';

/**
 * Publish later: finished on a Thursday evening, live on Monday morning without anybody at a
 * keyboard. The owner picks a moment in their own time zone; it travels as an instant. When it
 * comes due the server checks the same things a publish does - a cover and at least one block -
 * so an incomplete piece is refused then rather than published incomplete; the panel says so.
 *
 * Only a draft can be scheduled: a published piece is already live, an archived one is retired.
 */
@Component({
  selector: 'folio-work-schedule',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">Publish later</h2>
      @if (item().state === 'Published') {
        <p class="note">It is already published.</p>
      } @else if (item().state === 'Archived') {
        <p class="note">An archived piece is not published again on a schedule.</p>
      } @else {
        @if (item().scheduledPublishAt; as at) {
          <p class="note note--ok">Goes live {{ at | date: 'EEEE d MMMM yyyy, HH:mm' }} (your time).</p>
        } @else {
          <p class="note">Not scheduled. At the time you choose it is published, if it then has a cover and at least one block.</p>
        }
        <div class="actions">
          <label class="field">
            <span class="field__label">When <em>your time zone</em></span>
            <input class="input" type="datetime-local" [min]="minimum()" [value]="when()" (input)="when.set(asInput($event).value)" />
          </label>
        </div>
        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="schedule()" [disabled]="busy() || !when()">{{ item().scheduledPublishAt ? 'Move it to this time' : 'Schedule' }}</button>
          @if (item().scheduledPublishAt) {
            <button class="button button--quiet" type="button" (click)="cancel()" [disabled]="busy()">Cancel the schedule</button>
          }
        </div>
      }
    </section>
  `
})
export class WorkSchedulePanel {
  private readonly api = inject(WorkApi);

  readonly item = input.required<WorkItemDto>();
  readonly saved = output<void>();

  readonly when = signal('');
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  /** Now, in the shape a datetime-local input takes. */
  readonly minimum = computed(() => local(new Date()));

  async schedule(): Promise<void> {
    const picked = new Date(this.when());
    if (Number.isNaN(picked.getTime())) return;
    await this.run(() => this.api.schedule(this.item().id, picked.toISOString()), 'Scheduled.');
  }

  async cancel(): Promise<void> {
    await this.run(() => this.api.cancelSchedule(this.item().id), 'The schedule is cancelled. It stays a draft.');
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(call: () => ReturnType<WorkApi['cancelSchedule']>, done: string): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await firstValueFrom(call());
      this.note.set({ text: done, bad: false });
      this.when.set('');
      this.saved.emit();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally { this.busy.set(false); }
  }
}

function local(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
