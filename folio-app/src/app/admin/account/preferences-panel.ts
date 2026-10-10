import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { MediaAsset } from '../admin-api';
import { AdminEnums, languageName } from '../shared/enums';
import { MediaPicker } from '../shared/media-picker';
import { AccountAccess } from './account-access';
import { AccountApi } from './account-api';

const TIME_ZONE_MAX = 60;

/**
 * How the person running the admin is addressed, as opposed to what the site says: their time
 * zone (quiet hours are about their night, not UTC's), the language notices are written to them
 * in (the portfolio can be English while its owner reads Georgian), and the picture beside their
 * name - which is theirs, not the portfolio's.
 *
 * The form starts from what is saved (the account, read once by AccountAccess). The API sets
 * the three together, so a save replaces all three. The language is chosen from the languages
 * the site supports rather than typed as a code; a value saved before that, such as "en-GB",
 * stays on the list so it is shown as it is rather than silently changed.
 */
@Component({
  selector: 'folio-account-preferences',
  imports: [ReactiveFormsModule, MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate aria-labelledby="prefs-title">
      <div class="fset__h"><h2 class="fset__t" id="prefs-title">Preferences</h2><span class="fset__a">How the admin addresses you</span></div>

      <div class="row row--2">
        <label class="field">
          <span class="field__label">Time zone <em>quiet hours follow it</em></span>
          <input class="input" type="text" formControlName="timeZone" list="account-time-zones" [attr.maxlength]="tzMax" autocomplete="off" required />
          <datalist id="account-time-zones">
            @for (z of zones; track z) { <option [value]="z"></option> }
          </datalist>
          @if (form.controls.timeZone.touched && form.controls.timeZone.invalid) {
            <span class="note note--bad">Choose a time zone from the list, such as Asia/Tbilisi.</span>
          }
          @if (errors()['timeZone']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
        <label class="field">
          <span class="field__label">Language the admin writes to you in <em>notices and emails</em></span>
          <select class="input" formControlName="locale">
            @for (l of locales(); track l) { <option [value]="l" [selected]="l === form.controls.locale.value">{{ name(l) }}</option> }
          </select>
          @if (errors()['locale']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        </label>
      </div>

      <div class="field">
        <span class="field__label">Your picture <em>beside your name in the admin; not the portfolio's</em></span>
        <folio-media-picker [value]="avatarId()" label="Your picture" (picked)="pick($event)" />
      </div>

      <div class="actions">
        <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Saving…' : 'Save preferences' }}</button>
        @if (errors()['form']; as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
        @if (done()) { <span class="note note--ok" role="status">Preferences saved.</span> }
      </div>
    </form>
  `
})
export class PreferencesPanel {
  private readonly api = inject(AccountApi);
  private readonly access = inject(AccountAccess);
  private readonly enums = inject(AdminEnums);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly tzMax = TIME_ZONE_MAX;
  readonly zones: string[] = supportedTimeZones();
  readonly name = languageName;

  readonly form = this.fb.group({
    timeZone: [browserTimeZone(), [Validators.required, Validators.maxLength(TIME_ZONE_MAX)]],
    locale: ['en', Validators.required]
  });
  readonly avatarId = signal<string | null>(null);
  private readonly savedAvatar = signal<string | null>(null);
  private readonly savedLocale = signal('en');

  /** The supported languages, and the saved one if it is not among them. */
  readonly locales = computed(() => {
    const list = [...this.enums.languages()];
    const saved = this.savedLocale();
    return list.includes(saved) ? list : [...list, saved];
  });

  readonly busy = signal(false);
  readonly done = signal(false);
  readonly errors = signal<Record<string, string>>({});

  constructor() {
    effect(() => {
      const a = this.access.account();
      if (!a) return;
      untracked(() => {
        if (this.dirty()) return;
        this.savedLocale.set(a.locale);
        this.form.reset({ timeZone: a.timeZone, locale: a.locale });
        this.avatarId.set(a.avatarId ?? null);
        this.savedAvatar.set(a.avatarId ?? null);
      });
    });
    this.form.valueChanges.subscribe(() => this.done.set(false));
  }

  dirty(): boolean {
    return this.form.dirty || this.avatarId() !== this.savedAvatar();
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
      const body = { timeZone: v.timeZone.trim(), locale: v.locale, avatarId: this.avatarId() };
      await firstValueFrom(this.api.setPreferences(body));
      this.form.markAsPristine();
      this.savedAvatar.set(body.avatarId);
      this.access.patch(body);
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
