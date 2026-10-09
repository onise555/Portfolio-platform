import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';
import type { SchemaDoc } from '../shared/schema-browser';
import type { Page } from '../../core/api/models';

type Schemas = components['schemas'];
export type WorkItemDto = Schemas['WorkItemDto'];
export type WorkSummary = Schemas['WorkItemSummaryDto'];
export type WorkBasics = Schemas['UpdateWorkBasicsRequest'];
export type BlockDto = Schemas['BlockDto'];
export type LayoutSpec = Schemas['LayoutSpecDto'];
export type Tag = Schemas['TagDto'];
export type Technology = Schemas['TechnologyDto'];
export type Discipline = Schemas['DisciplineDto'];
export type SpecPreset = Schemas['SpecPresetDto'];
export type RepositoryDraft = Schemas['RepositoryDraftDto'];
export type RepositoryImport = Schemas['RepositoryImportResultDto'];
export type ShareLinkCreated = Schemas['ShareLinkCreatedDto'];
export type DraftPreview = Schemas['DraftPreviewDto'];

/** How the work list narrows; every part optional. */
export interface WorkFilter {
  q?: string | null;
  state?: string | null;
  facets?: readonly string[] | null;
  tags?: readonly string[] | null;
  disciplines?: readonly string[] | null;
  /** `updated`: the most recently changed first (the sheet's order); left out, by publication. */
  sort?: 'updated' | null;
}

/** A piece as read, with the version the next conditional write has to name. */
export interface Versioned<T> { value: T; etag: string | null; }

/**
 * The work routes round one did not reach: the version a basics save must echo, tags, publishing
 * later, the layout override, one block at a time, the bin, and a piece drafted from a
 * repository.
 *
 * `PUT /work/{id}` is a conditional write (`RequiresIfMatch`): the read answers an ETag and the
 * save must send it back as `If-Match`, or the API answers 428; if somebody saved in between it
 * answers 412 `concurrency.version_mismatch` and the editor asks the owner to read again. Every
 * other write here answers 204 or a count, and the editor re-reads the piece afterwards.
 */
@Injectable({ providedIn: 'root' })
export class WorkApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  // --- the list -------------------------------------------------------------------------------

  /** Every piece, drafts included, narrowed by words, state, kind, tags and practices. */
  list(portfolioId: string, page: number, size: number, filter: WorkFilter = {}): Observable<Page<WorkSummary>> {
    let params = new HttpParams().set('page', page).set('size', size);
    if (filter.state) params = params.set('state', filter.state);
    if (filter.q?.trim()) params = params.set('q', filter.q.trim());
    if (filter.facets?.length) params = params.set('facets', filter.facets.join(','));
    if (filter.tags?.length) params = params.set('tags', filter.tags.join(','));
    if (filter.disciplines?.length) params = params.set('disciplines', filter.disciplines.join(','));
    if (filter.sort) params = params.set('sort', filter.sort);
    return this.http.get<Page<WorkSummary>>(`${this.base}/portfolios/${portfolioId}/work`, { params }).pipe(catchError(toProblem));
  }

  // --- the piece and its version --------------------------------------------------------------

  item(id: string): Observable<Versioned<WorkItemDto>> {
    return this.http.get<WorkItemDto>(`${this.base}/work/${id}`, { observe: 'response' }).pipe(
      map(r => ({ value: r.body as WorkItemDto, etag: r.headers.get('ETag') })),
      catchError(toProblem));
  }

  /** The version read, or `*` when the read carried none - the API's own opt-out. */
  updateBasics(id: string, body: WorkBasics, etag: string | null): Observable<void> {
    const headers = new HttpHeaders({ 'If-Match': etag ?? '*' });
    return this.http.put<void>(`${this.base}/work/${id}`, body, { headers }).pipe(catchError(toProblem));
  }

  // --- tags, schedule, layout -----------------------------------------------------------------

  setTags(id: string, tagIds: string[]): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${id}/tags`, { tagIds }).pipe(catchError(toProblem));
  }

  /** A moment in the future, with its offset. The invariants are checked again when it comes due. */
  schedule(id: string, at: string): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${id}/schedule`, { at }).pipe(catchError(toProblem));
  }

  cancelSchedule(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/work/${id}/schedule`).pipe(catchError(toProblem));
  }

  /** null clears the override and the preset takes over. */
  setLayout(id: string, layout: LayoutSpec | null): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${id}/layout`, { layout }).pipe(catchError(toProblem));
  }

  compositionSchema(): Observable<SchemaDoc> {
    return this.http.get<SchemaDoc>(`${this.base}/schemas/composition`).pipe(catchError(toProblem));
  }

  presets(portfolioId: string): Observable<SpecPreset[]> {
    return this.http.get<SpecPreset[]>(`${this.base}/portfolios/${portfolioId}/presets`).pipe(catchError(toProblem));
  }

  // --- one block at a time --------------------------------------------------------------------

  /** Appends at the end; answers the new count. */
  appendBlock(id: string, block: BlockDto): Observable<number> {
    return this.http.post<number>(`${this.base}/work/${id}/blocks`, { block }).pipe(catchError(toProblem));
  }

  /** Removes one and closes the gap; answers the new count. */
  removeBlock(id: string, blockId: string): Observable<number> {
    return this.http.delete<number>(`${this.base}/work/${id}/blocks/${blockId}`).pipe(catchError(toProblem));
  }

  // --- the bin --------------------------------------------------------------------------------

  /** The first call bins it; the second, on a binned piece, destroys it. */
  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/work/${id}`).pipe(catchError(toProblem));
  }

  bin(portfolioId: string): Observable<WorkSummary[]> {
    return this.http.get<WorkSummary[]>(`${this.base}/portfolios/${portfolioId}/work/bin`).pipe(catchError(toProblem));
  }

  restore(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/work/${id}/restore`, {}).pipe(catchError(toProblem));
  }

  // --- from a repository ----------------------------------------------------------------------

  /** Reads the repository into a draft. Nothing is created. */
  draftFromRepository(portfolioId: string, repositoryUrl: string): Observable<RepositoryDraft> {
    return this.http.post<RepositoryDraft>(`${this.base}/portfolios/${portfolioId}/work/from-repository`, { repositoryUrl }).pipe(catchError(toProblem));
  }

  confirmRepositoryDraft(portfolioId: string, draft: RepositoryDraft, disciplineIds: string[]): Observable<RepositoryImport> {
    return this.http.post<RepositoryImport>(`${this.base}/portfolios/${portfolioId}/work/from-repository/confirm`, { draft, disciplineIds }).pipe(catchError(toProblem));
  }

  // --- vocabulary -----------------------------------------------------------------------------

  tags(): Observable<Tag[]> {
    return this.http.get<Tag[]>(`${this.base}/tags`).pipe(catchError(toProblem));
  }

  /** A new tag in the shared vocabulary; the server makes its slug from the name. Answers the id. */
  createTag(name: string): Observable<string> {
    return this.http.post<string>(`${this.base}/tags`, { name }).pipe(catchError(toProblem));
  }

  // --- a look before publishing ---------------------------------------------------------------

  /**
   * A draft has no public address yet, so its preview is a private link: one day long, this piece
   * only, drafts included. It is not a share link - not listed with them, not counted against the
   * CV cap - and the public share routes open it.
   */
  previewLink(workItemId: string): Observable<DraftPreview> {
    return this.http.post<DraftPreview>(`${this.base}/work/${workItemId}/preview`, {}).pipe(catchError(toProblem));
  }

  /**
   * A draft copy made by the server in one step: blocks, facets, tags, practices, layout and cover,
   * at "{slug}-copy" (numbered while taken). The SEO record, awards, translations, history and
   * schedule stay with the original. Answers the copy's id.
   */
  duplicate(workItemId: string): Observable<string> {
    return this.http.post<string>(`${this.base}/work/${workItemId}/duplicate`, {}).pipe(catchError(toProblem));
  }

  technologies(): Observable<Technology[]> {
    return this.http.get<Technology[]>(`${this.base}/technologies`).pipe(catchError(toProblem));
  }
}
