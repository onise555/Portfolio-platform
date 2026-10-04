import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { LIMITS, Redirect, SiteApi, problemText } from './site-api';

/** The API's own spelling of a path: leading slash, no trailing slash, lower case. */
function normalisePath(raw: string): string {
  let p = raw.trim().toLowerCase();
  if (!p) return '';
  if (p[0] !== '/') p = '/' + p;
  if (p.length > 1) p = p.replace(/\/+$/, '');
  return p;
}

/**
 * The redirects the owner wrote: an old address from a previous site, a printed card or a talk
 * slide, sent somewhere sensible.
 *
 * Distinct from the redirects a slug change leaves behind, which the system keeps on its own and
 * which are not listed here. The API answers least-used first, because the list exists to be
 * pruned, and the hit count is what says a row is still earning its place. A redirect's source
 * is fixed - changing it is a new redirect - so a row edits only its destination and whether it
 * is permanent. Paths are stored lower case with a leading slash and no trailing one; the form
 * shows that spelling before it is sent, so the owner sees the row that will exist.
 */
@Component({
  selector: 'folio-admin-redirects',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Redirects</h1>
          <p class="screen__lead">Old addresses sent somewhere useful. Least used first.</p>
        </div>
      </header>

      <form class="panel" (submit)="$event.preventDefault(); create()" novalidate aria-labelledby="rd-new">
        <h2 class="panel__title" id="rd-new">New redirect</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">From <em>{{ fromNorm() || 'a path on this site' }}</em></span>
            <input class="input input--mono" [value]="from()" (input)="from.set(asInput($event).value)" placeholder="/old-talk" [attr.maxlength]="max" /></label>
          <label class="field"><span class="field__label">To <em>{{ toNorm() || 'where it should land' }}</em></span>
            <input class="input input--mono" [value]="to()" (input)="to.set(asInput($event).value)" placeholder="/work/new-slug" [attr.maxlength]="max" /></label>
        </div>
        <label class="check"><input type="checkbox" [checked]="permanent()" (change)="permanent.set(asInput($event).checked)" /> Permanent (301)</label>
        <p class="field__help">Browsers remember a permanent redirect for a long time. Leave it off (302) while unsure.</p>
        @if (createError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
        <div class="actions"><button class="button" type="submit" [disabled]="!fromNorm() || !toNorm() || busy() === 'new'">Add the redirect</button></div>
      </form>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (list() === null) {
        <p class="empty">Loading…</p>
      } @else if (list()!.length) {
        <table class="table">
          <thead><tr><th>From</th><th>To</th><th>Type</th><th>Hits</th><th>Added</th><th></th></tr></thead>
          <tbody>
            @for (r of list(); track r.id) {
              <tr>
                <td><code>{{ r.fromPath }}</code></td>
                @if (editing() === r.id) {
                  <td><input class="input input--mono" [value]="editTo()" (input)="editTo.set(asInput($event).value)" [attr.maxlength]="max" aria-label="Destination" /></td>
                  <td><label class="check"><input type="checkbox" [checked]="editPermanent()" (change)="editPermanent.set(asInput($event).checked)" /> 301</label></td>
                } @else {
                  <td><code>{{ r.toPath }}</code></td>
                  <td>{{ r.statusCode === 301 ? '301 permanent' : '302 temporary' }}</td>
                }
                <td>{{ r.hitCount }}</td>
                <td>{{ r.createdAt | date: 'd MMM yyyy' }}</td>
                <td class="actions">
                  @if (editing() === r.id) {
                    <button class="button" type="button" (click)="update(r)" [disabled]="busy() === r.id">Save</button>
                    <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
                  } @else if (deleting() === r.id) {
                    <button class="button button--danger" type="button" (click)="remove(r)" [disabled]="busy() === r.id">Yes, delete</button>
                    <button class="button button--quiet" type="button" (click)="deleting.set(null)">Keep</button>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="edit(r)">Edit</button>
                    <button class="button button--danger" type="button" (click)="deleting.set(r.id); editing.set(null)">Delete</button>
                  }
                  @if (rowErrors()[r.id]; as e) { <span class="note note--bad">{{ e }}</span> }
                </td>
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="empty">No redirects. Add one when an address you once shared has moved.</p>
      }
    </div>
  `,
  styles: `
    code { font-family: var(--folio-font-mono); font-size: 0.95em; word-break: break-all; }
  `
})
export class RedirectsScreen {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly max = LIMITS.redirectPath;
  readonly list = signal<Redirect[] | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<string | null>(null);

  readonly from = signal('');
  readonly to = signal('');
  readonly permanent = signal(false);
  readonly fromNorm = computed(() => normalisePath(this.from()));
  readonly toNorm = computed(() => normalisePath(this.to()));
  readonly createError = signal<string | null>(null);

  readonly editing = signal<string | null>(null);
  readonly editTo = signal('');
  readonly editPermanent = signal(true);
  readonly deleting = signal<string | null>(null);
  readonly rowErrors = signal<Record<string, string>>({});

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  reload(): void {
    const id = this.portfolioId();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      this.list.set(await firstValueFrom(this.api.redirects(id)));
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  async create(): Promise<void> {
    const id = this.portfolioId();
    const fromPath = this.fromNorm();
    const toPath = this.toNorm();
    if (!id || !fromPath || !toPath) return;
    if (fromPath === toPath) { this.createError.set('A redirect cannot point at itself.'); return; }
    this.busy.set('new');
    this.createError.set(null);
    try {
      await firstValueFrom(this.api.createRedirect(id, { fromPath, toPath, statusCode: this.permanent() ? 301 : 302 }));
      this.from.set('');
      this.to.set('');
      await this.load(id);
    } catch (e) {
      this.createError.set(problemText(e));
    } finally {
      this.busy.set(null);
    }
  }

  edit(r: Redirect): void {
    this.deleting.set(null);
    this.editing.set(r.id);
    this.editTo.set(r.toPath);
    this.editPermanent.set(r.statusCode === 301);
    this.setRowError(r.id, '');
  }

  async update(r: Redirect): Promise<void> {
    const id = this.portfolioId();
    const toPath = normalisePath(this.editTo());
    if (!id) return;
    if (!toPath) { this.setRowError(r.id, 'A destination path is required.'); return; }
    if (toPath === r.fromPath) { this.setRowError(r.id, 'A redirect cannot point at itself.'); return; }
    await this.act(r, async () => {
      // The source travels in the body because the request type has it; the API ignores it on an edit.
      await firstValueFrom(this.api.updateRedirect(r.id, { fromPath: r.fromPath, toPath, statusCode: this.editPermanent() ? 301 : 302 }));
      this.editing.set(null);
      await this.load(id);
    });
  }

  async remove(r: Redirect): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    await this.act(r, async () => {
      await firstValueFrom(this.api.deleteRedirect(r.id));
      this.deleting.set(null);
      await this.load(id);
    });
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async act(r: Redirect, work: () => Promise<void>): Promise<void> {
    this.busy.set(r.id);
    this.setRowError(r.id, '');
    try { await work(); } catch (e) { this.setRowError(r.id, problemText(e)); } finally { this.busy.set(null); }
  }

  private setRowError(id: string, text: string): void {
    this.rowErrors.update(m => ({ ...m, [id]: text }));
  }
}
