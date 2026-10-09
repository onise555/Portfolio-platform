import { ChangeDetectionStrategy, Component, Injectable, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { LIMITS, SiteApi, problemText } from '../site/site-api';

/**
 * The pieces the front page leads with - the portfolio's showcase - as one list the work list
 * and the work editor share, so pinning in one place shows in the other without a reload.
 *
 * The showcase is saved whole (`PUT …/showcase`, at most four, no repeats), so a pin is a read of
 * the current list and a write of it with one piece added or taken out. Reading first means a
 * pin made here does not undo an arrangement made on the Showcase screen a minute ago.
 */
@Injectable({ providedIn: 'root' })
export class ShowcaseStore {
  private readonly admin = inject(AdminApi);
  private readonly site = inject(SiteApi);
  private readonly session = inject(AdminSession);

  /** The pinned pieces in order, or null until read. */
  readonly ids = signal<string[] | null>(null);
  readonly max = LIMITS.showcase;
  private reading: Promise<void> | null = null;

  /** Reads the list once; later calls wait for the same read. */
  ensure(): Promise<void> {
    if (this.ids() !== null) return Promise.resolve();
    return (this.reading ??= this.refresh().finally(() => { this.reading = null; }));
  }

  async refresh(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const p = await firstValueFrom(this.admin.portfolio(id));
    this.ids.set([...p.content.showcase]);
  }

  /** Pins or unpins one piece; answers what to say, or throws the API's refusal. */
  async toggle(workItemId: string): Promise<string> {
    const portfolio = this.session.portfolio()?.id;
    if (!portfolio) throw { title: 'There is no portfolio yet.' };
    await this.refresh();
    const now = this.ids() ?? [];
    if (now.includes(workItemId)) {
      await firstValueFrom(this.site.setShowcase(portfolio, now.filter(x => x !== workItemId)));
      this.ids.set(now.filter(x => x !== workItemId));
      return 'Taken off the front page.';
    }
    if (now.length >= this.max) throw { title: `The front page already leads with ${this.max} pieces. Unpin one first, or rearrange them under Site → Showcase.` };
    await firstValueFrom(this.site.setShowcase(portfolio, [...now, workItemId]));
    this.ids.set([...now, workItemId]);
    return 'Pinned to the front page.';
  }
}

/**
 * "Pin to front": one button that puts a piece among the few the front page leads with, or takes
 * it off. Shown on each row of the work list and in the work editor. A draft can be pinned; it
 * appears on the front page once it is published.
 */
@Component({
  selector: 'folio-work-pin',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @if (store.ids(); as ids) {
      @if (detail()) {
        <!-- In the editor's rail: where it stands, then the one button, the width of the card. -->
        <span class="pin">
          <span class="note">{{ pinned() ? 'On the front page, ' + place() + ' of ' + ids.length + '.' : ids.length + ' of ' + store.max + ' places taken.' }}
            <a routerLink="/admin/site/showcase">Arrange</a></span>
          <button class="button button--quiet button--small pin__b" type="button" (click)="toggle()" [disabled]="busy()" [attr.aria-pressed]="pinned()">
            {{ pinned() ? 'Unpin from the front page' : 'Pin to the front page' }}
          </button>
          @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </span>
      } @else {
        <span class="actions">
          <button class="button button--quiet" type="button" (click)="toggle()" [disabled]="busy()" [attr.aria-pressed]="pinned()">
            {{ pinned() ? 'Unpin from front' : 'Pin to front' }}
          </button>
          @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </span>
      }
    } @else if (failed()) {
      <span class="note note--bad">The front page's pieces could not be read. <button class="button button--quiet" type="button" (click)="load()">Try again</button></span>
    }
  `,
  styles: `
    .pin { display: grid; gap: 10px; }
    .pin__b { inline-size: 100%; }
  `
})
export class WorkPin {
  readonly store = inject(ShowcaseStore);

  readonly workItemId = input.required<string>();
  /** Say where it stands and link to the arrangement, not just the button. */
  readonly detail = input(false);

  readonly busy = signal(false);
  readonly failed = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly pinned = computed(() => (this.store.ids() ?? []).includes(this.workItemId()));
  readonly place = computed(() => (this.store.ids() ?? []).indexOf(this.workItemId()) + 1);

  constructor() { void this.load(); }

  async load(): Promise<void> {
    this.failed.set(false);
    try { await this.store.ensure(); } catch { this.failed.set(true); }
  }

  async toggle(): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      this.note.set({ text: await this.store.toggle(this.workItemId()), bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}
