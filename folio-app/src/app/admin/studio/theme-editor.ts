import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { RevisionTable } from './revision-table';
import {
  EASINGS, FONT_FALLBACKS, INTENSITIES, MotionTokens, STUDIO_LIMITS, Snapshot, StudioApi, ThemeFont, ThemePalette, ThemePayload, problemText
} from './studio-api';
import {
  PALETTE_KEYS, PALETTE_LABELS, PaletteKey, contrastChecks, formatScale, isHex, normalHex, parseScale, payloadProblems,
  previewVars, scaleProblem, starterFromDocument
} from './theme-tokens';
import { AdminEnums } from '../shared/enums';

type Which = 'light' | 'dark';

/**
 * One theme, edited as the values it is made of: two palettes, two typefaces, three scales and
 * the motion tokens - exactly the fields the API's theme payload holds, nothing invented on top.
 *
 * The preview beside the form is drawn with the edited values as the same custom properties
 * the live site is themed by, set on the preview element only, so what it shows is what the
 * site would show and the admin around it does not change colour. The contrast readout repeats
 * the domain's four checks so a failing palette is visible before it is sent; the API is still
 * the judge, and when it refuses, its code is shown as it sent it, because a contrast refusal
 * names which pair failed and that is the thing the owner has to fix.
 *
 * A new theme starts from the built-in default the site is wearing now. Applying, deleting and
 * the theme's own revision history live here too, since they are things done to this theme.
 */
@Component({
  selector: 'folio-admin-theme-editor',
  imports: [RouterLink, RevisionTable, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ isNew() ? 'New theme' : (name() || 'Theme') }}</h1>
          <p class="screen__lead">
            <a routerLink="/admin/studio/themes">Themes</a>
            @if (!isNew()) { · @if (applied()) { Applied to the site. } @else { Not applied. } }
            @if (isNew()) { · Starts from the built-in default the site wears now. }
          </p>
        </div>
        @if (!isNew() && loaded()) {
          <div class="actions">
            @if (applied()) {
              <button class="button button--quiet" type="button" (click)="apply(false)" [disabled]="busy()">Take it off the site</button>
            } @else {
              <button class="button button--quiet" type="button" (click)="apply(true)" [disabled]="busy()">Apply to the site</button>
            }
            @if (confirmDelete()) {
              <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Yes, delete this theme</button>
              <button class="button button--quiet" type="button" (click)="confirmDelete.set(false)">Keep it</button>
            } @else {
              <button class="button button--danger" type="button" (click)="confirmDelete.set(true)">Delete</button>
            }
          </div>
        }
      </header>

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
      } @else if (!loaded()) {
        <p class="empty">Loading…</p>
      } @else {
        @if (note(); as n) {
          <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">
            @if (n.code) { <code>{{ n.code }}</code> · } {{ n.text }}
          </p>
        }

        <div class="layout">
          <div class="form">
            <section class="panel">
              <label class="field"><span class="field__label">Name <em>up to {{ limits.themeName }} characters</em></span>
                <input class="input" [value]="name()" (input)="name.set(asInput($event).value)" [attr.maxlength]="limits.themeName" required /></label>
            </section>

            @for (which of palettes(); track which) {
              <section class="panel">
                <div class="screen__head">
                  <h2 class="panel__title">{{ which === 'light' ? 'Light palette' : 'Dark palette' }}</h2>
                  @if (which === 'dark') {
                    <button class="button button--quiet" type="button" (click)="dark.set(null)">Remove the dark palette</button>
                  }
                </div>
                <div class="colours">
                  @for (k of keys; track k) {
                    <div class="field">
                      <span class="field__label">{{ labels[k] }}</span>
                      <span class="colour">
                        <input type="color" class="colour__pick" [value]="pickValue(which, k)" (input)="setColour(which, k, asInput($event).value)"
                          [attr.aria-label]="labels[k] + ' colour'" />
                        <input class="input input--mono" [value]="palette(which)[k]" (input)="setColour(which, k, asInput($event).value)"
                          [attr.aria-label]="labels[k] + ' hex'" maxlength="7" [class.bad]="!isHex(palette(which)[k])" />
                      </span>
                    </div>
                  }
                </div>
                <ul class="checks">
                  @for (c of checks(which); track c.code) {
                    <li [class.bad]="!c.ok">
                      {{ c.label }}: {{ c.ratio === null ? '—' : (c.ratio | number: '1.1-2') + ':1' }} (needs {{ c.min }}:1)
                      @if (!c.ok) { <code>{{ c.code }}</code> }
                    </li>
                  }
                </ul>
              </section>
            }
            @if (!dark()) {
              <div class="actions"><button class="button button--quiet" type="button" (click)="addDark()">Add a dark palette</button>
                <span class="note">Without one, the light palette is used in dark mode too.</span></div>
            }

            <section class="panel">
              <h2 class="panel__title">Type</h2>
              @for (f of fonts; track f.key) {
                <div class="row row--2">
                  <label class="field"><span class="field__label">{{ f.label }} typeface <em>a family the site loads</em></span>
                    <input class="input" [value]="font(f.key).name" (input)="setFont(f.key, 'name', asInput($event).value)" [attr.maxlength]="limits.fontName" /></label>
                  <label class="field"><span class="field__label">{{ f.label }} fallback</span>
                    <select class="input" [value]="font(f.key).fallback" (change)="setFont(f.key, 'fallback', asSelect($event).value)">
                      @for (o of fallbacks; track o) { <option [value]="o" [selected]="o === font(f.key).fallback">{{ o }}</option> }
                    </select></label>
                </div>
              }
              <label class="field"><span class="field__label">Type scale <em>px, {{ limits.typeScale.min }}–{{ limits.typeScale.max }} sizes, {{ limits.typeScale.lo }}–{{ limits.typeScale.hi }}, rising; the first is step 0</em></span>
                <input class="input input--mono" [value]="typeText()" (input)="typeText.set(asInput($event).value)" />
                @if (typeProblem(); as p) { <span class="field__help bad">{{ p }}</span> }</label>
            </section>

            <section class="panel">
              <h2 class="panel__title">Space and shape</h2>
              <label class="field"><span class="field__label">Spacing <em>px, {{ limits.spacing.min }}–{{ limits.spacing.max }} steps, {{ limits.spacing.lo }}–{{ limits.spacing.hi }}, rising</em></span>
                <input class="input input--mono" [value]="spacingText()" (input)="spacingText.set(asInput($event).value)" />
                @if (spacingProblem(); as p) { <span class="field__help bad">{{ p }}</span> }</label>
              <label class="field"><span class="field__label">Radius <em>px, {{ limits.radius.min }}–{{ limits.radius.max }} steps, {{ limits.radius.lo }}–{{ limits.radius.hi }}, rising</em></span>
                <input class="input input--mono" [value]="radiusText()" (input)="radiusText.set(asInput($event).value)" />
                @if (radiusProblem(); as p) { <span class="field__help bad">{{ p }}</span> }</label>
            </section>

            <section class="panel">
              <h2 class="panel__title">Motion</h2>
              <div class="row row--3">
                <label class="field"><span class="field__label">Small <em>ms</em></span>
                  <input class="input" type="number" [min]="limits.durationMs.lo" [max]="limits.durationMs.hi" [value]="motion().smallMs" (input)="setMotion('smallMs', asInput($event).valueAsNumber)" /></label>
                <label class="field"><span class="field__label">Medium <em>ms</em></span>
                  <input class="input" type="number" [min]="limits.durationMs.lo" [max]="limits.durationMs.hi" [value]="motion().mediumMs" (input)="setMotion('mediumMs', asInput($event).valueAsNumber)" /></label>
                <label class="field"><span class="field__label">Large <em>ms</em></span>
                  <input class="input" type="number" [min]="limits.durationMs.lo" [max]="limits.durationMs.hi" [value]="motion().largeMs" (input)="setMotion('largeMs', asInput($event).valueAsNumber)" /></label>
              </div>
              <div class="row row--2">
                <label class="field"><span class="field__label">Easing</span>
                  <select class="input" [value]="motion().easing" (change)="setMotion('easing', asSelect($event).value)">
                    @for (o of easings; track o) { <option [value]="o" [selected]="o === motion().easing">{{ o }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Intensity</span>
                  <select class="input" [value]="motion().intensity" (change)="setMotion('intensity', asSelect($event).value)">
                    @for (o of intensities; track o) { <option [value]="o" [selected]="o === motion().intensity">{{ o }}</option> }
                  </select></label>
              </div>
            </section>

            @if (problems().length) {
              <ul class="checks">@for (p of problems(); track p) { <li class="bad">{{ p }}</li> }</ul>
            }
            <div class="actions">
              <button class="button" type="button" (click)="save()" [disabled]="busy() || problems().length > 0">{{ isNew() ? 'Create the theme' : 'Save the theme' }}</button>
              @if (problems().length) { <span class="note">The API would refuse this as it stands.</span> }
            </div>
          </div>

          <aside class="previews" aria-label="Preview">
            @for (which of palettes(); track which) {
              <div class="preview" [style]="previewStyle(which)">
                <p class="preview__tag">{{ which === 'light' ? 'Light' : 'Dark' }}</p>
                <div class="preview__card">
                  <h3 class="preview__title">A piece of work</h3>
                  <p class="preview__body">Body text sits on the surface the way a summary does on the site, at step 0 in the body face.</p>
                  <p class="preview__muted">Muted text · 2026 · Case study</p>
                  <a class="preview__link" href="#" (click)="$event.preventDefault()">An accent link</a>
                </div>
                <p class="preview__body">Body text on the page background.</p>
                <div class="preview__actions">
                  <button type="button" class="preview__button">A button</button>
                  <button type="button" class="preview__button preview__button--quiet">Quiet</button>
                </div>
              </div>
            }
          </aside>
        </div>

        @if (!isNew()) {
          <section class="panel">
            <h2 class="panel__title">History</h2>
            <p class="field__help">A revision is written when the theme changes. Restoring goes back through the theme's own rules, so it cannot bring back a palette that fails contrast.</p>
            @if (revisionsError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
            <folio-revision-table [snapshots]="revisions()" [busy]="revisionBusy()" [errors]="revisionErrors()"
              restoreNote="Puts this palette, type and scales back over the current ones."
              emptyText="No revisions of this theme yet."
              (restore)="restore($event)" />
          </section>
        }
      }
    </div>
  `,
  styles: `
    .layout { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 1100px) { .layout { grid-template-columns: minmax(0, 1fr) 320px; align-items: start; } .previews { position: sticky; inset-block-start: var(--folio-space-4); } }
    .form { display: grid; gap: var(--folio-space-4); }
    .colours { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); }
    .colour { display: flex; gap: var(--folio-space-2); align-items: center; }
    .colour__pick { inline-size: 40px; block-size: 40px; padding: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: none; flex: none; cursor: pointer; }
    .checks { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-1); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .bad, .checks .bad { color: var(--folio-accent); }
    .input.bad { border-color: var(--folio-accent); }
    .previews { display: grid; gap: var(--folio-space-3); }
    .preview {
      display: grid; gap: var(--folio-space-3); padding: var(--folio-space-4);
      background: var(--folio-bg); color: var(--folio-text); font-family: var(--folio-font-text);
      font-size: var(--folio-step-0); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2);
    }
    .preview__tag { margin: 0; font-size: var(--folio-step--1, 0.8rem); color: var(--folio-text-muted); }
    .preview__card { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .preview__title { margin: 0; font-family: var(--folio-font-display); font-size: var(--folio-step-2); line-height: 1.15; }
    .preview__body { margin: 0; line-height: 1.5; }
    .preview__muted { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step-0); }
    .preview__link { color: var(--folio-accent); }
    .preview__actions { display: flex; gap: var(--folio-space-2); flex-wrap: wrap; }
    .preview__button {
      font: inherit; padding: var(--folio-space-2) var(--folio-space-3); border-radius: var(--folio-radius-2);
      border: 1px solid var(--folio-text); background: var(--folio-text); color: var(--folio-bg); cursor: pointer;
      transition: background var(--folio-duration-small) ease;
    }
    .preview__button--quiet { background: transparent; color: var(--folio-text); border-color: var(--folio-border); }
  `
})
export class ThemeEditor {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly keys = PALETTE_KEYS;
  readonly labels = PALETTE_LABELS;
  readonly limits = STUDIO_LIMITS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get fallbacks() { return this.enums.values('FontFallback', FONT_FALLBACKS); }
  readonly easings = EASINGS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get intensities() { return this.enums.values('MotionIntensity', INTENSITIES); }
  readonly fonts = [{ key: 'heading', label: 'Heading' }, { key: 'body', label: 'Body' }] as const;
  readonly isHex = isHex;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly isNew = computed(() => this.id() === 'new');

  readonly loaded = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean; code?: string } | null>(null);
  readonly confirmDelete = signal(false);
  readonly applied = signal(false);

  readonly name = signal('');
  readonly light = signal<ThemePalette>(emptyPalette());
  readonly dark = signal<ThemePalette | null>(null);
  readonly heading = signal<ThemeFont>({ name: '', fallback: 'Sans' });
  readonly body = signal<ThemeFont>({ name: '', fallback: 'Sans' });
  readonly typeText = signal('');
  readonly spacingText = signal('');
  readonly radiusText = signal('');
  readonly motion = signal<MotionTokens>({ smallMs: 0, mediumMs: 0, largeMs: 0, easing: 'Standard', intensity: 'Standard' });

  readonly revisions = signal<Snapshot[]>([]);
  readonly revisionsError = signal<string | null>(null);
  readonly revisionBusy = signal<string | null>(null);
  readonly revisionErrors = signal<Record<string, string>>({});

  readonly palettes = computed<Which[]>(() => (this.dark() ? ['light', 'dark'] : ['light']));
  private readonly typeScale = computed(() => parseScale(this.typeText()));
  private readonly spacing = computed(() => parseScale(this.spacingText()));
  private readonly radius = computed(() => parseScale(this.radiusText()));
  readonly typeProblem = computed(() => scaleProblem(this.typeScale(), STUDIO_LIMITS.typeScale, 'Type scale'));
  readonly spacingProblem = computed(() => scaleProblem(this.spacing(), STUDIO_LIMITS.spacing, 'Spacing'));
  readonly radiusProblem = computed(() => scaleProblem(this.radius(), STUDIO_LIMITS.radius, 'Radius'));

  readonly payload = computed<ThemePayload>(() => ({
    light: this.light(), dark: this.dark(), heading: this.heading(), body: this.body(),
    typeScale: this.typeScale() ?? [], spacing: this.spacing() ?? [], radius: this.radius() ?? [],
    motion: this.motion()
  }));

  readonly problems = computed(() => [
    ...payloadProblems(this.name(), this.payload()),
    ...[this.typeProblem(), this.spacingProblem(), this.radiusProblem()].filter((p): p is string => !!p)
  ]);

  constructor() {
    effect(() => {
      const id = this.id();
      const p = this.session.portfolio();
      if (id && p) void this.load(id, p.id);
    });
  }

  private async load(id: string, portfolioId: string): Promise<void> {
    this.loaded.set(false);
    this.loadError.set(null);
    this.note.set(null);
    try {
      if (id === 'new') {
        this.fill('', starterFromDocument());
      } else {
        const [theme, portfolio] = await Promise.all([firstValueFrom(this.api.theme(id)), firstValueFrom(this.admin.portfolio(portfolioId))]);
        this.fill(theme.name, theme);
        this.applied.set(portfolio.content.themeId === id);
        void this.loadRevisions(id);
      }
      this.loaded.set(true);
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  private fill(name: string, t: ThemePayload): void {
    this.name.set(name);
    this.light.set({ ...t.light });
    this.dark.set(t.dark ? { ...t.dark } : null);
    this.heading.set({ ...t.heading });
    this.body.set({ ...t.body });
    this.typeText.set(formatScale(t.typeScale));
    this.spacingText.set(formatScale(t.spacing));
    this.radiusText.set(formatScale(t.radius));
    this.motion.set({ ...t.motion });
  }

  private async loadRevisions(id: string): Promise<void> {
    this.revisionsError.set(null);
    try {
      this.revisions.set(await firstValueFrom(this.api.themeRevisions(id)));
    } catch (e) {
      this.revisionsError.set(problemText(e));
    }
  }

  palette(which: Which): ThemePalette {
    return (which === 'dark' ? this.dark() : null) ?? this.light();
  }

  pickValue(which: Which, k: PaletteKey): string {
    const v = this.palette(which)[k];
    return isHex(v) ? normalHex(v).toLowerCase() : '#000000';
  }

  setColour(which: Which, k: PaletteKey, value: string): void {
    const v = isHex(value) ? normalHex(value) : value.trim();
    if (which === 'light') this.light.update(p => ({ ...p, [k]: v }));
    else this.dark.update(p => (p ? { ...p, [k]: v } : p));
  }

  checks(which: Which) { return contrastChecks(this.palette(which)); }

  addDark(): void { this.dark.set({ ...this.light() }); }

  font(key: 'heading' | 'body'): ThemeFont { return key === 'heading' ? this.heading() : this.body(); }

  setFont(key: 'heading' | 'body', field: 'name' | 'fallback', value: string): void {
    (key === 'heading' ? this.heading : this.body).update(f => ({ ...f, [field]: value }));
  }

  setMotion(field: keyof MotionTokens, value: string | number): void {
    this.motion.update(m => ({ ...m, [field]: typeof value === 'number' && Number.isNaN(value) ? 0 : value }));
  }

  previewStyle(which: Which): Record<string, string> {
    return previewVars(this.payload(), which === 'dark');
  }

  async save(): Promise<void> {
    const portfolioId = this.session.portfolio()?.id;
    const id = this.id();
    if (!portfolioId || !id || this.problems().length) return;
    const body = { name: this.name().trim(), theme: this.payload() };
    await this.run(async () => {
      if (id === 'new') {
        const created = await firstValueFrom(this.api.createTheme(portfolioId, body));
        await this.router.navigate(['/admin/studio/themes', created], { replaceUrl: true });
      } else {
        await firstValueFrom(this.api.updateTheme(id, body));
        this.note.set({ text: 'The theme is saved.', bad: false });
        void this.loadRevisions(id);
      }
    });
  }

  async apply(on: boolean): Promise<void> {
    const portfolioId = this.session.portfolio()?.id;
    const id = this.id();
    if (!portfolioId || !id || id === 'new') return;
    await this.run(async () => {
      await firstValueFrom(this.api.applyTheme(portfolioId, on ? id : null));
      this.applied.set(on);
      this.note.set({ text: on ? 'The site now wears this theme.' : 'The site is back on the built-in default.', bad: false });
    });
  }

  async remove(): Promise<void> {
    const id = this.id();
    if (!id || id === 'new') return;
    await this.run(async () => {
      await firstValueFrom(this.api.deleteTheme(id));
      await this.router.navigate(['/admin/studio/themes']);
    });
    this.confirmDelete.set(false);
  }

  async restore(s: Snapshot): Promise<void> {
    const id = this.id();
    const portfolioId = this.session.portfolio()?.id;
    if (!id || !portfolioId) return;
    this.revisionBusy.set(s.id);
    this.revisionErrors.update(e => ({ ...e, [s.id]: '' }));
    try {
      await firstValueFrom(this.api.restoreThemeRevision(id, s.id));
      const theme = await firstValueFrom(this.api.theme(id));
      this.fill(theme.name, theme);
      this.note.set({ text: `Revision #${s.revision} is back.`, bad: false });
      await this.loadRevisions(id);
    } catch (e) {
      this.revisionErrors.update(x => ({ ...x, [s.id]: problemText(e) }));
    } finally {
      this.revisionBusy.set(null);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await work();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: problemText(e), bad: true, code: p.code });
    } finally {
      this.busy.set(false);
    }
  }
}

function emptyPalette(): ThemePalette {
  return { background: '', surface: '', text: '', mutedText: '', accent: '', border: '' };
}
