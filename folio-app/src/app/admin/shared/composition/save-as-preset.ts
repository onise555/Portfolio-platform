import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../../admin-session';
import { LIMITS, SiteApi, problemText } from '../../site/site-api';
import { SpecKind } from './spec-kit';

/**
 * "Save this design as a preset", beside any part of a design: the part as it stands on screen,
 * under a name, in the portfolio's presets - the same request the Presets screen makes, so a
 * good arrangement found while editing one section can be reused without being rebuilt there.
 * It asks for the name inline and saves nothing else; the section itself is saved by its own
 * screen.
 */
@Component({
  selector: 'folio-save-as-preset',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../../admin.css', './composition.css'],
  template: `
    @if (naming()) {
      <div class="actions">
        <label class="field"><span class="field__label">Preset name <em>{{ name().length }}/{{ maxName }}</em></span>
          <input class="input" [value]="name()" (input)="name.set(asInput($event).value)" [attr.maxlength]="maxName" (keydown.enter)="$event.preventDefault(); save()" /></label>
        <button class="button button--quiet" type="button" (click)="save()" [disabled]="busy() || !name().trim()">Save the preset</button>
        <button class="button button--quiet" type="button" (click)="naming.set(false)">Cancel</button>
      </div>
    } @else {
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="start()" [disabled]="!spec() || disabled()">Save this {{ noun() }} as a preset</button>
      </div>
    }
    @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
  `
})
export class SaveAsPreset {
  private readonly api = inject(SiteApi);
  private readonly session = inject(AdminSession);

  readonly kind = input.required<SpecKind>();
  readonly spec = input<unknown>(null);
  readonly disabled = input(false);
  /** After a preset is created, so a list of presets beside it can be read again. */
  readonly saved = output<void>();

  readonly maxName = LIMITS.presetName;
  readonly naming = signal(false);
  readonly name = signal('');
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  noun(): string { return this.kind().toLowerCase(); }

  start(): void {
    this.note.set(null);
    this.name.set('');
    this.naming.set(true);
  }

  async save(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const name = this.name().trim();
    const spec = this.spec();
    if (!id || !name || !spec) return;
    const text = JSON.stringify(spec);
    if (text.length > LIMITS.presetSpec) {
      this.note.set({ text: `This ${this.noun()} is too large for a preset (at most ${LIMITS.presetSpec} characters).`, bad: true });
      return;
    }
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.createPreset(id, { name, kind: this.kind(), spec: text }));
      this.naming.set(false);
      this.note.set({ text: `Saved as the preset "${name}".`, bad: false });
      this.saved.emit();
    } catch (e) {
      this.note.set({ text: problemText(e), bad: true });
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
