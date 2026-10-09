import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type Technology = Schemas['TechnologyDto'];
export type Tool = Schemas['ToolDto'];
export type Tag = Schemas['TagDto'];
export type Discipline = Schemas['DisciplineDto'];
export type TaxonomyBody = Schemas['TaxonomyRequest'];
export type TagBody = Schemas['TagRequest'];
export type DisciplineBody = Schemas['DisciplineRequest'];
export type PresentationBody = Schemas['PresentationRequest'];
/** How many places hold one entry: the length of its "Used in…" list. */
export type UsageCount = Schemas['UsageCountDto'];
/** The route segment of each vocabulary. */
export type TaxonomyKind = 'technologies' | 'tools' | 'tags' | 'disciplines';
/** One place an entry is named: what kind of thing it is, which one, and its title. */
export interface Usage { kind: string; id: string; title: string; }

/**
 * The shared vocabulary: technologies, tools, tags and disciplines. One list each for the whole
 * instance rather than one per portfolio, which is why none of these routes takes a portfolio id
 * and why writing to them is an administrator's act - a rename here lands on every piece that
 * names the entry. A create answers the new id; a delete of something still named somewhere is
 * refused with a count (`<kind>.in_use`, 409) instead of leaving work pointing at nothing.
 */
@Injectable({ providedIn: 'root' })
export class TaxonomyApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- technologies ---------------------------------------------------------------------------

  technologies(): Observable<Technology[]> {
    return this.http.get<Technology[]>(`${this.base}/technologies`).pipe(catchError(toProblem));
  }

  technology(id: string): Observable<Technology> {
    return this.http.get<Technology>(`${this.base}/technologies/${id}`).pipe(catchError(toProblem));
  }

  createTechnology(body: TaxonomyBody): Observable<string> {
    return this.http.post<string>(`${this.base}/technologies`, body).pipe(catchError(toProblem));
  }

  updateTechnology(id: string, body: TaxonomyBody): Observable<void> {
    return this.http.put<void>(`${this.base}/technologies/${id}`, body).pipe(catchError(toProblem));
  }

  /** The site and the icon key, set apart from the name because they change for other reasons. */
  setTechnologyPresentation(id: string, body: PresentationBody): Observable<void> {
    return this.http.put<void>(`${this.base}/technologies/${id}/presentation`, body).pipe(catchError(toProblem));
  }

  deleteTechnology(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/technologies/${id}`).pipe(catchError(toProblem));
  }

  // --- tools ----------------------------------------------------------------------------------

  tools(): Observable<Tool[]> {
    return this.http.get<Tool[]>(`${this.base}/tools`).pipe(catchError(toProblem));
  }

  tool(id: string): Observable<Tool> {
    return this.http.get<Tool>(`${this.base}/tools/${id}`).pipe(catchError(toProblem));
  }

  createTool(body: TaxonomyBody): Observable<string> {
    return this.http.post<string>(`${this.base}/tools`, body).pipe(catchError(toProblem));
  }

  updateTool(id: string, body: TaxonomyBody): Observable<void> {
    return this.http.put<void>(`${this.base}/tools/${id}`, body).pipe(catchError(toProblem));
  }

  setToolPresentation(id: string, body: PresentationBody): Observable<void> {
    return this.http.put<void>(`${this.base}/tools/${id}/presentation`, body).pipe(catchError(toProblem));
  }

  deleteTool(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/tools/${id}`).pipe(catchError(toProblem));
  }

  // --- tags -----------------------------------------------------------------------------------

  tags(): Observable<Tag[]> {
    return this.http.get<Tag[]>(`${this.base}/tags`).pipe(catchError(toProblem));
  }

  tag(id: string): Observable<Tag> {
    return this.http.get<Tag>(`${this.base}/tags/${id}`).pipe(catchError(toProblem));
  }

  /** The slug may be left out: the API derives it from the name. */
  createTag(body: TagBody): Observable<string> {
    return this.http.post<string>(`${this.base}/tags`, body).pipe(catchError(toProblem));
  }

  updateTag(id: string, body: TagBody): Observable<void> {
    return this.http.put<void>(`${this.base}/tags/${id}`, body).pipe(catchError(toProblem));
  }

  deleteTag(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/tags/${id}`).pipe(catchError(toProblem));
  }

  // --- disciplines ----------------------------------------------------------------------------

  disciplines(): Observable<Discipline[]> {
    return this.http.get<Discipline[]>(`${this.base}/disciplines`).pipe(catchError(toProblem));
  }

  discipline(id: string): Observable<Discipline> {
    return this.http.get<Discipline>(`${this.base}/disciplines/${id}`).pipe(catchError(toProblem));
  }

  createDiscipline(body: DisciplineBody): Observable<string> {
    return this.http.post<string>(`${this.base}/disciplines`, body).pipe(catchError(toProblem));
  }

  updateDiscipline(id: string, body: DisciplineBody): Observable<void> {
    return this.http.put<void>(`${this.base}/disciplines/${id}`, body).pipe(catchError(toProblem));
  }

  deleteDiscipline(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/disciplines/${id}`).pipe(catchError(toProblem));
  }

  // --- any kind -------------------------------------------------------------------------------

  /**
   * Where an entry is named: each piece, page, face or section, with its id for a link into the
   * admin. Read as a list or as `{ items }`, whichever the route answers.
   */
  usages(kind: TaxonomyKind, id: string): Observable<Usage[]> {
    return this.http.get<Usage[] | { items: Usage[] }>(`${this.base}/${kind}/${id}/usages`).pipe(
      map(r => (Array.isArray(r) ? r : r?.items ?? [])),
      catchError(toProblem)
    );
  }

  /** How many places hold each entry of a kind - the number on every row; zero is an entry nothing uses. */
  usageCounts(kind: TaxonomyKind): Observable<UsageCount[]> {
    return this.http.get<UsageCount[]>(`${this.base}/${kind}/usage-counts`).pipe(catchError(toProblem));
  }

  /** The whole vocabulary's order: every entry exactly once, in the order it should appear. */
  reorder(kind: TaxonomyKind, ids: string[]): Observable<void> {
    return this.http.put<void>(`${this.base}/${kind}/order`, { ids }).pipe(catchError(toProblem));
  }

  /** Moves every reference from one entry to another of the same kind, then deletes the first. */
  merge(kind: TaxonomyKind, id: string, intoId: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${kind}/${id}/merge`, { intoId }).pipe(catchError(toProblem));
  }
}
