import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { MediaAsset } from '../admin-api';
import { MediaPicker } from '../shared/media-picker';
import { AccountApi } from './account-api';

/** User.SetPreferences: two lowercase letters, optionally a region - "ka", "en-GB". */
const LOCALE_PATTERN = /^[a-z]{2}(-[A-Za-z]{2,4})?$/;
const TIME_ZONE_MAX = 60;

/**
 * How the person running the admin is addressed, as opposed to what the site says: their time
 * zone (quiet hours are about their night, not UTC's), the language notifications are written
 * to them in (the portfolio can be English while its owner reads Georgian), and the picture
 * beside their name - which is theirs, not the portfolio's.
 *
 * The API sets the three together and has no route that reads them back. So the form cannot
 * start from what is saved; it starts from this browser's own time zone and language, says so,
 * and a save replaces all three - including clearing the picture when none is chosen.
 */
@Component({
  selector: 'folio-account-preferences',
  imports: [ReactiveFormsModule, MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate>
      <h2 class="panel__title">Preferences</h2>
      <p class="field__help">The saved values are not readable from the server, so these start from this browser's settings. Saving replaces all three.</p>

      <div class="row row--2">
        <label class="field">
          <span class="field__label">Time zone <em>quiet hours follow it</em></span>
          <input class="input" type="text" formControlName="timeZone" list="account-time-zones" [attr.maxlength]="tzMax" autocomplete="off" required />
          <datalist id="account-time-zones">
            @for (z of zones; track z) { <option [value]="z"></option> }
          </datalist>
          @if (form.controls.timeZone.touched && form.controls.timeZone.invalid) {
            <span class="note note--bad">A time zone is required, up to {{ tzMax }} characters.</span>
          }
          @if (errors()['timeZone']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
        <label class="field">
          <span class="field__label">Language <em>"ka", "en-GB"</em></span>
          <input class="input" type="text" formControlName="locale" list="account-locales" autocomplete="off" required />
          <datalist id="account-locales">
            @for (l of locales; track l) { <option [value]="l"></option> }
          </datalist>
          @if (form.controls.locale.touched && form.controls.locale.invalid) {
            <span class="note note--bad">Two lowercase letters, optionally a region: "ka", "en-GB".</span>
          }
          @if (errors()['locale']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
      </div>

      <div class="field">
        <span class="field__label">Your picture <em>beside your name in the admin; not the portfolio's</em></span>
        <folio-media-picker [value]="avatarId()" label="Your picture" (picked)="pick($event)" />
      </div>

      @if (errors()['form']; as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
      @if (done()) { <p class="note note--ok" role="status">Preferences saved.</p> }

      <div class="actions">
        <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Saving…' : 'Save preferences' }}</button>
      </div>
    </form>
  `
})
export class PreferencesPanel {
  private readonly api = inject(AccountApi);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly tzMax = TIME_ZONE_MAX;
  readonly zones: string[] = supportedTimeZones();
  readonly locales: string[] = browserLocales();

  readonly form = this.fb.group({
    timeZone: [browserTimeZone(), [Validators.required, Validators.maxLength(TIME_ZONE_MAX)]],
    locale: [this.locales[0] ?? 'en', [Validators.required, Validators.pattern(LOCALE_PATTERN)]]
  });
  readonly avatarId = signal<string | null>(null);

  readonly busy = signal(false);
  readonly done = signal(false);
  readonly errors = signal<Record<string, string>>({});

  constructor() {
    // What is stored, rather than what this browser would guess.
    void firstValueFrom(this.api.me()).then(a => {
      this.form.reset({ timeZone: a.timeZone, locale: a.locale });
      this.avatarId.set(a.avatarId ?? null);
    }, () => { /* the browser's own zone and language stand in */ });
  }

  pick(asset: MediaAsset | null): void {
    this.avatarId.set(asset?.id ?? null);
    this.done.set(false);
  }

  async save(): Promise<void> {
    if (this.form.invalid || this.busy()) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.done.set(false);
    this.errors.set({});
    try {
      await firstValueFrom(this.api.setPreferences({ timeZone: v.timeZone.trim(), locale: v.locale.trim(), avatarId: this.avatarId() }));
      this.done.set(true);
    } catch (e) {
      const p = e as ApiProblem;
      const where = p.code === 'user.time_zone' ? 'timeZone' : p.code === 'user.locale' ? 'locale' : 'form';
      this.errors.set({ [where]: p.detail || p.title || 'The preferences were not saved.' });
    } finally {
      this.busy.set(false);
    }
  }
}

function browserTimeZone(): string {
  try { return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC'; } catch { return 'UTC'; }
}

function supportedTimeZones(): string[] {
  const intl = Intl as unknown as { supportedValuesOf?: (key: string) => string[] };
  try { return intl.supportedValuesOf?.('timeZone') ?? []; } catch { return []; }
}

/** The browser's languages, cut down to the shapes the API accepts. */
function browserLocales(): string[] {
  const all = typeof navigator !== 'undefined' ? navigator.languages ?? [navigator.language] : [];
  const out: string[] = [];
  for (const raw of all) {
    if (!raw) continue;
    const [lang, region] = raw.split('-');
    for (const candidate of [region ? `${lang.toLowerCase()}-${region}` : null, lang.toLowerCase()]) {
      if (candidate && LOCALE_PATTERN.test(candidate) && !out.includes(candidate)) out.push(candidate);
    }
  }
  return out;
}
