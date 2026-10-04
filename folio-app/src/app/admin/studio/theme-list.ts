import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { PALETTE_KEYS, clonePayload } from './theme-tokens';
import { StudioApi, Theme, problemText } from './studio-api';

/**
 * The portfolio's themes and which one the site wears. A theme is data - palettes, typefaces,
 * scales, motion - so the list shows the palette itself rather than a name for it, and the
 * one applied is marked from the portfolio's own `themeId`, not remembered here.
 *
 * Applying is one call and taking it off is the same call with nothing, after which the
 * built-in default draws the site. Duplicating sends a copy through the same create the editor
 * uses, so a copy is refused for the same reasons an original would be. Deleting asks twice,
 * and the API detaches an applied theme before it goes.
 */
@Component({
  selector: 'folio-admin-theme-list',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Themes</h1>
          <p class="screen__lead">
            @if (loaded()) {
              {{ themes().length }} themes.
              @if (appliedId()) { The site wears {{ appliedName() }}. } @else { The site wears the built-in default. }
            } @else { Reading the themes… }
          </p>
        </div>
        <div class="actions">
          @if (appliedId()) {
            <button class="button button--quiet" type="button" (click)="apply(null)" [disabled]="busy() !== null">Use the built-in default</button>
          }
          <a class="button" routerLink="/admin/studio/themes/new">New theme</a>
        </div>
      </header>

      @if (error(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }

      @if (themes().length) {
        <table class="table">
          <thead><tr><th>Theme</th><th>Palette</th><th>Type</th><th>State</th><th></th></tr></thead>
          <tbody>
            @for (t of themes(); track t.id) {
              <tr>
                <td><a [routerLink]="['/admin/studio/themes', t.id]">{{ t.name }}</a></td>
                <td>
                  <span class="swatches" [attr.aria-label]="'Light palette of ' + t.name">
                    @for (k of keys; track k) { <span class="swatch" [style.background]="t.light[k]" [title]="k + ' ' + t.light[k]"></span> }
                  </span>
                  @if (t.dark; as d) {
                    <span class="swatches" [attr.aria-label]="'Dark palette of ' + t.name">
                      @for (k of keys; track k) { <span class="swatch" [style.background]="d[k]" [title]="k + ' ' + d[k]"></span> }
                    </span>
                  }
                </td>
                <td>{{ t.heading.name }} / {{ t.body.name }}</td>
                <td><span class="state" [class.state--published]="t.id === appliedId()">{{ t.id === appliedId() ? 'Applied' : 'Not applied' }}</span></td>
                <td class="actions">
                  @if (confirming() === t.id) {
                    <span class="note">Delete {{ t.name }}?</span>
                    <button class="button button--danger" type="button" (click)="remove(t)" [disabled]="busy() === t.id">Yes, delete</button>
                    <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                  } @else {
                    @if (t.id !== appliedId()) {
                      <button class="button button--quiet" type="button" (click)="apply(t.id)" [disabled]="busy() !== null">Apply</button>
                    }
                    <button class="button button--quiet" type="button" (click)="duplicate(t)" [disabled]="busy() !== null">Duplicate</button>
                    <button class="button button--danger" type="button" (click)="confirming.set(t.id)">Delete</button>
                  }
                  @if (notes()[t.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                </td>
              </tr>
            }
          </tbody>
        </table>
      } @else if (loaded()) {
        <p class="empty">No themes yet: the site wears the built-in default. Start one from it with New theme.</p>
      } @else if (!error()) {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .swatches { display: inline-flex; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-1); overflow: hidden; margin-inline-end: var(--folio-space-2); }
    .swatch { inline-size: 18px; block-size: 18px; }
  `
})
export class ThemeList {
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);

  readonly keys = PALETTE_KEYS;
  readonly themes = signal<Theme[]>([]);
  readonly appliedId = signal<string | null>(null);
  readonly loaded = signal(false);
  readonly error = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly confirming = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.load(p.id);
    });
  }

  appliedName(): string {
    return this.themes().find(t => t.id === this.appliedId())?.name ?? 'a theme';
  }

  private async load(id: string): Promise<void> {
    this.error.set(null);
    try {
      const [themes, portfolio] = await Promise.all([firstValueFrom(this.api.themes(id)), firstValueFrom(this.admin.portfolio(id))]);
      this.themes.set(themes);
      this.appliedId.set(portfolio.content.themeId ?? null);
    } catch (e) {
      this.error.set(problemText(e));
    } finally {
      this.loaded.set(true);
    }
  }

  async apply(themeId: string | null): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    await this.act(themeId ?? 'default', async () => {
      await firstValueFrom(this.api.applyTheme(id, themeId));
      this.appliedId.set(themeId);
    });
  }

  async duplicate(t: Theme): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const { light, dark, heading, body, typeScale, spacing, radius, motion } = t;
    const name = `${t.name} copy`.slice(0, 60);
    await this.act(t.id, async () => {
      await firstValueFrom(this.api.createTheme(id, { name, theme: clonePayload({ light, dark, heading, body, typeScale, spacing, radius, motion }) }));
      await this.load(id);
    });
  }

  async remove(t: Theme): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    await this.act(t.id, async () => {
      await firstValueFrom(this.api.deleteTheme(t.id));
      this.confirming.set(null);
      await this.load(id);
    });
  }

  private async act(key: string, work: () => Promise<void>): Promise<void> {
    this.busy.set(key);
    this.error.set(null);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try {
      await work();
    } catch (e) {
      if (key === 'default') this.error.set(problemText(e));
      else this.notes.update(n => ({ ...n, [key]: problemText(e) }));
    } finally {
      this.busy.set(null);
    }
  }
}
