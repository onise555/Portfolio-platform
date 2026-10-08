import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../../core/api/api-origin';
import type { components } from '../../../core/api/schema';
import { toProblem } from '../../admin-api';

type Schemas = components['schemas'];
export type WorkItemDto = Schemas['WorkItemDto'];
export type FacetDto = Schemas['FacetDto'];
export type CodeFacet = Schemas['CodeFacetDto'];
export type GameFacet = Schemas['GameFacetDto'];
export type SystemNote = Schemas['SystemNoteDto'];
export type FilmFacet = Schemas['FilmFacetDto'];
export type Credit = Schemas['CreditDto'];
export type SequenceFacet = Schemas['SequenceFacetDto'];
export type Panel = Schemas['PanelDto'];
export type GalleryFacet = Schemas['GalleryFacetDto'];
export type GalleryItemDto = Schemas['GalleryItemDto'];
export type DesignFacet = Schemas['DesignFacetDto'];
export type ProvenanceFacet = Schemas['ProvenanceFacetDto'];
export type GenerationStep = Schemas['GenerationStepDto'];
export type Technology = Schemas['TechnologyDto'];
export type Tool = Schemas['ToolDto'];
export type Discipline = Schemas['DisciplineDto'];

/** A board and its pictures as the editor drafts them; the wire shape once the contract carries it. */
export interface BoardItemDraft { order: number; mediaId: string; caption?: string | null }
export interface BoardDraft { id: string; title: string; order: number; isPublic?: boolean; items: BoardItemDraft[] }
export interface BoardsFacet { boards: BoardDraft[] }

/** The eight kinds, in the order the editor lists them: what was built, then how it was made, then what was kept beside it. */
export const FACET_KINDS = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance', 'Boards'] as const;
export type FacetKind = (typeof FACET_KINDS)[number];

/** The payload key each kind travels under, which is its name in lower case. */
export type FacetPayload = Exclude<keyof FacetDto, 'type'> | 'boards';
export const payloadKey = (kind: FacetKind) => kind.toLowerCase() as FacetPayload;
/** The kind's payload on a facet the API returned - typed loosely until the contract carries every kind. */
export const payloadOf = (facet: FacetDto, kind: FacetKind): unknown => (facet as unknown as Record<string, unknown>)[payloadKey(kind)];

/**
 * The domain's vocabularies and limits, mirrored so a form stops where the factory would refuse.
 * The factories stay the judge - `FacetMapper.ToDomain` runs every one of them - and a refusal
 * still arrives as the invariant's own code; these only keep the owner from typing past a wall
 * they cannot see.
 */
export const FACET_VOCAB = {
  platforms: ['Windows', 'MacOS', 'Linux', 'Web', 'Android', 'iOS', 'Switch', 'PlayStation', 'Xbox'],
  inputs: ['KeyboardMouse', 'Gamepad', 'Touch', 'Motion'],
  releaseStatus: ['Prototype', 'GameJam', 'Demo', 'EarlyAccess', 'Released', 'Cancelled'],
  storefronts: ['Itch', 'Steam', 'GooglePlay', 'AppStore', 'GameJolt', 'Epic', 'Other'],
  filmFormats: ['ShortFilm', 'Ad', 'MusicVideo', 'Documentary', 'Trailer', 'Explainer', 'Titles'],
  productionRoles: ['Director', 'Writer', 'Storyboard', 'Editor', 'Sound', 'Vfx', 'FullProduction'],
  creditRoles: ['Music', 'Voice', 'Sound', 'Colour', 'Edit', 'Vfx', 'Camera', 'Writing', 'Other'],
  transitions: ['Cut', 'Dissolve', 'FadeIn', 'FadeOut', 'Wipe', 'MatchCut', 'SmashCut'],
  galleryLayouts: ['Grid', 'Masonry', 'Carousel'],
  stepKinds: ['Script', 'Reference', 'Still', 'Clip', 'Upscale', 'Grade', 'Sound', 'Cut']
} as const;

export const FACET_LIMITS = {
  code: { techStack: 20, role: 120 },
  game: { engine: 40, engineVersion: 20, shortNote: 40, genre: 40, role: 120, jamName: 80, systems: 12 },
  system: { name: 80, problem: 600, approach: 1200 },
  film: { client: 120, tools: 20, languageTag: 20, credits: 30, subtitles: 6 },
  credit: { name: 120, attribution: 300 },
  sequence: { minPanels: 3, maxPanels: 200, boardNote: 600 },
  panel: { shotNumber: 12, slugline: 120, action: 400, dialogue: 400, cameraNote: 120 },
  gallery: { items: 60, caption: 200 },
  boards: { boards: 20, title: 60, items: 60, caption: 200 },
  design: { client: 120, tools: 20, deliverables: 10, deliverable: 60 },
  provenance: { steps: 80, summary: 400 },
  step: { model: 80, modelVersion: 40, prompt: 4000, negativePrompt: 1000, references: 10, notes: 600 }
} as const;

/** Words for the enum values that are two words run together. */
const WORDS: Record<string, string> = {
  KeyboardMouse: 'Keyboard and mouse', MacOS: 'macOS', GameJam: 'Game jam', EarlyAccess: 'Early access',
  GooglePlay: 'Google Play', AppStore: 'App Store', GameJolt: 'Game Jolt', ShortFilm: 'Short film',
  MusicVideo: 'Music video', FullProduction: 'Full production', Vfx: 'VFX', FadeIn: 'Fade in',
  FadeOut: 'Fade out', MatchCut: 'Match cut', SmashCut: 'Smash cut', Itch: 'itch.io'
};
export const words = (v: string) => WORDS[v] ?? v;

/** What each kind is called on screen: the domain's kind names are not the owner's words. */
export const FACET_NAMES: Record<FacetKind, string> = {
  Code: 'Software', Game: 'Game', Film: 'Film', Sequence: 'Storyboard', Gallery: 'Gallery', Design: 'Design',
  Provenance: 'How it was generated', Boards: 'Boards'
};

/** What each kind is, in a line, for the "add" list and the panel heading. */
export const FACET_ABOUT: Record<FacetKind, string> = {
  Code: 'Software: the stack, the repository, where it runs.',
  Game: 'A game: engine, platforms, release, the systems worth explaining.',
  Film: 'A film: format, your role, the video, credits.',
  Sequence: 'A storyboard: panels with shot numbers, action and dialogue.',
  Gallery: 'A set of images shown together.',
  Design: 'Design work: the practice, the client, what was handed over.',
  Provenance: 'How a generated piece was made: models, prompts, seeds, references.',
  Boards: 'Folders of pictures kept with the piece: character sheets, locations, style frames, environments, UI, assets.'
};

/**
 * The two facet routes. One PUT for every kind - the payload names which - and one DELETE by
 * kind; both answer 204, so the editor re-reads the piece afterwards rather than trusting what
 * it sent.
 */
@Injectable({ providedIn: 'root' })
export class FacetsApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  /** Adds or replaces one facet. */
  set(workItemId: string, facet: FacetDto): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${workItemId}/facets`, facet).pipe(catchError(toProblem));
  }

  remove(workItemId: string, kind: FacetKind): Observable<void> {
    return this.http.delete<void>(`${this.base}/work/${workItemId}/facets/${kind}`).pipe(catchError(toProblem));
  }

  technologies(): Observable<Technology[]> {
    return this.http.get<Technology[]>(`${this.base}/technologies`).pipe(catchError(toProblem));
  }

  tools(): Observable<Tool[]> {
    return this.http.get<Tool[]>(`${this.base}/tools`).pipe(catchError(toProblem));
  }

  disciplines(): Observable<Discipline[]> {
    return this.http.get<Discipline[]>(`${this.base}/disciplines`).pipe(catchError(toProblem));
  }
}

// --- reading the form ---------------------------------------------------------------------------

export const valueOf = (e: Event) => (e.target as HTMLInputElement).value;
export const checkedOf = (e: Event) => (e.target as HTMLInputElement).checked;
/** Empty is null; anything else is the trimmed text. */
export const textOf = (e: Event) => { const v = valueOf(e).trim(); return v ? v : null; };
/** Empty is null; a number field that does not parse is null too, and the factory says why. */
export const numberOf = (e: Event) => { const v = valueOf(e).trim(); if (!v) return null; const n = Number(v); return Number.isFinite(n) ? Math.trunc(n) : null; };
/** One entry per line, blank lines dropped. */
export const linesOf = (e: Event) => valueOf(e).split('\n').map(l => l.trim()).filter(l => l.length > 0);
/** Comma- or space-separated tags: "en, ka" gives ["en", "ka"]. */
export const tagsOf = (e: Event) => valueOf(e).split(/[\s,]+/).map(l => l.trim()).filter(l => l.length > 0);

/** Swap two rows; out of range is a no-op. */
export function moved<T>(list: readonly T[], i: number, by: number): T[] {
  const j = i + by;
  if (j < 0 || j >= list.length) return [...list];
  const next = [...list];
  [next[i], next[j]] = [next[j], next[i]];
  return next;
}
