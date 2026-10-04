import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Palette, SiteApi, Snapshot, Theme, ThemePayload, reason } from './site-api';

type PaletteKey = keyof Palette;
const PALETTE_KEYS: { key: PaletteKey; label: string }[] = [
  { key: 'background', label: 'Background' }, { key: 'surface', label: 'Surface' }, { key: 'text', label: 'Text' },
  { key: 'mutedText', label: 'Muted text' }, { key: 'accent', label: 'Accent' }, { key: 'border', label: 'Hairline' }
];

/** The site's own tokens, as a starting point - the one palette known to pass. */
const LIGHT: Palette = { background: '#F4F4F2', surface: '#FFFFFF', text: '#161616', mutedText: '#5C5C5A', accent: '#C8102E', border: '#DDDDD8' };
const DARK: Palette = { background: '#111111', surface: '#1A1A1A', text: '#ECECE8', mutedText: '#A0A09C', accent: '#FF4D57', border: '#2A2A2A' };

const FRESH: ThemePayload = {
  light: LIGHT, dark: DARK,
  heading: { name: 'Bricolage Grotesque', fallback: 'Sans' }, body: { name: 'Bricolage Grotesque', fallback: 'Sans' },
  typeScale: [13, 16, 20, 25, 31, 39, 49], spacing: [4, 8, 16, 24, 32, 48, 64], radius: [2, 4, 8, 16],
  motion: { smallMs: 150, mediumMs: 300, largeMs: 700, easing: 'Standard', intensity: 'Standard' }
};

/**
 * One theme: two palettes, two fonts, three scales and the motion tokens. Saved whole; the API
 * refuses a palette below WCAG AA (text on background and on surface at 4.5:1, muted text and
 * accent on background at 3:1) and says which pair fell short. The same ratios are counted here
 * beside each palette as the owner types - a preview of the verdict, never the verdict.
 *
 * Every save is a revision. The list below restores any earlier one, which is itself a new
 * revision, so nothing is lost by trying.
 */
@Component({
  selector: 'folio-site-theme-editor',
  imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ theme()?.name || 'New theme' }}</h1>
          @if (theme(); as t) { <p class="screen__lead">@if (worn()) { <span class="state state--published">worn by the site</span> } @else { <span class="state">not worn</span> }</p> }
        </div>
        <div class="actions">
          <a class="button button--quiet" routerLink="/admin/themes">All themes</a>
          @if (theme(); as t) {
            @if (!worn()) { <button class="button button--quiet" type="button" (click)="wear()" [disabled]="busy()">Wear this</button> }
            <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Delete</button>
          }
        </div>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      <form class="panel" (submit)="save($event)">
        <label class="field" style="max-inline-size: 24rem"><span class="field__label">Name</span><input class="input" [value]="name()" (input)="name.set(asInput($event).value)" required maxlength="60" /></label>

        <div class="palettes">
          <section class="palette">
            <h2 class="panel__title">Light</h2>
            @for (f of fields; track f.key) {
              <label class="field field--color">
                <span class="field__label">{{ f.label }}</span>
                <span class="color"><input type="color" [value]="payload().light[f.key]" (input)="setColor('light', f.key, asInput($event).value)" [attr.aria-label]="f.label + ' colour'" />
                <input class="input input--mono" [value]="payload().light[f.key]" (change)="setColor('light', f.key, asInput($event).value)" pattern="#[0-9a-fA-F]{6}" /></span>
              </label>
            }
            <ul class="ratios">
              @for (r of ratios(payload().light); track r.label) { <li [class.short]="r.short">{{ r.label }}: {{ r.value }}:1, needs {{ r.min }}</li> }
            </ul>
          </section>
          <section class="palette">
            <div class="screen__head">
              <h2 class="panel__title">Dark</h2>
              <label class="check"><input type="checkbox" [checked]="!!payload().dark" (change)="toggleDark()" /> has its own palette</label>
            </div>
            @if (payload().dark; as d) {
              @for (f of fields; track f.key) {
                <label class="field field--color">
                  <span class="field__label">{{ f.label }}</span>
                  <span class="color"><input type="color" [value]="d[f.key]" (input)="setColor('dark', f.key, asInput($event).value)" [attr.aria-label]="f.label + ' colour, dark'" />
                  <input class="input input--mono" [value]="d[f.key]" (change)="setColor('dark', f.key, asInput($event).value)" pattern="#[0-9a-fA-F]{6}" /></span>
                </label>
              }
              <ul class="ratios">
                @for (r of ratios(d); track r.label) { <li [class.short]="r.short">{{ r.label }}: {{ r.value }}:1, needs {{ r.min }}</li> }
              </ul>
            } @else {
              <p class="note">Dark mode uses the light palette.</p>
            }
          </section>
        </div>

        <h2 class="panel__title">Type</h2>
        <div class="row row--2">
          <label class="field"><span class="field__label">Heading font</span><input class="input" [value]="payload().heading.name" (input)="setFont('heading', 'name', asInput($event).value)" required maxlength="60" /></label>
          <label class="field"><span class="field__label">Falls back to</span>
            <select class="input" [value]="payload().heading.fallback" (change)="setFont('heading', 'fallback', asInput($event).value)">
              <option value="Sans" [selected]="'Sans' === (payload().heading.fallback)">Sans</option><option value="Serif" [selected]="'Serif' === (payload().heading.fallback)">Serif</option><option value="Mono" [selected]="'Mono' === (payload().heading.fallback)">Mono</option><option value="Display" [selected]="'Display' === (payload().heading.fallback)">Display</option>
            </select></label>
          <label class="field"><span class="field__label">Body font</span><input class="input" [value]="payload().body.name" (input)="setFont('body', 'name', asInput($event).value)" required maxlength="60" /></label>
          <label class="field"><span class="field__label">Falls back to</span>
            <select class="input" [value]="payload().body.fallback" (change)="setFont('body', 'fallback', asInput($event).value)">
              <option value="Sans" [selected]="'Sans' === (payload().body.fallback)">Sans</option><option value="Serif" [selected]="'Serif' === (payload().body.fallback)">Serif</option><option value="Mono" [selected]="'Mono' === (payload().body.fallback)">Mono</option><option value="Display" [selected]="'Display' === (payload().body.fallback)">Display</option>
            </select></label>
        </div>
        <div class="row row--3">
          <label class="field"><span class="field__label">Type scale <em>5 to 10 sizes in px, rising</em></span><input class="input input--mono" [value]="payload().typeScale.join(', ')" (change)="setScale('typeScale', asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Spacing <em>4 to 12 steps in px</em></span><input class="input input--mono" [value]="payload().spacing.join(', ')" (change)="setScale('spacing', asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Radius <em>3 to 8 steps in px</em></span><input class="input input--mono" [value]="payload().radius.join(', ')" (change)="setScale('radius', asInput($event).value)" /></label>
        </div>

        <h2 class="panel__title">Motion</h2>
        <div class="row row--3">
          <label class="field"><span class="field__label">Small <em>ms</em></span><input class="input" type="number" min="0" [value]="payload().motion.smallMs" (change)="setMotion('smallMs', asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Medium <em>ms</em></span><input class="input" type="number" min="0" [value]="payload().motion.mediumMs" (change)="setMotion('mediumMs', asInput($event).value)" /></label>
          <label class="field"><span class="field__label">Large <em>ms</em></span><input class="input" type="number" min="0" [value]="payload().motion.largeMs" (change)="setMotion('largeMs', asInput($event).value)" /></label>
        </div>
        <div class="row row--2">
          <label class="field"><span class="field__label">Easing</span>
            <select class="input" [value]="payload().motion.easing" (change)="setMotion('easing', asInput($event).value)">
              <option value="Standard" [selected]="'Standard' === (payload().motion.easing)">Standard</option><option value="Emphasized" [selected]="'Emphasized' === (payload().motion.easing)">Emphasized</option><option value="Linear" [selected]="'Linear' === (payload().motion.easing)">Linear</option>
            </select></label>
          <label class="field"><span class="field__label">Intensity</span>
            <select class="input" [value]="payload().motion.intensity" (change)="setMotion('intensity', asInput($event).value)">
              <option value="Minimal" [selected]="'Minimal' === (payload().motion.intensity)">Minimal</option><option value="Standard" [selected]="'Standard' === (payload().motion.intensity)">Standard</option><option value="Expressive" [selected]="'Expressive' === (payload().motion.intensity)">Expressive</option>
            </select></label>
        </div>

        <div class="actions"><button class="button" type="submit" [disabled]="!name() || busy()">{{ theme() ? 'Save the theme' : 'Create the theme' }}</button></div>
      </form>

      @if (theme()) {
        <section class="panel">
          <div class="screen__head">
            <h2 class="panel__title">Revisions</h2>
            <button class="button button--quiet" type="button" (click)="refreshRevisions()" [disabled]="busy()">Refresh the list</button>
          </div>
          <p class="note">Every save is kept, written a moment after the save lands. Restoring one is a new save, so nothing is lost by trying.</p>
          @if (revisions().length) {
            <table class="table">
              <thead><tr><th>Revision</th><th>When</th><th>Label</th><th>Size</th><th></th></tr></thead>
              <tbody>
                @for (r of revisions(); track r.id) {
                  <tr>
                    <td>{{ r.revision }}</td>
                    <td>{{ r.createdAt | date: 'd MMM yyyy, HH:mm' }}</td>
                    <td>{{ r.label || '—' }}</td>
                    <td>{{ r.payloadBytes }} bytes</td>
                    <td class="actions"><button class="button button--quiet" type="button" (click)="restore(r)" [disabled]="busy()">Restore</button></td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="note">No revisions yet.</p>
          }
        </section>
      }
    </div>
  `,
  styles: `
    .palettes { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 720px) { .palettes { grid-template-columns: 1fr 1fr; } }
    .palette { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); align-content: start; }
    .color { display: flex; gap: var(--folio-space-2); align-items: center; }
    .color input[type="color"] { inline-size: 44px; block-size: 40px; padding: 2px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); cursor: pointer; }
    .color input[type="color"]:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 1px; }
    .ratios { margin: 0; padding-inline-start: 1.2em; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .ratios .short { color: var(--folio-accent); }
  `
})
export class ThemeEditor {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly fields = PALETTE_KEYS;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });

  readonly theme = signal<Theme | null>(null);
  readonly name = signal('');
  readonly payload = signal<ThemePayload>(structuredClone(FRESH));
  readonly revisions = signal<Snapshot[]>([]);
  readonly wornId = signal<string | null>(null);
  readonly worn = computed(() => !!this.theme() && this.theme()!.id === this.wornId());
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
      else { this.theme.set(null); this.name.set(''); this.payload.set(structuredClone(FRESH)); this.revisions.set([]); }
    });
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.loadWorn(p.id);
    });
  }

  private async load(id: string): Promise<void> {
    try {
      const [t, revisions] = await Promise.all([firstValueFrom(this.api.theme(id)), firstValueFrom(this.api.themeRevisions(id))]);
      this.theme.set(t);
      this.name.set(t.name);
      this.payload.set({
        light: { ...t.light }, dark: t.dark ? { ...t.dark } : null,
        heading: { ...t.heading }, body: { ...t.body },
        typeScale: [...t.typeScale], spacing: [...t.spacing], radius: [...t.radius], motion: { ...t.motion }
      });
      this.revisions.set([...revisions].sort((a, b) => b.revision - a.revision));
    } catch (e) {
      this.fail(e);
    }
  }

  private async loadWorn(portfolioId: string): Promise<void> {
    try { this.wornId.set((await firstValueFrom(this.api.portfolio(portfolioId))).content.themeId ?? null); } catch { /* the badge stays away */ }
  }

  async save(e: Event): Promise<void> {
    e.preventDefault();
    const portfolio = this.session.portfolio();
    const t = this.theme();
    await this.run(async () => {
      if (t) {
        await firstValueFrom(this.api.updateTheme(t.id, this.name(), this.payload()));
        await this.load(t.id);
        this.ok('Saved.');
      } else {
        if (!portfolio) throw { title: 'No portfolio to add to.' };
        const id = await firstValueFrom(this.api.createTheme(portfolio.id, this.name(), this.payload()));
        await this.router.navigate(['/admin/themes', id]);
      }
    });
  }

  async wear(): Promise<void> {
    const t = this.theme();
    const portfolio = this.session.portfolio();
    if (!t || !portfolio) return;
    await this.run(async () => { await firstValueFrom(this.api.applyTheme(portfolio.id, t.id)); this.wornId.set(t.id); this.ok('The site wears this theme now.'); });
  }

  async remove(): Promise<void> {
    const t = this.theme();
    if (!t || !confirm(`Delete the theme "${t.name}"?`)) return;
    await this.run(async () => { await firstValueFrom(this.api.deleteTheme(t.id)); await this.router.navigate(['/admin/themes']); });
  }

  async refreshRevisions(): Promise<void> {
    const t = this.theme();
    if (!t) return;
    await this.run(async () => { this.revisions.set([...(await firstValueFrom(this.api.themeRevisions(t.id)))].sort((a, b) => b.revision - a.revision)); });
  }

  async restore(r: Snapshot): Promise<void> {
    const t = this.theme();
    if (!t) return;
    await this.run(async () => { await firstValueFrom(this.api.restoreThemeRevision(t.id, r.id)); await this.load(t.id); this.ok(`Revision ${r.revision} is restored.`); });
  }

  // --- the fields -----------------------------------------------------------------------------

  setColor(which: 'light' | 'dark', key: PaletteKey, value: string): void {
    const hex = value.trim().toUpperCase();
    this.payload.update(p => {
      const target = which === 'light' ? p.light : (p.dark ?? { ...DARK });
      return { ...p, [which]: { ...target, [key]: hex } };
    });
  }
  toggleDark(): void { this.payload.update(p => ({ ...p, dark: p.dark ? null : { ...DARK } })); }
  setFont(which: 'heading' | 'body', key: 'name' | 'fallback', value: string): void {
    this.payload.update(p => ({ ...p, [which]: { ...p[which], [key]: value } }));
  }
  setScale(key: 'typeScale' | 'spacing' | 'radius', value: string): void {
    const steps = value.split(/[,\s]+/).map(s => Number(s)).filter(n => Number.isFinite(n));
    this.payload.update(p => ({ ...p, [key]: steps }));
  }
  setMotion(key: 'smallMs' | 'mediumMs' | 'largeMs' | 'easing' | 'intensity', value: string): void {
    this.payload.update(p => ({ ...p, motion: { ...p.motion, [key]: key.endsWith('Ms') ? Number(value) || 0 : value } }));
  }

  /** The four ratios the API checks, so the owner sees the verdict coming. */
  ratios(p: Palette): { label: string; value: string; min: number; short: boolean }[] {
    const pairs: [string, string, string, number][] = [
      ['Text on background', p.background, p.text, 4.5], ['Text on surface', p.surface, p.text, 4.5],
      ['Muted on background', p.background, p.mutedText, 3], ['Accent on background', p.background, p.accent, 3]
    ];
    return pairs.map(([label, a, b, min]) => { const value = contrast(a, b); return { label, value: value.toFixed(2), min, short: value < min }; });
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try { await work(); } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }
  private ok(text: string): void { this.note.set({ text, bad: false }); }
  private fail(e: unknown): void { this.note.set({ text: reason(e), bad: true }); }
}

/** WCAG relative luminance contrast of two #RRGGBB colours; 1 when either does not parse. */
function contrast(a: string, b: string): number {
  const la = luminance(a);
  const lb = luminance(b);
  if (la === null || lb === null) return 1;
  const [hi, lo] = la > lb ? [la, lb] : [lb, la];
  return (hi + 0.05) / (lo + 0.05);
}

function luminance(hex: string): number | null {
  const m = /^#?([0-9a-f]{6})$/i.exec(hex.trim());
  if (!m) return null;
  const [r, g, b] = [0, 2, 4].map(i => {
    const c = parseInt(m[1].slice(i, i + 2), 16) / 255;
    return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
