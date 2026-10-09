import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { PALETTE_KEYS, PALETTE_LABELS, clonePayload } from './theme-tokens';
import { StudioApi, Theme, problemText } from './studio-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * The portfolio's themes and which one the site uses. A theme is data - colours, typefaces,
 * sizes, motion - so the list shows the colours themselves rather than a name for them, and the
 * one applied is marked from the portfolio's own `themeId`, not remembered here.
 *
 * Applying is one call and taking it off is the same call with nothing, after which the
 * built-in look draws the site. Duplicating sends a copy through the same create the editor
 * uses, so a copy is refused for the same reasons an original would be. Deleting asks twice, and
 * says so when the theme is the one on the site: the API detaches it, and the site goes back to
 * the built-in look.
 */
@Component({
  selector: 'folio-admin-theme-list',
  imports: [SectionTabs, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Themes</h1>
          <p class="screen__lead">
            @if (loaded()) {
              {{ count(themes().length, 'theme') }}.
              @if (appliedId()) { The site uses {{ appliedName() }}. } @else { The site uses the built-in look. }
            } @else { Colours, typefaces, sizes and motion for the whole site. }
          </p>
        </div>
        <div class="actions">
          @if (appliedId()) {
            <button class="button button--quiet" type="button" (click)="apply(null)" [disabled]="busy() !== null">Go back to the built-in look</button>
          }
          <a class="button" routerLink="/admin/studio/themes/new">New theme</a>
        </div>
      </header>
      <folio-admin-tabs />

      @if (flash(); as f) { <p class="note" [class.note--bad]="f.bad" [class.note--ok]="!f.bad" role="status">{{ f.text }}</p> }

      @if (loadError(); as e) {
        <p class="note note--bad" role="alert">{{ e }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
      } @else if (!loaded()) {
        <p class="empty">Loading…</p>
      } @else if (themes().length) {
        <ul class="list">
          @for (t of themes(); track t.id) {
            <li class="item">
              <div class="item__main">
                <a [routerLink]="['/admin/studio/themes', t.id]">{{ t.name }}</a>
                @if (t.id === appliedId()) { <span class="state state--published">On the site</span> }
                <span class="swatches" [attr.aria-label]="'Colours of ' + t.name">
                  @for (k of keys; track k) { <span class="swatch" [style.background]="t.light[k]" [title]="labels[k] + ' ' + t.light[k]"></span> }
                </span>
                @if (t.dark; as d) {
                  <span class="swatches" [attr.aria-label]="'Dark mode colours of ' + t.name">
                    @for (k of keys; track k) { <span class="swatch" [style.background]="d[k]" [title]="labels[k] + ' ' + d[k]"></span> }
                  </span>
                }
                <small class="note">{{ t.heading.name === t.body.name ? t.heading.name : t.heading.name + ' and ' + t.body.name }}</small>
              </div>
              <div class="actions">
                @if (confirming() === t.id) {
                  <span class="note">
                    Delete {{ t.name }}? This cannot be undone.
                    @if (t.id === appliedId()) { It is on the site now: the site goes back to the built-in look. }
                  </span>
                  <button class="button button--danger" type="button" (click)="remove(t)" [disabled]="busy() === t.id">Yes, delete</button>
                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                } @else {
                  @if (t.id !== appliedId()) {
                    <button class="button button--quiet" type="button" (click)="apply(t.id)" [disabled]="busy() !== null">Apply to the site</button>
                  }
                  <button class="button button--quiet" type="button" (click)="duplicate(t)" [disabled]="busy() !== null">Duplicate</button>
                  <button class="button button--danger" type="button" (click)="confirming.set(t.id)">Delete…</button>
                }
                @if (notes()[t.id]; as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
              </div>
            </li>
          }
        </ul>
      } @else {
        <p class="empty">No themes yet: the site uses the built-in look. Start one from it with New theme.</p>
      }
    </div>
  `,
  styles: `
    .list { list-style: none; margin: 0; padding: 0; display: grid; }
    .item { display: flex; flex-wrap: wrap; gap: var(--folio-space-2) var(--folio-space-3); align-items: center; justify-content: space-between;
      padding-block: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); }
    .item__main { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; }
    .item__main a { font-weight: 500; }
    .swatches { display: inline-flex; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-1); overflow: hidden; }
    .swatch { inline-size: 18px; block-size: 18px; }
  `
})
export class ThemeList {
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly keys = PALETTE_KEYS;
  readonly labels = PALETTE_LABELS;
  readonly count = count;
  readonly themes = signal<Theme[]>([]);
  readonly appliedId = signal<string | null>(null);
  readonly loaded = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly flash = signal<{ text: string; bad: boolean } | null>(null);
  readonly busy = signal<string | null>(null);
  readonly confirming = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  private readonly portfolioId = computed(() => this.session.portfolio()?.id ?? null);

  constructor() {
    effect(() => {
      const id = this.portfolioId();
      if (id) void this.load(id);
    });
  }

  appliedName(): string {
    return this.themes().find(t => t.id === this.appliedId())?.name ?? 'a theme';
  }

  reload(): void {
    const id = this.portfolioId();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const [themes, portfolio] = await Promise.all([firstValueFrom(this.api.themes(id)), firstValueFrom(this.admin.portfolio(id))]);
      this.themes.set(themes);
      this.appliedId.set(portfolio.content.themeId ?? null);
      this.loaded.set(true);
    } catch (e) {
      this.loadError.set(problemText(e));
    }
  }

  async apply(themeId: string | null): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    await this.act(themeId ?? 'default', async () => {
      await firstValueFrom(this.api.applyTheme(id, themeId));
      this.appliedId.set(themeId);
      return themeId ? `The site now uses ${this.appliedName()}.` : 'The site is back on the built-in look.';
    });
  }

  async duplicate(t: Theme): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    const { light, dark, heading, body, typeScale, spacing, radius, motion } = t;
    const name = `${t.name} copy`.slice(0, 60);
    await this.act(t.id, async () => {
      await firstValueFrom(this.api.createTheme(id, { name, theme: clonePayload({ light, dark, heading, body, typeScale, spacing, radius, motion }) }));
      await this.load(id);
      return `Made “${name}”.`;
    });
  }

  async remove(t: Theme): Promise<void> {
    const id = this.portfolioId();
    if (!id) return;
    const wasApplied = t.id === this.appliedId();
    await this.act(t.id, async () => {
      await firstValueFrom(this.api.deleteTheme(t.id));
      this.confirming.set(null);
      await this.load(id);
      return wasApplied ? `Deleted ${t.name}. The site is back on the built-in look.` : `Deleted ${t.name}.`;
    });
  }

  private async act(key: string, work: () => Promise<string>): Promise<void> {
    this.busy.set(key);
    this.flash.set(null);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try {
      this.flash.set({ text: await work(), bad: false });
    } catch (e) {
      if (key === 'default') this.flash.set({ text: problemText(e), bad: true });
      else this.notes.update(n => ({ ...n, [key]: problemText(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
