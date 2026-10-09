import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import type { MediaAsset } from '../../admin-api';
import { ChipOption, ChipPicker } from '../../shared/chip-picker';
import { MediaPicker } from '../../shared/media-picker';
import { languageOptionsWith } from '../../shared/content/languages';
import { AspectField } from './aspect-field';
import { FACET_STYLES } from './facet-styles';
import { Credit, FACET_LIMITS, FACET_VOCAB, FilmFacet, Tool, moved, numberOf, textOf, valueOf, words } from './facets-api';

/**
 * The film facet: what kind of film, the owner's part in it, the video and its poster, how long
 * it runs, who it was for, the tools, the frame, the languages, an outside address, and the
 * credits - who wrote the music is often a contractual line, not a detail.
 *
 * The video and the poster are picked from the library, the video by its first frame. Choosing a
 * video fills the duration from the file when the field is empty, because the domain refuses a
 * video without one and the file already knows. A duration with neither a video nor an outside
 * address is refused too, and the form says so. The frame is chosen by its shape's name, and the
 * spoken and subtitle languages from a list of languages by name - the codes are stored.
 */
@Component({
  selector: 'folio-film-facet-form',
  imports: [MediaPicker, ChipPicker, AspectField, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES,
  template: `
    <div class="row row--2">
      <label class="field"><span class="field__label">Format</span>
        <select class="input" (change)="patch({ format: raw($event) })">
          @for (f of vocab.filmFormats; track f) { <option [value]="f" [selected]="f === value().format">{{ words(f) }}</option> }
        </select></label>
      <label class="field"><span class="field__label">Your role</span>
        <select class="input" (change)="patch({ role: raw($event) })">
          @for (r of vocab.productionRoles; track r) { <option [value]="r" [selected]="r === value().role">{{ words(r) }}</option> }
        </select></label>
    </div>

    <div class="row row--2">
      <div class="field"><span class="field__label">Video</span>
        <folio-media-picker [value]="value().videoId ?? null" [kinds]="['Video']" label="The film" (picked)="pickVideo($event)" /></div>
      <div class="field"><span class="field__label">Poster <em>the still shown before it plays</em></span>
        <folio-media-picker [value]="value().posterId ?? null" label="Poster" (picked)="patch({ posterId: $event?.id ?? null })" /></div>
    </div>

    <div class="row row--2">
      <label class="field"><span class="field__label">Runs for <em>seconds; {{ durationNote() }}</em></span>
        <input class="input" type="number" min="1" [value]="value().durationSeconds ?? ''" (change)="patch({ durationSeconds: num($event) })" /></label>
      <folio-aspect-field label="Frame" [value]="value().aspect" (changed)="patch({ aspect: $event })" />
    </div>

    <div class="row row--2">
      <label class="field"><span class="field__label">Client</span>
        <input class="input" [attr.maxlength]="limits.client" [value]="value().client ?? ''" (change)="patch({ client: text($event) })" /></label>
      <label class="field"><span class="field__label">Elsewhere <em>Vimeo, YouTube, a festival page</em></span>
        <input class="input" type="url" [value]="value().externalUrl ?? ''" (change)="patch({ externalUrl: text($event) })" /></label>
    </div>

    <div class="field"><span class="field__label">Tools <em>at most {{ limits.tools }}</em></span>
      <folio-chip-picker [options]="toolOptions()" [value]="value().toolIds ?? []" [max]="limits.tools" label="Tools" empty="No tools named." (changed)="patch({ toolIds: $event })" /></div>

    <div class="row row--2">
      <label class="field"><span class="field__label">Spoken language</span>
        <select class="input" (change)="patch({ spokenLanguage: raw($event) || null })">
          <option value="" [selected]="!value().spokenLanguage">None, or not stated</option>
          @for (l of spokenOptions(); track l.code) { <option [value]="l.code" [selected]="l.code === value().spokenLanguage">{{ l.name }}</option> }
        </select></label>
      <div class="field"><span class="field__label">Subtitles <em>at most {{ limits.subtitles }}</em></span>
        <folio-chip-picker [options]="subtitleOptions()" [value]="value().subtitles ?? []" [max]="limits.subtitles" label="Subtitle languages" empty="No subtitles." (changed)="patch({ subtitles: $event })" /></div>
    </div>

    <h4 class="sub">Credits <span class="note count">{{ credits().length }} of at most {{ limits.credits }}; the same name in the same role once</span></h4>
    <ol class="rows">
      @for (c of credits(); track $index; let i = $index) {
        <li class="rowcard">
          <div class="rowcard__bar">
            <p class="rowcard__n">{{ words(c.role) }} · {{ c.name || 'Unnamed' }}</p>
            <span class="actions">
              <button class="ibtn ibtn--small" type="button" (click)="moveCredit(i, -1)" [disabled]="i === 0" aria-label="Move up"><folio-icon name="chevron-up" /></button>
              <button class="ibtn ibtn--small" type="button" (click)="moveCredit(i, 1)" [disabled]="i === credits().length - 1" aria-label="Move down"><folio-icon name="chevron-down" /></button>
              <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeCredit(i)" aria-label="Remove"><folio-icon name="trash" /></button>
            </span>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Role</span>
              <select class="input" (change)="setCredit(i, { role: raw($event) })">
                @for (r of vocab.creditRoles; track r) { <option [value]="r" [selected]="r === c.role">{{ words(r) }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Name <em>required</em></span>
              <input class="input" [attr.maxlength]="creditLimits.name" [value]="c.name" (change)="setCredit(i, { name: raw($event).trim() })" /></label>
          </div>
          <div class="row row--2">
            <label class="field"><span class="field__label">Attribution <em>a licence line, if one is owed</em></span>
              <input class="input" [attr.maxlength]="creditLimits.attribution" [value]="c.attribution ?? ''" (change)="setCredit(i, { attribution: text($event) })" /></label>
            <label class="field"><span class="field__label">Address</span>
              <input class="input" type="url" [value]="c.url ?? ''" (change)="setCredit(i, { url: text($event) })" /></label>
          </div>
        </li>
      }
    </ol>
    <div class="actions"><button class="button button--quiet" type="button" (click)="addCredit()" [disabled]="credits().length >= limits.credits">Add a credit</button></div>
  `
})
export class FilmFacetForm {
  readonly value = input.required<FilmFacet>();
  readonly tools = input.required<Tool[]>();
  readonly changed = output<FilmFacet>();

  readonly vocab = FACET_VOCAB;
  readonly limits = FACET_LIMITS.film;
  readonly creditLimits = FACET_LIMITS.credit;
  readonly words = words;
  readonly raw = valueOf;
  readonly text = textOf;
  readonly num = numberOf;

  readonly credits = computed(() => this.value().credits ?? []);
  readonly spokenOptions = computed(() => languageOptionsWith([this.value().spokenLanguage]));
  readonly subtitleOptions = computed<ChipOption[]>(() => languageOptionsWith(this.value().subtitles ?? []).map(l => ({ id: l.code, name: l.name })));
  readonly toolOptions = computed<ChipOption[]>(() => this.tools().map(t => ({ id: t.id, name: t.name, note: t.category })));
  readonly durationNote = computed(() => {
    const v = this.value();
    if (v.videoId && !v.durationSeconds) return 'required with a video';
    if (v.durationSeconds && !v.videoId && !v.externalUrl) return 'needs a video or an outside address';
    return 'filled from the video when you choose one';
  });

  patch(change: Partial<FilmFacet>): void { this.changed.emit({ ...this.value(), ...change }); }

  pickVideo(m: MediaAsset | null): void {
    const fromFile = m?.durationMs ? Math.max(1, Math.round(m.durationMs / 1000)) : null;
    this.patch({ videoId: m?.id ?? null, durationSeconds: this.value().durationSeconds ?? fromFile });
  }

  addCredit(): void { this.patch({ credits: [...this.credits(), { role: 'Music', name: '' }] }); }
  setCredit(i: number, change: Partial<Credit>): void { this.patch({ credits: this.credits().map((c, j) => (j === i ? { ...c, ...change } : c)) }); }
  removeCredit(i: number): void { this.patch({ credits: this.credits().filter((_, j) => j !== i) }); }
  moveCredit(i: number, by: number): void { this.patch({ credits: moved(this.credits(), i, by) }); }
}
