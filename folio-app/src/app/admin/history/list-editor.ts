import { Directive, computed, effect, inject, signal, untracked } from '@angular/core';
import { CanDeactivateFn } from '@angular/router';
import { ApiProblem } from '../../core/api/models';
import { AdminConfirm } from '../shared/confirm';
import { UnsavedPrompt } from '../shared/unsaved';

/** Every row carries a key of its own, so moving one moves its inputs with it. */
export interface Row { key: number }
export type RowErrors = Partial<Record<string, string>>;

let nextKey = 1;

/**
 * What every history list does, written once: read the list, edit it as rows, add, remove with
 * a second click, move up and down, know whether anything changed, refuse to send what the
 * server would refuse, send the whole list in one call, and say how it went.
 *
 * The API replaces each list whole, so the screen does too: one Save per list, and "unsaved"
 * means the list as it would be sent differs from the list as it was read. The comparison is
 * made on the request shape, not the form shape, so typing a space the server would trim does
 * not count as a change and undoing an edit by hand clears the mark.
 *
 * The checks mirror the domain's - the same lengths, counts and rules - so the owner hears
 * about a mistake beside the field rather than as one sentence from the server about the list.
 * They are shown after the first attempt to save, not while the first row is still blank. What
 * the server still refuses is shown beside the Save button that sent it.
 *
 * Leaving with unsaved changes - another admin screen, or the tab - asks first, in the shell's
 * dialog; so do removing an entry and undoing every change.
 *
 * The list reads as one line per entry (sheet section 19, "list + form"): its number, its name,
 * a line of what it holds; the entry's form opens under its line, one at a time. A new entry
 * opens at once, and a save refused for a field opens the first entry that needs a look.
 */
@Directive({ host: { '(window:beforeunload)': 'beforeUnload($event)' } })
export abstract class ListEditor<D, R extends Row> {
  /** The most rows the server accepts for this list. */
  abstract readonly max: number;
  /** One row, in words: "job", "language". */
  abstract readonly noun: string;
  /** Many: "jobs", "languages". */
  abstract readonly plural: string;

  /** What the list belongs to - the portfolio, or a work item - or nothing yet. */
  protected abstract source(): string | null | undefined;
  protected abstract fetch(source: string): Promise<D[]>;
  protected abstract persist(source: string, entries: D[]): Promise<void>;
  protected abstract toRow(d: D): Omit<R, 'key'>;
  protected abstract toDto(r: R): D;
  protected abstract blank(): Omit<R, 'key'>;
  protected abstract check(r: R, all: readonly R[]): RowErrors;
  /** What the rows need besides the list itself: disciplines, technologies, the work. */
  protected prepare(): Promise<void> { return Promise.resolve(); }
  /** The order the server keeps after a save, when it is not the order sent. */
  protected settle(rows: R[]): R[] { return rows; }
  /** A rule over the whole list - uniqueness - beyond the count. */
  protected checkList(_rows: readonly R[]): string | null { return null; }

  readonly rows = signal<R[]>([]);
  readonly phase = signal<'loading' | 'ready' | 'failed'>('loading');
  readonly loadProblem = signal<string | null>(null);
  readonly busy = signal(false);
  readonly tried = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  /** The entry whose form is open; the others read as one line each. */
  readonly openKey = signal<number | null>(null);
  private readonly saved = signal<D[]>([]);
  private readonly confirm = inject(AdminConfirm);
  private readonly prompt = inject(UnsavedPrompt);

  readonly entries = computed(() => this.rows().map(r => this.toDto(r)));
  readonly dirty = computed(() => this.phase() === 'ready' && JSON.stringify(this.entries()) !== JSON.stringify(this.saved()));
  readonly errors = computed(() => {
    const all = this.rows();
    return all.map(r => this.check(r, all));
  });
  readonly listProblem = computed(() =>
    this.rows().length > this.max ? `At most ${this.max} ${this.plural}.` : this.checkList(this.rows()));
  readonly valid = computed(() => !this.listProblem() && this.errors().every(e => Object.keys(e).length === 0));
  readonly full = computed(() => this.rows().length >= this.max);
  /** What still stands in the way of a save, once one was tried; it goes as the fields are fixed. */
  readonly checkNote = computed(() => (this.tried() && !this.valid()
    ? this.listProblem() ?? 'Some fields need a look - the entries are marked above.'
    : null));

  constructor() {
    effect(() => {
      const s = this.source();
      if (s) untracked(() => void this.load(s));
    });
  }

  /** A field's complaint, once the owner has tried to save. */
  err(i: number, field: string): string | undefined {
    return this.tried() ? this.errors()[i]?.[field] : undefined;
  }

  /** The value of the control an event came from. */
  val(e: Event): string {
    return (e.target as HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement).value;
  }

  isOpen(key: number): boolean { return this.openKey() === key; }
  toggle(key: number): void { this.openKey.update(k => (k === key ? null : key)); }

  /** An entry the server would refuse, once a save was tried: its line says so while it is closed. */
  flagged(i: number): boolean { return this.tried() && Object.keys(this.errors()[i] ?? {}).length > 0; }

  /** The line under an entry's name - its dates, its level; each list says what fits. */
  meta(_r: R): string { return ''; }

  add(): void {
    if (this.full()) return;
    const row = { ...this.blank(), key: nextKey++ } as R;
    this.rows.update(r => [...r, row]);
    this.openKey.set(row.key);
    if (typeof document !== 'undefined') {
      setTimeout(() => document.querySelector(`[data-entry="${row.key}"]`)?.scrollIntoView({ behavior: 'smooth', block: 'center' }));
    }
  }

  patch(i: number, change: Partial<R>): void {
    this.rows.update(rows => rows.map((r, j) => (j === i ? { ...r, ...change } : r)));
  }

  move(i: number, by: -1 | 1): void {
    const j = i + by;
    this.rows.update(rows => {
      if (j < 0 || j >= rows.length) return rows;
      const copy = [...rows];
      [copy[i], copy[j]] = [copy[j], copy[i]];
      return copy;
    });
  }

  async askRemove(key: number): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Remove this ${this.noun}?`,
      text: `It leaves the list when the ${this.plural} are saved; until then, Undo changes brings it back.`,
      yes: 'Remove', danger: true
    });
    if (yes) this.remove(key);
  }

  remove(key: number): void {
    this.rows.update(rows => rows.filter(r => r.key !== key));
    if (this.openKey() === key) this.openKey.set(null);
    if (!this.dirty()) this.tried.set(false);
  }

  async askUndo(): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Undo every change to the ${this.plural}?`,
      text: 'The list goes back to how it was last saved.',
      yes: 'Undo changes', danger: true
    });
    if (yes) this.undo();
  }

  undo(): void {
    this.rows.set(this.saved().map(d => this.keyed(d)));
    this.openKey.set(null);
    this.tried.set(false);
    this.note.set(null);
  }

  retry(): void {
    const s = this.source();
    if (s) void this.load(s);
  }

  async save(): Promise<void> {
    const s = this.source();
    if (!s || this.busy()) return;
    this.tried.set(true);
    this.note.set(null);
    if (!this.valid()) {
      const first = this.errors().findIndex(e => Object.keys(e).length > 0);
      if (first >= 0) this.openKey.set(this.rows()[first].key);
      return;
    }
    this.busy.set(true);
    try {
      await this.persist(s, this.entries());
      this.rows.set(this.settle(this.rows()));
      this.saved.set(this.entries());
      this.tried.set(false);
      this.note.set({ text: 'Saved.', bad: false });
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }

  /** For the route guard: true to leave, false to stay, asked in the shell's dialog when it matters. */
  askLeave(): boolean | Promise<boolean> {
    return this.dirty() ? this.prompt.ask(`changes to the ${this.plural}`) : true;
  }

  beforeUnload(e: BeforeUnloadEvent): void {
    if (this.dirty()) e.preventDefault();
  }

  private async load(source: string): Promise<void> {
    this.phase.set('loading');
    this.loadProblem.set(null);
    try {
      const [list] = await Promise.all([this.fetch(source), this.prepare()]);
      this.saved.set(list.map(d => this.toDto({ ...this.toRow(d), key: 0 } as R)));
      this.rows.set(list.map(d => this.keyed(d)));
      this.tried.set(false);
      this.phase.set('ready');
    } catch (e) {
      this.loadProblem.set(problemText(e));
      this.phase.set('failed');
    }
  }

  private keyed(d: D): R {
    return { ...this.toRow(d), key: nextKey++ } as R;
  }
}

/** A screen that can be left with work unsent. */
export interface Unsaved { askLeave(): boolean | Promise<boolean> }

/** `canDeactivate` for every history route: the screen asks, in the shell's dialog. */
export const leaveHistory: CanDeactivateFn<Unsaved> = screen => screen?.askLeave?.() ?? true;

export function problemText(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  return p?.detail || p?.title || 'That did not go through.';
}

// --- the checks the domain makes, said the way a form says them ------------------------------

export function required(value: string | null | undefined, max: number, what: string): string | undefined {
  const v = (value ?? '').trim();
  if (!v) return `${what} is required.`;
  if (v.length > max) return `${what} is at most ${max} characters.`;
  return undefined;
}

export function longest(value: string | null | undefined, max: number, what: string): string | undefined {
  return (value ?? '').trim().length > max ? `${what} is at most ${max} characters.` : undefined;
}

/** The server's WebUrl: absolute, http or https. Empty is fine; the field is optional. */
export function webUrl(value: string | null | undefined): string | undefined {
  const v = (value ?? '').trim();
  if (!v) return undefined;
  try {
    const u = new URL(v);
    return u.protocol === 'http:' || u.protocol === 'https:' ? undefined : 'An address starts with http:// or https://.';
  } catch {
    return 'An address starts with http:// or https://.';
  }
}

export function date(value: string | null | undefined, what: string): string | undefined {
  return /^\d{4}-\d{2}-\d{2}$/.test(value ?? '') ? undefined : `${what} is required.`;
}

/** The server's DateRange: an end, when there is one, is not before the start. */
export function range(start: string, end: string): string | undefined {
  return end && start && end < start ? 'The end cannot come before the start.' : undefined;
}

/** Drops the empty fields of an error map, so "no errors" is an empty object. */
export function only(errors: RowErrors): RowErrors {
  return Object.fromEntries(Object.entries(errors).filter(([, v]) => !!v));
}

export function nullable(value: string | null | undefined): string | null {
  const v = (value ?? '').trim();
  return v ? v : null;
}

/** A textarea's lines as a list: one item per non-blank line, trimmed. */
export function lines(text: string | null | undefined): string[] {
  return (text ?? '').split(/\r?\n/).map(l => l.trim()).filter(l => l.length > 0);
}
