import { Icon } from 'design';
import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { MediaPicker } from '../../shared/media-picker';
import { CODE_LANGUAGES } from '../../shared/content/block-words';
import { FACET_STYLES } from './facet-styles';
import { FACET_LIMITS, FACET_VOCAB, GameFacet, SystemNote, checkedOf, moved, numberOf, textOf, valueOf, words } from './facets-api';

type Store = NonNullable<GameFacet['stores']>[number];

/**
 * The game facet: engine and version, the platforms and the inputs it runs on, where it stands
 * (prototype to released), where it can be played or bought, the team, the jam it was made for,
 * and the systems worth explaining - each a problem, an approach, an optional snippet and a clip.
 *
 * Three rules from the domain are said beside their fields: a released game needs somewhere to
 * go (a playable address or a store page), a jam entry names its jam, and a snippet and its
 * language come together or not at all. Each storefront is offered once. System notes are
 * numbered by position; moving one is saving the list.
 */
@Component({
  selector: 'folio-game-facet-form',
  imports: [MediaPicker, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  styles: FACET_STYLES,
  template: `
    <div class="row row--3">
      <div class="field"><span class="field__label">Engine <em>required</em></span>
        <select class="input" (change)="chooseEngine(raw($event))" aria-label="Engine">
          <option value="" [selected]="!value().engine && !otherEngine()" disabled>Choose an engine…</option>
          @for (e of engines; track e) { <option [value]="e" [selected]="!otherEngine() && e === value().engine">{{ e }}</option> }
          <option value="other" [selected]="otherEngine()">Another engine…</option>
        </select>
        @if (otherEngine()) {
          <input class="input" [attr.maxlength]="limits.engine" [value]="value().engine" (change)="patch({ engine: raw($event).trim() })" aria-label="The engine's name" placeholder="Its name" />
        }
      </div>
      <label class="field"><span class="field__label">Version</span>
        <input class="input" [attr.maxlength]="limits.engineVersion" [value]="value().engineVersion ?? ''" (change)="patch({ engineVersion: text($event) })" placeholder="6000.0" /></label>
      <label class="field"><span class="field__label">Render pipeline</span>
        <input class="input" [attr.maxlength]="limits.shortNote" [value]="value().renderPipeline ?? ''" (change)="patch({ renderPipeline: text($event) })" placeholder="URP" /></label>
    </div>

    <fieldset class="field">
      <legend class="field__label">Platforms <em>at least one</em></legend>
      <div class="actions">
        @for (p of vocab.platforms; track p) {
          <label class="check"><input type="checkbox" [checked]="value().platforms.includes(p)" (change)="toggle('platforms', p, checked($event))" /> {{ words(p) }}</label>
        }
      </div>
    </fieldset>
    <fieldset class="field">
      <legend class="field__label">Played with</legend>
      <div class="actions">
        @for (p of vocab.inputs; track p) {
          <label class="check"><input type="checkbox" [checked]="(value().inputs ?? []).includes(p)" (change)="toggle('inputs', p, checked($event))" /> {{ words(p) }}</label>
        }
      </div>
    </fieldset>

    <div class="row row--2">
      <div class="field"><span class="field__label">Trailer <em>optional - the game moving, shown before the facts about it</em></span>
        <folio-media-picker [value]="value().trailerId ?? null" [kinds]="['Video']" label="The trailer" (picked)="patch({ trailerId: $event?.id ?? null })" /></div>
    </div>

    <div class="row row--3">
      <label class="field"><span class="field__label">Where it stands</span>
        <select class="input" (change)="patch({ status: raw($event) })">
          @for (s of vocab.releaseStatus; track s) { <option [value]="s" [selected]="s === value().status">{{ words(s) }}</option> }
        </select></label>
      <label class="field"><span class="field__label">Genre</span>
        <input class="input" [attr.maxlength]="limits.genre" [value]="value().genre ?? ''" (change)="patch({ genre: text($event) })" /></label>
      <label class="field"><span class="field__label">Playtime</span>
        <input class="input" [attr.maxlength]="limits.shortNote" [value]="value().playtime ?? ''" (change)="patch({ playtime: text($event) })" placeholder="20 minutes" /></label>
    </div>

    <div class="row row--2">
      <label class="field"><span class="field__label">Play it here <em>{{ unreachable() ? 'a released game needs this or a store page' : 'a WebGL build or an embed address' }}</em></span>
        <input class="input" type="url" [value]="value().playableUrl ?? ''" (change)="patch({ playableUrl: text($event) })" /></label>
      <label class="field"><span class="field__label">Build size <em>MB, 1 to 4000</em></span>
        <input class="input" type="number" min="1" max="4000" [value]="value().buildSizeMb ?? ''" (change)="patch({ buildSizeMb: num($event) })" /></label>
    </div>

    <div class="field">
      <span class="field__label">Store pages <em>each storefront once</em></span>
      @for (s of stores(); track $index; let i = $index) {
        <div class="row row--3">
          <select class="input" (change)="setStore(i, { store: raw($event) })" [attr.aria-label]="'Storefront ' + (i + 1)">
            @for (f of vocab.storefronts; track f) { <option [value]="f" [selected]="f === s.store" [disabled]="f !== s.store && usedStores().includes(f)">{{ words(f) }}</option> }
          </select>
          <input class="input" type="url" [value]="s.url" (change)="setStore(i, { url: raw($event).trim() })" [attr.aria-label]="'Store address ' + (i + 1)" placeholder="https://…" />
          <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeStore(i)" aria-label="Remove"><folio-icon name="trash" /></button>
        </div>
      }
      <div class="actions"><button class="button button--quiet" type="button" (click)="addStore()" [disabled]="stores().length >= vocab.storefronts.length">Add a store page</button></div>
    </div>

    <div class="row row--2">
      <label class="field"><span class="field__label">Team size <em>1 to 500</em></span>
        <input class="input" type="number" min="1" max="500" [value]="value().teamSize ?? ''" (change)="patch({ teamSize: num($event) })" /></label>
      <label class="field"><span class="field__label">Your role <em>{{ (value().teamSize ?? 0) > 1 ? 'required for a team' : 'optional' }}</em></span>
        <input class="input" [attr.maxlength]="limits.role" [value]="value().myRole ?? ''" (change)="patch({ myRole: text($event) })" /></label>
    </div>
    <div class="row row--2">
      <label class="field"><span class="field__label">Jam <em>{{ value().status === 'GameJam' ? 'required for a jam entry' : 'if it was made for one' }}</em></span>
        <input class="input" [attr.maxlength]="limits.jamName" [value]="value().jamName ?? ''" (change)="patch({ jamName: text($event) })" placeholder="Ludum Dare 56" /></label>
      <label class="field"><span class="field__label">Placement</span>
        <input class="input" [attr.maxlength]="limits.shortNote" [value]="value().jamPlacement ?? ''" (change)="patch({ jamPlacement: text($event) })" placeholder="12th of 1,400" /></label>
    </div>

    <h4 class="sub">Systems <span class="note count">{{ systems().length }} of at most {{ limits.systems }}</span></h4>
    <ol class="rows">
      @for (n of systems(); track $index; let i = $index) {
        <li class="rowcard">
          <div class="rowcard__bar">
            <p class="rowcard__n">{{ i + 1 }}. {{ n.name || 'Unnamed system' }}</p>
            <span class="actions">
              <button class="ibtn ibtn--small" type="button" (click)="moveSystem(i, -1)" [disabled]="i === 0" aria-label="Move up"><folio-icon name="chevron-up" /></button>
              <button class="ibtn ibtn--small" type="button" (click)="moveSystem(i, 1)" [disabled]="i === systems().length - 1" aria-label="Move down"><folio-icon name="chevron-down" /></button>
              <button class="ibtn ibtn--small ibtn--danger" type="button" (click)="removeSystem(i)" aria-label="Remove"><folio-icon name="trash" /></button>
            </span>
          </div>
          <label class="field"><span class="field__label">Name <em>required</em></span>
            <input class="input" [attr.maxlength]="sys.name" [value]="n.name" (change)="setSystem(i, { name: raw($event).trim() })" placeholder="Enemy pathfinding" /></label>
          <label class="field"><span class="field__label">The problem <em>required, up to {{ sys.problem }}</em></span>
            <textarea class="input input--area" rows="3" [attr.maxlength]="sys.problem" [value]="n.problem" (change)="setSystem(i, { problem: raw($event).trim() })"></textarea></label>
          <label class="field"><span class="field__label">The approach <em>required, up to {{ sys.approach }}</em></span>
            <textarea class="input input--area" rows="4" [attr.maxlength]="sys.approach" [value]="n.approach" (change)="setSystem(i, { approach: raw($event).trim() })"></textarea></label>
          <div class="row row--2">
            <label class="field"><span class="field__label">Snippet language <em>with a snippet, or neither</em></span>
              <select class="input" (change)="setSystem(i, { language: raw($event) || null })">
                <option value="" [selected]="!n.language">No snippet</option>
                @for (l of codeLanguages(n.language); track l.value) { <option [value]="l.value" [selected]="l.value === n.language">{{ l.name }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Source</span>
              <input class="input" type="url" [value]="n.sourceUrl ?? ''" (change)="setSystem(i, { sourceUrl: text($event) })" /></label>
          </div>
          <label class="field"><span class="field__label">Snippet</span>
            <textarea class="input input--area input--mono" rows="5" [value]="n.snippet ?? ''" (change)="setSystem(i, { snippet: raw($event).trim() ? raw($event) : null })"></textarea></label>
          <div class="field"><span class="field__label">Clip <em>a short film of it working</em></span>
            <folio-media-picker [value]="n.clipId ?? null" [kinds]="['Video']" [label]="'Clip for ' + (n.name || 'system ' + (i + 1))" (picked)="setSystem(i, { clipId: $event?.id ?? null })" /></div>
        </li>
      }
    </ol>
    <div class="actions"><button class="button button--quiet" type="button" (click)="addSystem()" [disabled]="systems().length >= limits.systems">Add a system</button></div>
  `
})
export class GameFacetForm {
  readonly value = input.required<GameFacet>();
  readonly changed = output<GameFacet>();

  readonly vocab = FACET_VOCAB;
  readonly limits = FACET_LIMITS.game;
  readonly sys = FACET_LIMITS.system;
  readonly words = words;
  readonly raw = valueOf;
  readonly text = textOf;
  readonly num = numberOf;
  readonly checked = checkedOf;

  /** The engines most games are made in; anything else is named by hand. */
  readonly engines = ['Unity', 'Unreal Engine', 'Godot', 'GameMaker', 'Bevy', 'Defold', 'Construct', 'RPG Maker', 'PICO-8', 'Phaser', 'MonoGame', 'Own engine'];
  /** Set when the owner picks "Another engine", so the name field stays open while it is empty. */
  private readonly otherChosen = signal(false);
  readonly otherEngine = computed(() => this.otherChosen() || (!!this.value().engine && !this.engines.includes(this.value().engine)));

  /** The code languages, with a stored one that is not on the list kept as an option. */
  codeLanguages(current: string | null | undefined): readonly { value: string; name: string }[] {
    return current && !CODE_LANGUAGES.some(l => l.value === current) ? [...CODE_LANGUAGES, { value: current, name: current }] : CODE_LANGUAGES;
  }

  chooseEngine(v: string): void {
    if (v === 'other') { this.otherChosen.set(true); this.patch({ engine: '' }); return; }
    this.otherChosen.set(false);
    this.patch({ engine: v });
  }

  readonly stores = computed(() => this.value().stores ?? []);
  readonly systems = computed(() => this.value().systems ?? []);
  readonly usedStores = computed(() => this.stores().map(s => s.store));
  readonly unreachable = computed(() => this.value().status === 'Released' && !this.value().playableUrl && this.stores().length === 0);

  patch(change: Partial<GameFacet>): void { this.changed.emit({ ...this.value(), ...change }); }

  toggle(key: 'platforms' | 'inputs', v: string, on: boolean): void {
    const now = (this.value()[key] ?? []).filter(x => x !== v);
    this.patch({ [key]: on ? [...now, v] : now });
  }

  addStore(): void {
    const free = FACET_VOCAB.storefronts.find(f => !this.usedStores().includes(f)) ?? 'Other';
    this.patch({ stores: [...this.stores(), { store: free, url: '' }] });
  }
  setStore(i: number, change: Partial<Store>): void { this.patch({ stores: this.stores().map((s, j) => (j === i ? { ...s, ...change } : s)) }); }
  removeStore(i: number): void { this.patch({ stores: this.stores().filter((_, j) => j !== i) }); }

  addSystem(): void { this.patch({ systems: [...this.systems(), { order: this.systems().length, name: '', problem: '', approach: '' }] }); }
  setSystem(i: number, change: Partial<SystemNote>): void { this.patch({ systems: this.systems().map((s, j) => (j === i ? { ...s, ...change } : s)) }); }
  removeSystem(i: number): void { this.patch({ systems: this.systems().filter((_, j) => j !== i) }); }
  moveSystem(i: number, by: number): void { this.patch({ systems: moved(this.systems(), i, by) }); }
}
