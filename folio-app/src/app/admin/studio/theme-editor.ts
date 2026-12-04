import { DOCUMENT, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { WEB_FONTS, loadWebFonts } from 'design';
import { AdminCrumb } from '../shared/crumb';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, firstValueFrom, map } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem } from '../../core/api/models';
import { AdminApi, toProblem } from '../admin-api';
import { AdminSession } from '../admin-session';
import { AdminEnums } from '../shared/enums';
import { unsavedGuard } from '../shared/unsaved';
import { AdminConfirm } from '../shared/confirm';
import { RevisionTable } from './revision-table';
import {
  EASINGS, FILLS, INTENSITIES, MotionTokens, SCHEMES, STUDIO_LIMITS, Snapshot, StudioApi, ThemeFont, ThemePalette, ThemePayload, problemText
} from './studio-api';
import {
  BUILT_IN_DARK, FONT_CHOICES, PALETTE_KEYS, PALETTE_LABELS, PaletteKey, ScaleRule, accentLabelContrast, builtInDefault, clonePayload, contrastChecks,
  fontStack, isHex, normalHex, payloadProblems, previewVars, scaleProblem
} from './theme-tokens';

type Which = 'light' | 'dark';
type ScaleKind = 'type' | 'space' | 'radius';

const EASING_LABELS: Record<string, string> = { Linear: 'Even (linear)', Standard: 'Smooth', Emphasized: 'Pronounced' };
const INTENSITY_LABELS: Record<string, string> = { Minimal: 'Subtle - a quarter quicker', Standard: 'Standard', Expressive: 'Expressive - a quarter slower' };
const SCHEME_LABELS: Record<string, string> = { Light: 'Light', Dark: 'Dark', System: "The reader's device" };
const FILL_LABELS: Record<string, string> = { Ink: 'Ink, the title colour', Accent: 'The accent' };

/**
 * One scale as a row of steps - type sizes, spacing or corner radius - each a number with a
 * stepper and a sample of what it draws, instead of a comma-separated string. A step is added
 * after the last (a little larger, since every step must rise) or the last is removed, within
 * the domain's limits on how many there are.
 */
@Component({
  selector: 'folio-scale-editor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="field">
      <span class="field__label">{{ label() }} <em>px · {{ rule().min }} to {{ rule().max }} steps, each larger than the last</em></span>
      <div class="steps">
        @for (v of values(); track $index; let i = $index) {
          <label class="step">
            <span class="step__sample" aria-hidden="true">
              @switch (kind()) {
                @case ('type') { <span [style.font-size.px]="clamp(v, 64)" [style.font-family]="font()">Aa</span> }
                @case ('space') { <span class="step__bar" [style.inline-size.px]="clamp(v, 120)"></span> }
                @case ('radius') { <span class="step__box" [style.border-radius.px]="clamp(v, 24)"></span> }
              }
            </span>
            <input class="input" type="number" step="1" [min]="rule().lo" [max]="rule().hi" [value]="v"
                   (input)="set(i, num($event))" [attr.aria-label]="label() + ', step ' + (i + 1)" />
          </label>
        }
      </div>
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="add()" [disabled]="values().length >= rule().max">Add a step</button>
        <button class="button button--quiet" type="button" (click)="removeLast()" [disabled]="values().length <= rule().min">Remove the last step</button>
        @if (problem(); as p) { <span class="note note--bad">{{ p }}</span> }
      </div>
    </div>
  `,
  styles: `
    .steps { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .step { display: grid; gap: var(--folio-space-1); inline-size: 5.5rem; }
    .step .input { padding-inline: var(--folio-space-2); }
    .step__sample { display: flex; align-items: flex-end; min-block-size: 3rem; overflow: hidden; line-height: 1; }
    .step__bar { display: block; block-size: 8px; background: var(--folio-text); border-radius: 2px; min-inline-size: 1px; }
    .step__box { display: block; inline-size: 2.5rem; block-size: 2.5rem; border: 2px solid var(--folio-text); }
  `
})
export class ScaleEditor {
  readonly label = input.required<string>();
  readonly kind = input.required<ScaleKind>();
  readonly rule = input.required<ScaleRule>();
  readonly values = input.required<readonly number[]>();
  /** The typeface the type samples are set in. */
  readonly font = input('inherit');
  readonly changed = output<number[]>();

  readonly problem = computed(() => scaleProblem(this.values(), this.rule(), this.label()));

  set(i: number, v: number): void { this.changed.emit(this.values().map((x, j) => (j === i ? v : x))); }
  add(): void {
    const list = this.values();
    const last = list[list.length - 1] ?? this.rule().lo;
    const prev = list[list.length - 2] ?? last;
    this.changed.emit([...list, Math.min(this.rule().hi, last + Math.max(1, last - prev))]);
  }
  removeLast(): void { this.changed.emit(this.values().slice(0, -1)); }
  clamp(v: number, max: number): number { return Math.max(0, Math.min(v || 0, max)); }
  num(e: Event): number { const n = (e.target as HTMLInputElement).valueAsNumber; return Number.isNaN(n) ? 0 : n; }
}

/**
 * One theme, edited as the values it is made of: two palettes, two typefaces, three scales and
 * the motion tokens - exactly the fields the API's theme payload holds, nothing invented on top.
 *
 * The preview beside the form is drawn with the edited values as the same custom properties
 * the live site is themed by - colours, typefaces, sizes and the motion, intensity included -
 * set on the preview element only, so what it shows is what the site would show and the admin
 * around it does not change colour. The contrast readout repeats the domain's four checks so a
 * failing palette is visible before it is sent; the API is still the judge.
 *
 * A new theme starts from the built-in default as declared, light palette first. Applying puts
 * the saved theme on the site, so it waits until the edits are saved; leaving with unsaved edits
 * asks first. Deleting the applied theme says that the site goes back to the built-in default.
 * The theme's own history is here too, and a revision can be named to keep it.
 */
@Component({
  selector: 'folio-admin-theme-editor',
  imports: [RevisionTable, DecimalPipe, ScaleEditor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <!-- The editor's bar (the sheet, section 18b): the theme, where it stands, and what is done with it. -->
      <header class="ed__bar">
        <div class="ed__who">
          <h1 class="ed__title">{{ isNew() ? 'New theme' : (name() || 'Theme') }}</h1>
          @if (isNew()) { <span class="state state--draft">New</span> }
          @else if (applied()) { <span class="state state--published">Live theme</span> }
          @else if (loaded()) { <span class="state state--draft">Not on the site</span> }
          @if (revisions().length) { <span class="meta">Revision {{ revisions().length }}</span> }
          @if (dirty() && !isNew()) { <span class="meta ed__due">Unsaved</span> }
        </div>
        @if (loaded()) {
          <div class="ed__acts">
            @if (dirty() && !isNew()) { <button class="button button--ghost" type="button" (click)="discard()" [disabled]="busy()">Discard</button> }
            @if (!isNew()) {
              @if (applied()) {
                <button class="button button--quiet" type="button" (click)="apply(false)" [disabled]="busy()">Take it off the site</button>
              } @else {
                <button class="button button--quiet" type="button" (click)="apply(true)" [disabled]="busy() || dirty()"
                        [attr.title]="dirty() ? 'Save first: applying puts the saved theme on the site' : null">Apply to the site</button>
              }
            }
            <button class="button" type="button" (click)="save()" [disabled]="busy() || problems().length > 0 || (!dirty() && !isNew())">{{ isNew() ? 'Create the theme' : 'Save a revision' }}</button>
          </div>
        }
      </header>
      @if (isNew()) { <p class="screen__lead">Starts from the built-in look. Change what you like; nothing is on the site until you apply it.</p> }
      @if (loaded()) {
        <nav class="tabs ed__tabs" aria-label="Parts of the theme">
          @for (t of tabs(); track t.key) {
            <button type="button" class="tabs__tab" [class.on]="tab() === t.key" [attr.aria-current]="tab() === t.key ? 'page' : null" (click)="tab.set(t.key)">{{ t.label }}@if (t.badge) { <small>{{ t.badge }}</small> }</button>
          }
        </nav>
      }

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="retry()">Try again</button></div>
      } @else if (!loaded()) {
        <p class="empty">Loading…</p>
      } @else {
        @if (dirty() && !applied() && !isNew()) { <p class="note">Save first: applying puts the saved version of the theme on the site.</p> }
        @if (dirty() && applied()) { <p class="note">The site shows the saved version until you save.</p> }
        @if (problems().length) { <ul class="checks">@for (p of problems(); track p) { <li class="bad">{{ p }}</li> }</ul> }
        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

        <div class="layout">
          <div class="form">
            <div class="part" [hidden]="tab() !== 'colours'">
            <section class="panel">
              <label class="field"><span class="field__label">Name <em>up to {{ limits.themeName }} characters</em></span>
                <input class="input" [value]="name()" (input)="name.set(val($event))" [attr.maxlength]="limits.themeName" required /></label>
            </section>

            @for (which of palettes(); track which) {
              <section class="panel">
                <div class="screen__head">
                  <h2 class="panel__title">{{ which === 'light' ? 'Colours' : 'Colours in dark mode' }}</h2>
                  @if (which === 'dark') {
                    <button class="button button--quiet" type="button" (click)="dark.set(null)">Remove the dark colours</button>
                  }
                </div>
                <div class="colours">
                  @for (k of keys; track k) {
                    <div class="field">
                      <span class="field__label">{{ labels[k] }}</span>
                      <span class="colour">
                        <input type="color" class="colour__pick" [value]="pickValue(which, k)" (input)="setColour(which, k, val($event))"
                          [attr.aria-label]="labels[k] + ' colour'" />
                        <input class="input input--mono" [value]="palette(which)[k]" (input)="setColour(which, k, val($event))"
                          [attr.aria-label]="labels[k] + ' as a hex code'" maxlength="7" [class.bad]="!isHex(palette(which)[k])" />
                      </span>
                    </div>
                  }
                </div>
                <ul class="checks" aria-label="Contrast">
                  @for (c of checks(which); track c.code) {
                    <li [class.bad]="!c.ok">
                      {{ c.ok ? '✓' : '✗' }} {{ c.label }}: {{ c.ratio === null ? '—' : (c.ratio | number: '1.1-2') + ':1' }} (needs {{ c.min }}:1)
                    </li>
                  }
                </ul>
              </section>
            }
            @if (!dark()) {
              <div class="actions"><button class="button button--quiet" type="button" (click)="addDark()">Add colours for dark mode</button>
                <span class="note">Without them, readers in dark mode see these colours too.</span></div>
            }

            <section class="panel">
              <h2 class="panel__title">How the site uses them</h2>
              <fieldset class="choice">
                <legend class="field__label">The site opens in <em>a reader's own choice in the header always wins</em></legend>
                <div class="checks">
                  @for (o of schemes; track o) {
                    <label class="check"><input type="radio" name="theme-scheme" [value]="o" [checked]="scheme() === o" (change)="scheme.set(o)" /> {{ schemeLabel(o) }}</label>
                  }
                </div>
                @if (scheme() !== 'Light' && !dark()) {
                  <p class="note">This needs colours for dark mode. <button class="button button--quiet button--small" type="button" (click)="addDark()">Add them</button></p>
                }
              </fieldset>
              <fieldset class="choice">
                <legend class="field__label">The main button is filled with</legend>
                <div class="checks">
                  @for (o of fills; track o) {
                    <label class="check"><input type="radio" name="theme-fill" [value]="o" [checked]="primaryFill() === o" (change)="primaryFill.set(o)" /> {{ fillLabel(o) }}</label>
                  }
                </div>
                @if (primaryFill() === 'Accent') {
                  <ul class="checks" aria-label="Label on the accent">
                    @for (which of palettes(); track which) {
                      @let r = labelContrast(which);
                      <li [class.bad]="r !== null && r < 4.5">{{ r !== null && r < 4.5 ? '✗' : '✓' }} Label on the accent{{ which === 'dark' ? ', dark mode' : '' }}: {{ r === null ? '—' : (r | number: '1.1-2') + ':1' }} (needs 4.5:1)</li>
                    }
                  </ul>
                }
              </fieldset>
            </section>
            </div>

            <div class="part" [hidden]="tab() !== 'type'">
            <section class="panel">
              <h2 class="panel__title">Type</h2>
              @for (f of fonts; track f.key) {
                <div class="field">
                  <span class="field__label">{{ f.label }} typeface</span>
                  <select class="input" (change)="setFamily(f.key, val($event))" [attr.aria-label]="f.label + ' typeface'">
                    <optgroup label="Loaded by the site">
                      @for (c of shipped; track c.name) { <option [value]="c.name" [selected]="c.name === font(f.key).name">{{ c.name }}</option> }
                    </optgroup>
                    <optgroup label="Already on readers' devices">
                      @for (c of system; track c.name) { <option [value]="c.name" [selected]="c.name === font(f.key).name">{{ c.name }}</option> }
                    </optgroup>
                    @if (unlisted(f.key); as u) { <option [value]="u" selected>{{ u }} (may not load for readers)</option> }
                  </select>
                  <p class="glyphs" [style.font-family]="stack(font(f.key))">Aa Bb Gg 0123 — ქართული</p>
                </div>
              }
              <folio-scale-editor label="Type sizes" kind="type" [rule]="limits.typeScale" [values]="typeScale()" [font]="stack(body())"
                                  (changed)="typeScale.set($event)" />
              <p class="field__help">The first size is body text; the larger ones are headings, in order.</p>
            </section>
            </div>

            <div class="part" [hidden]="tab() !== 'shape'">
            <section class="panel">
              <h2 class="panel__title">Space and shape</h2>
              <folio-scale-editor label="Spacing" kind="space" [rule]="limits.spacing" [values]="spacing()" (changed)="spacing.set($event)" />
              <folio-scale-editor label="Corner radius" kind="radius" [rule]="limits.radius" [values]="radius()" (changed)="radius.set($event)" />
            </section>
            </div>

            <div class="part" [hidden]="tab() !== 'motion'">
            <section class="panel">
              <h2 class="panel__title">Motion</h2>
              <div class="row row--3">
                <label class="field"><span class="field__label">Short <em>ms · hovers</em></span>
                  <input class="input" type="number" step="10" [min]="limits.durationMs.lo" [max]="limits.durationMs.hi" [value]="motion().smallMs" (input)="setMotion('smallMs', num($event))" /></label>
                <label class="field"><span class="field__label">Medium <em>ms · reveals</em></span>
                  <input class="input" type="number" step="10" [min]="limits.durationMs.lo" [max]="limits.durationMs.hi" [value]="motion().mediumMs" (input)="setMotion('mediumMs', num($event))" /></label>
                <label class="field"><span class="field__label">Long <em>ms · page changes</em></span>
                  <input class="input" type="number" step="10" [min]="limits.durationMs.lo" [max]="limits.durationMs.hi" [value]="motion().largeMs" (input)="setMotion('largeMs', num($event))" /></label>
              </div>
              <div class="row row--2">
                <label class="field"><span class="field__label">Feel</span>
                  <select class="input" (change)="setMotion('easing', val($event))">
                    @for (o of easings; track o) { <option [value]="o" [selected]="o === motion().easing">{{ easingLabel(o) }}</option> }
                  </select></label>
                <label class="field"><span class="field__label">Intensity <em>scales every duration</em></span>
                  <select class="input" (change)="setMotion('intensity', val($event))">
                    @for (o of intensities; track o) { <option [value]="o" [selected]="o === motion().intensity">{{ intensityLabel(o) }}</option> }
                  </select></label>
              </div>
              <p class="field__help">Readers who ask their device for less motion get none, whatever is set here.</p>
            </section>
            </div>

            @if (!isNew()) {
              <div class="part" [hidden]="tab() !== 'history'">
                <section class="panel">
                  <h2 class="panel__title">Version history</h2>
                  <p class="field__help">A version is kept each time the theme is saved; the last twenty are kept, and any you name are kept for good.
                    Restoring cannot bring back colours that fail the contrast checks.</p>
                  @if (revisionsError(); as e) {
                    <p class="note note--bad" role="alert">{{ e }}</p>
                    <div class="actions"><button class="button button--quiet" type="button" (click)="loadRevisions(id()!)">Try again</button></div>
                  }
                  @if (revisionNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
                  <folio-revision-table [snapshots]="revisions()" [labelled]="true" [busy]="revisionBusy()" [errors]="revisionErrors()"
                    restoreNote="Puts these colours, typefaces and sizes back over the current ones."
                    emptyText="No earlier versions of this theme yet. One is kept each time it is saved."
                    (restore)="restore($event)" (label)="label($event.snapshot, $event.label)" />
                </section>
                <section class="panel">
                  <h2 class="panel__title">Delete this theme</h2>
                  <p class="note">It cannot be undone.@if (applied()) { It is on the site now: deleting it puts the site back on the built-in look. }</p>
                  <div class="actions"><button class="button button--danger button--small" type="button" (click)="askDelete()" [disabled]="busy()">Delete…</button></div>
                </section>
              </div>
            }
          </div>

          <aside class="previews" aria-label="Preview">
            @for (which of palettes(); track which) {
              <div class="preview" [style]="previewStyle(which)">
                <p class="preview__tag">{{ which === 'light' ? 'Preview' : 'Preview, dark mode' }}{{ opensIn(which) ? ' · the site opens in this' : '' }}</p>
                <div class="preview__card">
                  <h3 class="preview__title">A piece of work</h3>
                  <p class="preview__body">Body text sits on the surface the way a summary does on the site.</p>
                  <p class="preview__muted">Muted text · 2026 · Case study</p>
                  <a class="preview__link" href="#" (click)="$event.preventDefault()">An accent link</a>
                </div>
                <p class="preview__body">Body text on the page background.</p>
                <!-- Samples of the two buttons, drawn in the palette: not controls, so nothing to press or tab to. -->
                <div class="preview__actions" aria-hidden="true">
                  <span class="preview__button">A button</span>
                  <span class="preview__button preview__button--quiet">Quiet</span>
                </div>
                <div class="preview__motion">
                  <span class="preview__track"><span class="preview__dot" [class.preview__dot--moved]="moved()"></span></span>
                  <button type="button" class="preview__button preview__button--quiet" (click)="moved.set(!moved())">Play the motion</button>
                </div>
              </div>
            }
          </aside>
        </div>

      }
    </div>
  `,
  styles: `
    .ed__bar {
      position: sticky; inset-block-start: 56px; z-index: 20;
      display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 12px 16px;
      margin-block: -8px -12px; padding-block: 8px 12px;
      background: color-mix(in oklab, var(--folio-bg) 92%, transparent); backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
    }
    .ed__who { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; min-inline-size: 0; }
    .ed__title { margin: 0; font-size: 22px; font-weight: 600; letter-spacing: -0.02em; line-height: 1.2; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .ed__due { color: var(--admin-warn); }
    .ed__acts { display: flex; flex-wrap: wrap; gap: 8px; }
    .ed__tabs { display: flex; flex-wrap: wrap; gap: 2px; border-block-end: 1px solid var(--folio-border); }
    .ed__tabs .tabs__tab {
      position: relative; display: inline-flex; align-items: center; gap: 6px; block-size: 40px; padding: 0 12px;
      border: 0; background: none; font: inherit; color: var(--folio-text-muted); font-size: 14px; font-weight: 500; cursor: pointer; white-space: nowrap;
    }
    .ed__tabs .tabs__tab:first-child { padding-inline-start: 8px; }
    .ed__tabs .tabs__tab small { font-family: var(--folio-font-mono); font-size: 11px; color: var(--folio-text-faint); }
    .ed__tabs .tabs__tab:hover, .ed__tabs .tabs__tab.on { color: var(--folio-text-title); }
    .ed__tabs .tabs__tab.on::after { content: ""; position: absolute; inset-inline: 10px; inset-block-end: -1px; block-size: 2px; border-radius: 2px; background: var(--folio-text-title); }
    .ed__tabs .tabs__tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; border-radius: 6px; }
    .part { display: grid; gap: 16px; min-inline-size: 0; }
    .part[hidden] { display: none; }
    @container admin-screen (max-width: 600px) { .ed__acts { inline-size: 100%; } .ed__acts > * { flex: 1 1 auto; } }
    .layout { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 960px) { .layout { grid-template-columns: minmax(0, 1fr) 300px; align-items: start; } .previews { position: sticky; inset-block-start: var(--folio-space-4); } }
    .form { display: grid; gap: var(--folio-space-4); }
    .colours { display: grid; gap: var(--folio-space-3); grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); }
    .colour { display: flex; gap: var(--folio-space-2); align-items: center; }
    .colour__pick { inline-size: 44px; block-size: 44px; padding: 0; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: none; flex: none; cursor: pointer; }
    .checks { margin: 0; padding: 0; list-style: none; display: grid; gap: var(--folio-space-1); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .bad, .checks .bad { color: var(--folio-accent); }
    .input.bad { border-color: var(--folio-accent); }
    .glyphs { margin: 0; font-size: 1.5rem; line-height: 1.3; overflow-wrap: anywhere; }
    .previews { display: grid; gap: var(--folio-space-3); }
    .preview {
      display: grid; gap: var(--folio-space-3); padding: var(--folio-space-4);
      background: var(--folio-bg); color: var(--folio-text); font-family: var(--folio-font-text);
      font-size: var(--folio-step-0); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2);
    }
    .preview__tag { margin: 0; font-size: 0.8rem; color: var(--folio-text-muted); }
    .preview__card { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); background: var(--folio-surface); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .preview__title { margin: 0; font-family: var(--folio-font-display); font-size: var(--folio-step-2); line-height: 1.15; }
    .preview__body { margin: 0; line-height: 1.5; }
    .preview__muted { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step-0); }
    .preview__link { color: var(--folio-accent); }
    .preview__actions { display: flex; gap: var(--folio-space-2); flex-wrap: wrap; }
    .preview__button {
      font: inherit; padding: var(--folio-space-2) var(--folio-space-3); border-radius: var(--folio-radius-2);
      border: 1px solid var(--primary-fill); background: var(--primary-fill); color: var(--primary-ink); cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .preview__button:hover { background: color-mix(in oklab, var(--primary-fill) 84%, var(--folio-bg)); }
    .choice { margin: 0; padding: 0; border: 0; display: grid; gap: var(--folio-space-2); min-inline-size: 0; }
    .choice + .choice { margin-block-start: var(--folio-space-4); }
    .choice legend { padding: 0; margin-block-end: var(--folio-space-2); }
    .preview__button--quiet { background: transparent; color: var(--folio-text); border-color: var(--folio-border); }
    span.preview__button { cursor: default; }
    .preview__button--quiet:hover { background: transparent; color: var(--folio-accent); }
    .preview__motion { display: grid; gap: var(--folio-space-2); }
    .preview__track { display: block; block-size: 12px; border-radius: 6px; background: var(--folio-surface); border: 1px solid var(--folio-border); position: relative; }
    .preview__dot { position: absolute; inset-block-start: -1px; inset-inline-start: 0; inline-size: 12px; block-size: 12px; border-radius: 50%; background: var(--folio-accent);
      transition: inset-inline-start var(--folio-duration-large) var(--folio-ease); }
    .preview__dot--moved { inset-inline-start: calc(100% - 12px); }
  `
})
export class ThemeEditor {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');

  readonly keys = PALETTE_KEYS;
  readonly labels = PALETTE_LABELS;
  readonly limits = STUDIO_LIMITS;
  readonly shipped = FONT_CHOICES.filter(f => f.shipped);
  readonly system = FONT_CHOICES.filter(f => !f.shipped);
  /** The curves the site knows how to draw; the domain's Custom and Spring have no editor yet. */
  readonly easings = EASINGS;
  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get intensities() { return this.enums.values('MotionIntensity', INTENSITIES); }
  get schemes() { return this.enums.values('ColorScheme', SCHEMES); }
  get fills() { return this.enums.values('ButtonFill', FILLS); }
  readonly fonts = [{ key: 'heading', label: 'Headings' }, { key: 'body', label: 'Body text' }] as const;
  readonly isHex = isHex;

  readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly isNew = computed(() => this.id() === 'new');

  readonly loaded = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly confirmDelete = signal(false);
  private readonly confirm = inject(AdminConfirm);
  /** The open part of the theme; every part stays on the page so nothing unsaved is lost. */
  readonly tab = signal<'colours' | 'type' | 'shape' | 'motion' | 'history'>('colours');
  readonly tabs = computed(() => {
    const t: { key: 'colours' | 'type' | 'shape' | 'motion' | 'history'; label: string; badge: string }[] = [
      { key: 'colours', label: 'Colours', badge: this.dark() ? 'light · dark' : '' },
      { key: 'type', label: 'Type', badge: '' },
      { key: 'shape', label: 'Shape & space', badge: '' },
      { key: 'motion', label: 'Motion', badge: '' }
    ];
    if (!this.isNew()) t.push({ key: 'history', label: 'Version history', badge: this.revisions().length ? String(this.revisions().length) : '' });
    return t;
  });

  async askDelete(): Promise<void> {
    const yes = await this.confirm.ask({
      title: `Delete “${this.savedName()}”?`,
      text: this.applied() ? 'It is on the site now: deleting it puts the site back on the built-in look. It cannot be undone.' : 'It cannot be undone.',
      yes: 'Delete the theme', danger: true
    });
    if (yes) await this.remove();
  }
  readonly applied = signal(false);
  readonly moved = signal(false);

  readonly name = signal('');
  readonly light = signal<ThemePalette>(builtInDefault().light);
  readonly dark = signal<ThemePalette | null>(null);
  readonly heading = signal<ThemeFont>({ name: '', fallback: 'Sans' });
  readonly body = signal<ThemeFont>({ name: '', fallback: 'Sans' });
  readonly typeScale = signal<number[]>([]);
  readonly spacing = signal<number[]>([]);
  readonly radius = signal<number[]>([]);
  readonly motion = signal<MotionTokens>({ smallMs: 0, mediumMs: 0, largeMs: 0, easing: 'Standard', intensity: 'Standard' });
  /** The palette the site opens in until a reader chooses: Light, Dark or System. */
  readonly scheme = signal<string>('Light');
  /** What fills the primary button: Ink or Accent. */
  readonly primaryFill = signal<string>('Ink');

  /** The theme as last read or saved, as JSON: what "unsaved" is measured against. */
  private readonly saved = signal<string>('');
  readonly savedName = signal('');

  readonly revisions = signal<Snapshot[]>([]);
  readonly revisionsError = signal<string | null>(null);
  readonly revisionNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly revisionBusy = signal<string | null>(null);
  readonly revisionErrors = signal<Record<string, string>>({});

  readonly palettes = computed<Which[]>(() => (this.dark() ? ['light', 'dark'] : ['light']));

  readonly payload = computed<ThemePayload>(() => ({
    light: this.light(), dark: this.dark(), heading: this.heading(), body: this.body(),
    typeScale: this.typeScale(), spacing: this.spacing(), radius: this.radius(), motion: this.motion(),
    defaultScheme: this.scheme(), primaryFill: this.primaryFill()
  }));

  readonly problems = computed(() => payloadProblems(this.name(), this.payload()));
  readonly dirty = computed(() => this.loaded() && snapshot(this.name(), this.payload()) !== this.saved());

  private readonly guard = unsavedGuard(() => this.dirty(), 'the unsaved changes to this theme');
  askLeave() { return this.guard.ask(); }

  /** The top bar names this item, not the route's generic title. */
  private readonly crumbs = inject(AdminCrumb);

  constructor() {
    // The web fonts the list offers, so each option's sample is drawn in its own face.
    loadWebFonts(inject(DOCUMENT), WEB_FONTS.map(f => f.name), 'folio-editor-fonts');
    effect(() => this.crumbs.set(this.isNew() ? null : this.name()));
    effect(() => {
      const id = this.id();
      const p = this.session.portfolio();
      if (id && p) void this.load(id, p.id);
    });
  }

  retry(): void {
    const id = this.id();
    const p = this.session.portfolio();
    if (id && p) void this.load(id, p.id);
  }

  private async load(id: string, portfolioId: string): Promise<void> {
    this.loaded.set(false);
    this.loadError.set(null);
    this.note.set(null);
    this.confirmDelete.set(false);
    try {
      if (id === 'new') {
        this.fill('', builtInDefault());
        this.applied.set(false);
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
    const c = clonePayload(t);
    this.name.set(name);
    this.light.set(c.light);
    this.dark.set(c.dark ?? null);
    this.heading.set(c.heading);
    this.body.set(c.body);
    this.typeScale.set(c.typeScale);
    this.spacing.set(c.spacing);
    this.radius.set(c.radius);
    this.motion.set(c.motion);
    this.scheme.set(c.defaultScheme ?? 'Light');
    this.primaryFill.set(c.primaryFill ?? 'Ink');
    this.savedName.set(name);
    // A new theme counts as unsaved only once something is changed or named.
    this.saved.set(snapshot(name, c));
  }

  discard(): void {
    const s = JSON.parse(this.saved()) as { name: string; theme: ThemePayload };
    this.fill(s.name, s.theme);
  }

  async loadRevisions(id: string): Promise<void> {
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

  /** Dark colours start from the built-in dark palette, which already clears contrast. */
  addDark(): void { this.dark.set({ ...BUILT_IN_DARK }); }

  font(key: 'heading' | 'body'): ThemeFont { return key === 'heading' ? this.heading() : this.body(); }
  stack(f: ThemeFont): string { return fontStack(f); }

  /** A stored family the list does not offer, kept selectable so opening a theme does not change it. */
  unlisted(key: 'heading' | 'body'): string | null {
    const name = this.font(key).name.trim();
    return name && !FONT_CHOICES.some(c => c.name === name) ? name : null;
  }

  /** The family, with the generic family it belongs to: the owner chooses a typeface, not a fallback. */
  setFamily(key: 'heading' | 'body', name: string): void {
    const choice = FONT_CHOICES.find(c => c.name === name);
    (key === 'heading' ? this.heading : this.body).update(f => ({ name, fallback: choice?.fallback ?? f.fallback }));
  }

  setMotion(field: keyof MotionTokens, value: string | number): void {
    this.motion.update(m => ({ ...m, [field]: value }));
  }

  easingLabel(o: string): string { return EASING_LABELS[o] ?? o; }
  intensityLabel(o: string): string { return INTENSITY_LABELS[o] ?? o; }
  schemeLabel(o: string): string { return SCHEME_LABELS[o] ?? o; }
  fillLabel(o: string): string { return FILL_LABELS[o] ?? o; }
  labelContrast(which: Which): number | null { return accentLabelContrast(this.palette(which)); }
  /** Whether a reader who has not chosen sees this palette first (System: whichever their device asks for). */
  opensIn(which: Which): boolean {
    const s = this.scheme();
    return s === 'System' ? false : (s === 'Dark') === (which === 'dark');
  }

  previewStyle(which: Which): Record<string, string> {
    return previewVars(this.payload(), which === 'dark');
  }

  async save(): Promise<void> {
    const portfolioId = this.session.portfolio()?.id;
    const id = this.id();
    if (!portfolioId || !id || this.problems().length) return;
    const body = { name: this.name().trim(), theme: clonePayload(this.payload()) };
    await this.run(async () => {
      if (id === 'new') {
        const created = await firstValueFrom(this.api.createTheme(portfolioId, body));
        // Saved: the move to the theme's own address is not leaving unsaved work.
        this.saved.set(snapshot(this.name(), this.payload()));
        await this.router.navigate(['/admin/studio/themes', created], { replaceUrl: true });
      } else {
        await firstValueFrom(this.api.updateTheme(id, body));
        this.saved.set(snapshot(this.name(), this.payload()));
        this.savedName.set(body.name);
        this.note.set({ text: this.applied() ? 'Saved. The site shows it now.' : 'Saved.', bad: false });
        void this.loadRevisions(id);
      }
    });
  }

  async apply(on: boolean): Promise<void> {
    const portfolioId = this.session.portfolio()?.id;
    const id = this.id();
    if (!portfolioId || !id || id === 'new' || (on && this.dirty())) return;
    await this.run(async () => {
      await firstValueFrom(this.api.applyTheme(portfolioId, on ? id : null));
      this.applied.set(on);
      this.note.set({ text: on ? 'The site now uses this theme.' : 'The site is back on the built-in look.', bad: false });
    });
  }

  async remove(): Promise<void> {
    const id = this.id();
    if (!id || id === 'new') return;
    await this.run(async () => {
      await firstValueFrom(this.api.deleteTheme(id));
      // Gone: nothing unsaved is left to protect.
      this.saved.set(snapshot(this.name(), this.payload()));
      await this.router.navigate(['/admin/studio/themes']);
    });
    this.confirmDelete.set(false);
  }

  async restore(s: Snapshot): Promise<void> {
    const id = this.id();
    if (!id) return;
    if (!(await this.guard.confirmDiscard())) return;
    this.revisionBusy.set(s.id);
    this.revisionNote.set(null);
    this.revisionErrors.update(e => ({ ...e, [s.id]: '' }));
    try {
      await firstValueFrom(this.api.restoreThemeRevision(id, s.id));
      const theme = await firstValueFrom(this.api.theme(id));
      this.fill(theme.name, theme);
      this.revisionNote.set({ text: `Version ${s.revision} is back${this.applied() ? ', and on the site' : ''}.`, bad: false });
      await this.loadRevisions(id);
    } catch (e) {
      this.revisionErrors.update(x => ({ ...x, [s.id]: problemText(e) }));
    } finally {
      this.revisionBusy.set(null);
    }
  }

  /** Names a version, which keeps it past the twenty the history holds; an empty name removes the name. */
  async label(s: Snapshot, label: string | null): Promise<void> {
    const id = this.id();
    if (!id) return;
    this.revisionBusy.set(s.id);
    this.revisionNote.set(null);
    this.revisionErrors.update(e => ({ ...e, [s.id]: '' }));
    try {
      await firstValueFrom(this.http.put<void>(`${this.origin}/api/v1/themes/${id}/revisions/${s.id}/label`, { label }).pipe(catchError(toProblem)));
      this.revisionNote.set({ text: label ? `Version ${s.revision} is named “${label}” and kept for good.` : `Version ${s.revision} has no name now.`, bad: false });
      await this.loadRevisions(id);
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      const missing = (p.status === 404 || p.status === 405) && !p.code;
      this.revisionErrors.update(x => ({ ...x, [s.id]: missing ? 'Naming a theme version needs a server update that is not installed yet.' : problemText(e) }));
    } finally {
      this.revisionBusy.set(null);
    }
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  num(e: Event): number { const n = (e.target as HTMLInputElement).valueAsNumber; return Number.isNaN(n) ? 0 : n; }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await work();
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}

function snapshot(name: string, theme: ThemePayload): string {
  return JSON.stringify({ name, theme: clonePayload(theme) });
}
