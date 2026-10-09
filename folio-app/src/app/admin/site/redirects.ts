import { AdminConfirm } from '../shared/confirm';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { PagesApi } from '../pages/pages-api';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import { LIMITS, Redirect, SiteApi, SystemRedirect, allWork, problemText } from './site-api';

import { SectionTabs } from '../shared/section-tabs';
/** The API's own spelling of a path: leading slash, no trailing slash, lower case. */
function normalisePath(raw: string): string {
  let p = raw.trim().toLowerCase();
  if (!p) return '';
  if (p[0] !== '/') p = '/' + p;
  if (p.length > 1) p = p.replace(/\/+$/, '');
  return p;
}

/** A place on the site a redirect can send a visitor to. */
interface Target { path: string; label: string; }
interface TargetGroup { label: string; targets: Target[]; }

/** The value of the destination select that opens the free-text field. */
const OTHER = '__other__';

/**
 * Where a redirect lands, chosen rather than typed: the site's own pages, the owner's pages, each
 * piece, and each Home section. "Another address" opens a text field for anything else - an old
 * path that still answers, or a page with a query.
 */
@Component({
  selector: 'folio-redirect-target',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="target">
      <select class="input" (change)="choose(val($event))" [attr.aria-label]="label()">
        <option value="" [selected]="!value() && !typing()" disabled>Choose where it lands…</option>
        @for (g of groups(); track g.label) {
          <optgroup [label]="g.label">
            @for (t of g.targets; track t.path) { <option [value]="t.path" [selected]="!typing() && t.path === value()">{{ t.label }}</option> }
          </optgroup>
        }
        <option [value]="other" [selected]="typing()">Another address…</option>
      </select>
      @if (typing()) {
        <input class="input input--mono" [value]="value()" (input)="changed.emit(val($event))" placeholder="/old-talk" [attr.maxlength]="max"
               [attr.aria-label]="label() + ', typed'" autocomplete="off" spellcheck="false" />
      }
    </div>
  `,
  styles: `.target { display: grid; gap: var(--folio-space-2); }`
})
export class RedirectTarget {
  readonly groups = input.required<TargetGroup[]>();
  readonly value = input('');
  readonly label = input('Destination');
  readonly changed = output<string>();

  readonly other = OTHER;
  readonly max = LIMITS.redirectPath;
  /** Set by choosing "Another address", cleared by choosing a place: the field stays open while it is typed in. */
  private readonly chosenTyping = signal(false);
  /** Typing when asked for, or when the value is not one of the places offered. */
  readonly typing = computed(() => {
    const v = normalisePath(this.value());
    return this.chosenTyping() || (!!v && !this.groups().some(g => g.targets.some(t => t.path === v)));
  });

  choose(v: string): void {
    this.chosenTyping.set(v === OTHER);
    this.changed.emit(v === OTHER ? '' : v);
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
}

/**
 * The redirects the owner wrote: an old address from a previous site, a printed card or a talk
 * slide, sent somewhere sensible.
 *
 * Distinct from the redirects a renamed piece or a renamed portfolio leaves behind, which the
 * system keeps on its own; those are listed below the owner's, read-only, newest first, so an old
 * link that still works can be explained. The API answers the owner's least used first, because
 * the list exists to be pruned, and the visit count is what says a row is still earning its place.
 * A redirect's source is fixed - changing it is a new redirect - so a row edits only where it
 * lands and whether it is permanent. Paths are stored lower case with a leading slash and no
 * trailing one; the form shows that spelling before it is sent.
 */
@Component({
  selector: 'folio-admin-redirects',
  imports: [SectionTabs, DatePipe, RedirectTarget],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Redirects</h1>
          <p class="screen__lead">Old addresses sent somewhere useful - from a previous site, a business card, a talk slide. Least used first.</p>
        </div>
      </header>
      <folio-admin-tabs />

      <form class="panel" (submit)="$event.preventDefault(); create()" novalidate aria-labelledby="rd-new">
        <h2 class="panel__title" id="rd-new">New redirect</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">From <em>{{ fromNorm() || 'an old address on this site' }}</em></span>
            <input class="input input--mono" [value]="from()" (input)="from.set(val($event))" placeholder="/old-talk" [attr.maxlength]="max" autocomplete="off" spellcheck="false" /></label>
          <div class="field"><span class="field__label">To <em>{{ toNorm() || 'where it should land' }}</em></span>
            <folio-redirect-target [groups]="targets()" [value]="to()" label="Where the new redirect lands" (changed)="to.set($event)" /></div>
        </div>
        <label class="check"><input type="checkbox" [checked]="permanent()" (change)="permanent.set(checked($event))" /> Permanent</label>
        <p class="field__help">Browsers and search engines remember a permanent redirect for a long time. Leave it off while unsure.</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="!fromNorm() || !toNorm() || busy() === 'new'">Add the redirect</button>
          @if (createNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </div>
      </form>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (list() === null) {
        <p class="empty">Loading…</p>
      } @else if (list()!.length) {
        <p class="note">{{ count(list()!.length, 'redirect') }}. Addresses left behind by renaming a piece or the portfolio are kept automatically; they are listed below.</p>
        <ul class="list">
          @for (r of list(); track r.id) {
            <li class="item">
              <div class="item__route">
                <code>{{ r.fromPath }}</code>
                <span aria-hidden="true">→</span>
                @if (editing() === r.id) {
                  <folio-redirect-target [groups]="targets()" [value]="editTo()" [label]="'Where ' + r.fromPath + ' lands'" (changed)="editTo.set($event)" />
                } @else {
                  <span>{{ nameOf(r.toPath) }} @if (nameOf(r.toPath) !== r.toPath) { <code class="note">{{ r.toPath }}</code> }</span>
                }
              </div>
              <div class="item__meta note">
                @if (editing() === r.id) {
                  <label class="check"><input type="checkbox" [checked]="editPermanent()" (change)="editPermanent.set(checked($event))" /> Permanent</label>
                } @else {
                  {{ r.statusCode === 301 ? 'Permanent' : 'Temporary' }}
                }
                · {{ count(r.hitCount, 'visit') }} · added {{ r.createdAt | date: 'd MMM yyyy' }}
              </div>
              <div class="actions">
                @if (editing() === r.id) {
                  <button class="button" type="button" (click)="update(r)" [disabled]="busy() === r.id || !editDirty(r)">Save</button>
                  <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
                } @else {
                  <button class="button button--quiet" type="button" (click)="edit(r)">Edit</button>
                  <button class="button button--danger" type="button" (click)="editing.set(null); askRemove(r)" [disabled]="busy() === r.id">Delete</button>
                }
                @if (rowNotes()[r.id]; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
              </div>
            </li>
          }
        </ul>
      } @else {
        <p class="empty">No redirects. Add one when an address you once shared has moved.</p>
      }
      @if (deletedNote(); as n) { <p class="note note--ok" role="status">{{ n }}</p> }

      <section class="panel" aria-labelledby="rd-system">
        <h2 class="panel__title" id="rd-system">Kept automatically <em class="note">when a piece or the portfolio is renamed</em></h2>
        @if (systemError(); as e) {
          <div class="actions"><p class="note note--bad" role="status">{{ e }}</p><button class="button button--quiet" type="button" (click)="reloadSystem()">Try again</button></div>
        } @else if (system() === null) {
          <p class="empty" role="status">Loading…</p>
        } @else if (system()!.length) {
          <p class="field__help">An old address keeps working after a rename, so links already shared do not break. These cannot be edited; renaming again adds a new one.</p>
          <ul class="list">
            @for (r of system(); track r.kind + r.fromPath + r.createdAt) {
              <li class="item">
                <div class="item__route">
                  <code>{{ shown(r, r.fromPath) }}</code>
                  <span aria-hidden="true">→</span>
                  <code>{{ shown(r, r.toPath) }}</code>
                </div>
                <div class="item__meta note">{{ r.kind === 'Portfolio' ? 'The portfolio was renamed' : 'A piece was renamed' }} · {{ r.createdAt | date: 'd MMM yyyy' }}</div>
              </li>
            }
          </ul>
        } @else {
          <p class="empty">None yet. When a piece or the portfolio is renamed, its old address is kept here and keeps working.</p>
        }
      </section>
    </div>
  `,
  styles: `
    code { font-family: var(--folio-font-mono); font-size: 0.95em; word-break: break-all; }
    .list { list-style: none; margin: 0; padding: 0; display: grid; }
    .item { display: grid; gap: var(--folio-space-2); padding-block: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); }
    .item__route { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: baseline; }
    .item__route folio-redirect-target { flex: 1 1 18rem; }
    .item__meta { display: flex; flex-wrap: wrap; gap: var(--folio-space-1); align-items: center; }
  `
})
export class RedirectsScreen {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(SiteApi);
  private readonly adminApi = inject(AdminApi);
  private readonly pagesApi = inject(PagesApi);
  private readonly session = inject(AdminSession);

  readonly max = LIMITS.redirectPath;
  readonly count = count;
  readonly list = signal<Redirect[] | null>(null);
  readonly system = signal<SystemRedirect[] | null>(null);
  readonly systemError = signal<string | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal<string | null>(null);

  readonly from = signal('');
  readonly to = signal('');
  readonly permanent = signal(false);
  readonly fromNorm = computed(() => normalisePath(this.from()));
  readonly toNorm = computed(() => normalisePath(this.to()));
  readonly createNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly deletedNote = signal<string | null>(null);

  readonly editing = signal<string | null>(null);
  readonly editTo = signal('');
  readonly editPermanent = signal(true);
  readonly rowNotes = signal<Record<string, { text: string; bad: boolean }>>({});

  /** The places a redirect can land, read once; the fixed pages alone until the rest arrive. */
  readonly targets = signal<TargetGroup[]>([fixedPages()]);
  private readonly names = computed(() => new Map(this.targets().flatMap(g => g.targets.map(t => [t.path, t.label] as const))));

  private readonly guard = unsavedGuard(() => {
    const open = this.list()?.find(r => r.id === this.editing());
    return !!this.from().trim() || !!this.to().trim() || (!!open && this.editDirty(open));
  }, 'the unsaved redirect');
  askLeave() { return this.guard.ask(); }

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) {
        void this.load(id);
        void this.loadSystem(id);
        void this.loadTargets(id);
      }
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

  reloadSystem(): void {
    const id = this.portfolioId();
    if (id) void this.loadSystem(id);
  }

  private async loadSystem(id: string): Promise<void> {
    this.systemError.set(null);
    try {
      this.system.set(await firstValueFrom(this.api.systemRedirects(id)));
    } catch (e) {
      this.systemError.set(problemText(e));
    }
  }

  /** A piece's paths as they are; the portfolio's slugs as the address they were. */
  shown(r: SystemRedirect, path: string): string {
    return r.kind === 'Portfolio' && !path.startsWith('/') ? `/${path}` : path;
  }

  /** Pages, pieces and sections to pick from. A list that cannot be read is left out; typing still works. */
  private async loadTargets(id: string): Promise<void> {
    const [pages, work, admin] = await Promise.all([
      firstValueFrom(this.pagesApi.pages(id)).catch(() => []),
      allWork(this.adminApi, id).catch(() => []),
      firstValueFrom(this.adminApi.portfolio(id)).catch(() => null)
    ]);
    const groups = [fixedPages()];
    if (pages.length) groups.push({ label: 'Your pages', targets: pages.map(p => ({ path: `/${p.slug}`, label: `${p.title}${p.state === 'Published' ? '' : ' (draft)'}` })) });
    if (work.length) groups.push({ label: 'Pieces', targets: work.map(w => ({ path: `/work/${w.slug}`, label: `${w.title}${w.state === 'Published' ? '' : ` (${w.state.toLowerCase()})`}` })) });
    const sections = admin?.content.sections.filter(s => s.isVisible) ?? [];
    if (sections.length) groups.push({ label: 'Sections of Home', targets: sections.map(s => ({ path: `/#section-${s.key}`.toLowerCase(), label: `Home, at ${s.title || words(s.kind)}` })) });
    this.targets.set(groups);
  }

  /** A destination by name when it is one of the places offered, else as written. */
  nameOf(path: string): string { return this.names().get(path) ?? path; }

  editDirty(r: Redirect): boolean {
    return normalisePath(this.editTo()) !== r.toPath || (this.editPermanent() ? 301 : 302) !== r.statusCode;
  }

  async create(): Promise<void> {
    const id = this.portfolioId();
    const fromPath = this.fromNorm();
    const toPath = this.toNorm();
    if (!id || !fromPath || !toPath) return;
    if (fromPath === toPath) { this.createNote.set({ text: 'A redirect cannot point at itself.', bad: true }); return; }
    this.busy.set('new');
    this.createNote.set(null);
    try {
      await firstValueFrom(this.api.createRedirect(id, { fromPath, toPath, statusCode: this.permanent() ? 301 : 302 }));
      this.from.set('');
      this.to.set('');
      this.createNote.set({ text: `Added: ${fromPath} now goes to ${this.nameOf(toPath)}.`, bad: false });
      await this.load(id);
    } catch (e) {
      this.createNote.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(null);
    }
  }

  edit(r: Redirect): void {
    this.editing.set(r.id);
    this.editTo.set(r.toPath);
    this.editPermanent.set(r.statusCode === 301);
    this.setRowNote(r.id, null);
  }

  async update(r: Redirect): Promise<void> {
    const id = this.portfolioId();
    const toPath = normalisePath(this.editTo());
    if (!id) return;
    if (!toPath) { this.setRowNote(r.id, { text: 'Choose where it lands.', bad: true }); return; }
    if (toPath === r.fromPath) { this.setRowNote(r.id, { text: 'A redirect cannot point at itself.', bad: true }); return; }
    await this.act(r, async () => {
      // The source travels in the body because the request type has it; the API ignores it on an edit.
      await firstValueFrom(this.api.updateRedirect(r.id, { fromPath: r.fromPath, toPath, statusCode: this.editPermanent() ? 301 : 302 }));
      this.editing.set(null);
      await this.load(id);
      this.setRowNote(r.id, { text: 'Saved.', bad: false });
    });
  }

  async askRemove(r: Redirect): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Delete the redirect from ${r.fromPath}?`,
      text: 'Anyone who follows the old address sees “not found” instead of the page it pointed at.',
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove(r);
  }

  async remove(r: Redirect): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    await this.act(r, async () => {
      await firstValueFrom(this.api.deleteRedirect(r.id));
      await this.load(id);
      this.deletedNote.set(`Deleted the redirect from ${r.fromPath}.`);
    });
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  checked(e: Event): boolean { return (e.target as HTMLInputElement).checked; }

  private async act(r: Redirect, work: () => Promise<void>): Promise<void> {
    this.busy.set(r.id);
    this.setRowNote(r.id, null);
    this.deletedNote.set(null);
    try { await work(); } catch (e) { this.setRowNote(r.id, { text: problemText(e), bad: true }); } finally { this.busy.set(null); }
  }

  private setRowNote(id: string, n: { text: string; bad: boolean } | null): void {
    this.rowNotes.update(m => {
      const next = { ...m };
      if (n) next[id] = n; else delete next[id];
      return next;
    });
  }
}

/** The site's own fixed pages, which every portfolio has. */
function fixedPages(): TargetGroup {
  return {
    label: 'The site',
    targets: [
      { path: '/', label: 'Home' }, { path: '/work', label: 'Work' }, { path: '/about', label: 'About' },
      { path: '/contact', label: 'Contact' }, { path: '/threads', label: 'Throughlines' }, { path: '/cv', label: 'CV' }
    ]
  };
}

/** "SelectedWork" as "selected work". */
function words(kind: string): string {
  return kind.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
}
