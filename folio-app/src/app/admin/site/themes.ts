import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable, firstValueFrom, forkJoin } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Preset, PresetRequest, SiteApi, Theme, reason, remote } from './site-api';

const PRESET_KINDS = ['Layout', 'Motion', 'Card', 'Style'];

/**
 * The themes the owner has drawn, and which one the site wears. Each is a name over two
 * palettes, two fonts and three scales; the site inlines the chosen one's tokens before first
 * paint. "Use the built-in" takes the site back to the tokens in the stylesheet.
 *
 * Below them, the spec presets: a saved layout, motion, card or style spec, by name, that a
 * section or block can be given instead of authoring one. The spec is JSON, kept as the owner
 * wrote it; the API checks it is a spec of its kind when it is saved.
 */
@Component({
  selector: 'folio-site-themes',
  imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Themes</h1>
          <p class="screen__lead">The site wears one theme at a time. Without one it wears the built-in tokens.</p>
        </div>
        <a class="button" routerLink="/admin/themes/new">New theme</a>
      </header>

      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }

      @switch (data().state) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="reload()">Try again</button></div>
        }
        @case ('ready') {
          @if (themes().length) {
            <table class="table">
              <thead><tr><th>Name</th><th>Light</th><th>Dark</th><th>Type</th><th>Worn</th><th></th></tr></thead>
              <tbody>
                @for (t of themes(); track t.id) {
                  <tr>
                    <td><a [routerLink]="['/admin/themes', t.id]">{{ t.name }}</a></td>
                    <td><span class="swatches">
                      <span class="swatch" [style.background]="t.light.background" title="background"></span>
                      <span class="swatch" [style.background]="t.light.surface" title="surface"></span>
                      <span class="swatch" [style.background]="t.light.text" title="text"></span>
                      <span class="swatch" [style.background]="t.light.accent" title="accent"></span>
                    </span></td>
                    <td>@if (t.dark; as d) { <span class="swatches">
                      <span class="swatch" [style.background]="d.background" title="background"></span>
                      <span class="swatch" [style.background]="d.surface" title="surface"></span>
                      <span class="swatch" [style.background]="d.text" title="text"></span>
                      <span class="swatch" [style.background]="d.accent" title="accent"></span>
                    </span> } @else { <span class="note">same as light</span> }</td>
                    <td>{{ t.heading.name }} / {{ t.body.name }}</td>
                    <td>@if (t.id === worn()) { <span class="state state--published">worn</span> }</td>
                    <td class="actions">
                      @if (t.id !== worn()) {
                        <button class="button button--quiet" type="button" (click)="wear(t.id)" [disabled]="busy() === t.id">Wear this</button>
                      }
                      <button class="button button--danger" type="button" (click)="remove(t)" [disabled]="busy() === t.id">Delete</button>
                      @if (notes()[t.id]; as n) { <span class="note note--bad">{{ n }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            @if (worn()) {
              <div class="actions"><button class="button button--quiet" type="button" (click)="wear(null)" [disabled]="busy() === 'none'">Use the built-in tokens</button>
                @if (notes()['none']; as n) { <span class="note note--bad">{{ n }}</span> }</div>
            }
          } @else {
            <p class="empty">No themes yet; the site wears the built-in tokens. Start with a new one.</p>
          }

          <section class="panel">
            <div class="screen__head">
              <h2 class="panel__title">Presets</h2>
              <p class="note">A saved layout, motion, card or style spec a section or block can be given by name.</p>
            </div>
            <form class="preset" (submit)="createPreset($event)">
              <div class="row row--2">
                <label class="field"><span class="field__label">Name</span><input class="input" [value]="draft().name" (input)="setDraft('name', asInput($event).value)" required maxlength="60" /></label>
                <label class="field"><span class="field__label">Kind</span>
                  <select class="input" [value]="draft().kind" (change)="setDraft('kind', asInput($event).value)">
                    @for (k of kinds; track k) { <option [value]="k" [selected]="k === (draft().kind)">{{ k }}</option> }
                  </select></label>
              </div>
              <label class="field"><span class="field__label">Spec <em>JSON, the shape of that kind's spec</em></span>
                <textarea class="input input--area input--mono" rows="4" [value]="draft().spec" (input)="setDraft('spec', asInput($event).value)" required></textarea></label>
              <div class="actions">
                <button class="button" type="submit" [disabled]="!draft().name || !draft().spec || busy() === 'new-preset'">Add the preset</button>
                @if (notes()['new-preset']; as n) { <span class="note note--bad">{{ n }}</span> }
              </div>
            </form>
            @for (p of presets(); track p.id) {
              <div class="preset">
                <div class="row row--2">
                  <label class="field"><span class="field__label">Name</span><input class="input" [value]="p.name" (input)="setPreset(p.id, 'name', asInput($event).value)" maxlength="60" /></label>
                  <label class="field"><span class="field__label">Kind <em>since {{ p.createdAt | date: 'd MMM yyyy' }}</em></span>
                    <select class="input" [value]="p.kind" (change)="setPreset(p.id, 'kind', asInput($event).value)">
                      @for (k of kinds; track k) { <option [value]="k" [selected]="k === (p.kind)">{{ k }}</option> }
                    </select></label>
                </div>
                <label class="field"><span class="field__label">Spec</span>
                  <textarea class="input input--area input--mono" rows="4" [value]="p.spec" (input)="setPreset(p.id, 'spec', asInput($event).value)"></textarea></label>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="savePreset(p)" [disabled]="busy() === p.id">Save</button>
                  <button class="button button--danger" type="button" (click)="removePreset(p)" [disabled]="busy() === p.id">Delete</button>
                  @if (notes()[p.id]; as n) { <span class="note" [class.note--bad]="n !== 'Saved.'" [class.note--ok]="n === 'Saved.'">{{ n }}</span> }
                </div>
              </div>
            } @empty {
              <p class="note">No presets yet.</p>
            }
          </section>
        }
      }
    </div>
  `,
  styles: `
    .swatches { display: inline-flex; gap: 2px; }
    .swatch { inline-size: 18px; block-size: 18px; border-radius: 4px; border: 1px solid var(--folio-border); }
    .preset { display: grid; gap: var(--folio-space-3); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
  `
})
export class Themes {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);
  readonly kinds = PRESET_KINDS;

  private readonly source = remote(() => {
    const id = this.session.portfolio()?.id;
    return id ? forkJoin({ themes: this.api.themes(id), presets: this.api.presets(id), portfolio: this.api.portfolio(id) }) : null;
  });
  readonly data = this.source.value;
  readonly themes = computed<Theme[]>(() => { const r = this.data(); return r.state === 'ready' ? r.data.themes : []; });
  readonly worn = computed<string | null>(() => { const r = this.data(); return r.state === 'ready' ? r.data.portfolio.content.themeId ?? null : null; });
  readonly edits = signal<Record<string, Partial<Preset>>>({});
  readonly presets = computed<Preset[]>(() => {
    const r = this.data();
    const edits = this.edits();
    return r.state === 'ready' ? r.data.presets.map(p => ({ ...p, ...edits[p.id] })) : [];
  });
  readonly problem = computed(() => { const r = this.data(); return r.state === 'error' ? reason(r.problem) : ''; });
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, string>>({});
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly draft = signal<PresetRequest>({ name: '', kind: 'Layout', spec: '' });

  reload(): void { this.edits.set({}); this.source.reload(); }

  async wear(themeId: string | null): Promise<void> {
    const portfolio = this.session.portfolio();
    if (!portfolio) return;
    await this.act(themeId ?? 'none', () => this.api.applyTheme(portfolio.id, themeId), () => {
      this.reload();
      this.note.set({ text: themeId ? 'The site wears this theme now.' : 'The site wears the built-in tokens now.', bad: false });
    });
  }

  async remove(t: Theme): Promise<void> {
    if (!confirm(`Delete the theme "${t.name}"?`)) return;
    await this.act(t.id, () => this.api.deleteTheme(t.id), () => this.reload());
  }

  setDraft(key: keyof PresetRequest, value: string): void { this.draft.update(d => ({ ...d, [key]: value })); }
  setPreset(id: string, key: keyof PresetRequest, value: string): void {
    this.edits.update(e => ({ ...e, [id]: { ...e[id], [key]: value } }));
  }

  async createPreset(e: Event): Promise<void> {
    e.preventDefault();
    const portfolio = this.session.portfolio();
    if (!portfolio) return;
    await this.act('new-preset', () => this.api.createPreset(portfolio.id, this.draft()), () => {
      this.draft.set({ name: '', kind: 'Layout', spec: '' });
      this.reload();
    });
  }

  async savePreset(p: Preset): Promise<void> {
    await this.act(p.id, () => this.api.updatePreset(p.id, { name: p.name, kind: p.kind, spec: p.spec }), () => {
      this.edits.update(e => { const { [p.id]: _, ...rest } = e; return rest; });
      this.source.reload();
      this.notes.update(n => ({ ...n, [p.id]: 'Saved.' }));
    });
  }

  async removePreset(p: Preset): Promise<void> {
    if (!confirm(`Delete the preset "${p.name}"?`)) return;
    await this.act(p.id, () => this.api.deletePreset(p.id), () => this.reload());
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async act(key: string, call: () => Observable<unknown>, then: () => void): Promise<void> {
    this.busy.set(key);
    this.note.set(null);
    this.notes.update(n => ({ ...n, [key]: '' }));
    try { await firstValueFrom(call()); then(); } catch (e) { this.notes.update(n => ({ ...n, [key]: reason(e) })); } finally { this.busy.set(null); }
  }
}
