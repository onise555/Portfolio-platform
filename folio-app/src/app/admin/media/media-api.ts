import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';
import type { UsageRef } from '../shared/usages';

type Schemas = components['schemas'];
export type MediaAsset = Schemas['MediaAssetDto'];
export type MediaVariant = Schemas['MediaVariantDto'];
export type CreateMedia = Schemas['CreateMediaRequest'];
export type LibraryDetails = Schemas['MediaLibraryDetailsRequest'];
export type Rendition = Schemas['MediaRenditionRequest'];
export type MediaCollection = Schemas['MediaCollectionDto'];
export type CollectionBody = Schemas['MediaCollectionRequest'];
export type WorkSummary = Schemas['WorkItemSummaryDto'];
export type MediaSummary = Schemas['MediaSummaryDto'];

/** The domain's vocabularies and limits for the media forms. */
export const MEDIA_KINDS = ['Image', 'Video', 'Model'] as const;
export const VARIANT_FORMATS = ['Avif', 'WebP', 'Jpeg'] as const;
export const COLLECTION_KINDS = ['Board', 'Gallery', 'References', 'Loose'] as const;
export const MEDIA_LIMITS = {
  title: 120, fileName: 260, license: 120, attribution: 300, contentType: 100, placeholder: 200,
  variants: 24, variantWidthMax: 8000, collectionName: 80, collectionItems: 400
} as const;

/** What each collection kind is for, in a line. */
export const COLLECTION_ABOUT: Record<string, string> = {
  Board: 'A storyboard or mood board, kept with one piece of work.',
  Gallery: 'Pictures that belong together, kept side by side.',
  References: 'What a generated piece was made from.',
  Loose: 'A folder, for keeping the library tidy.'
};

/**
 * The media routes round one did not reach: one asset in full, registering a file that is
 * already in storage, the library's filing (title, provenance, licence), the rendition the
 * resizer produced, and collections - boards, galleries, reference sets and folders.
 *
 * The single read is the one that carries the filing and the usage count; the list leaves the
 * count out rather than walk every reference once per row. Writes answer 204 and the screens
 * read the asset again, because the server may have normalised what it was sent.
 */
@Injectable({ providedIn: 'root' })
export class MediaApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  /** The library at a glance: the chips' counts, the files nothing uses, the room used and allowed. */
  summary(): Observable<MediaSummary> {
    return this.http.get<MediaSummary>(`${this.base}/media/summary`).pipe(catchError(toProblem));
  }

  get(id: string): Observable<MediaAsset> {
    return this.http.get<MediaAsset>(`${this.base}/media/${id}`).pipe(catchError(toProblem));
  }

  /** Every place that holds the file, the bin included; empty means it can be deleted. */
  usages(id: string): Observable<UsageRef[]> {
    return this.http.get<UsageRef[]>(`${this.base}/media/${id}/usages`).pipe(catchError(toProblem));
  }

  /**
   * A new file behind the same asset: the id, alt text, record and every place that uses it stay;
   * the bytes, size, type and sizes made from it are the new file's. Same kind only.
   */
  replaceFile(id: string, file: File): Observable<MediaAsset> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.put<MediaAsset>(`${this.base}/media/${id}/file`, form).pipe(catchError(toProblem));
  }

  /** Registers an object already in storage. Answers the new id. Images need alt text. */
  create(body: CreateMedia): Observable<string> {
    return this.http.post<string>(`${this.base}/media`, body).pipe(catchError(toProblem));
  }

  /** Replaces all five at once; send what the read gave back for the ones not being changed. */
  setLibraryDetails(id: string, body: LibraryDetails): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${id}/library`, body).pipe(catchError(toProblem));
  }

  /** The still shown before a video plays; null clears it. */
  setPoster(id: string, posterId: string | null): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${id}/poster`, { posterId }).pipe(catchError(toProblem));
  }

  /** A WebVTT track in one language; the same language again replaces. */
  addCaptions(id: string, file: File, language: string, label: string | null): Observable<MediaAsset> {
    const form = new FormData();
    form.append('file', file, file.name);
    form.append('language', language);
    if (label) form.append('label', label);
    return this.http.post<MediaAsset>(`${this.base}/media/${id}/captions`, form).pipe(catchError(toProblem));
  }

  removeCaptions(id: string, language: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/media/${id}/captions/${encodeURIComponent(language)}`).pipe(catchError(toProblem));
  }

  setRendition(id: string, body: Rendition): Observable<void> {
    return this.http.put<void>(`${this.base}/media/${id}/rendition`, body).pipe(catchError(toProblem));
  }

  // --- collections ----------------------------------------------------------------------------

  collections(): Observable<MediaCollection[]> {
    return this.http.get<MediaCollection[]>(`${this.base}/media/collections`).pipe(catchError(toProblem));
  }

  /** A board names the work item it belongs to; the other kinds do not. Answers the new id. */
  createCollection(body: CollectionBody): Observable<string> {
    return this.http.post<string>(`${this.base}/media/collections`, body).pipe(catchError(toProblem));
  }

  /** The route takes the whole request but changes only the name; kind and piece are fixed at creation. */
  renameCollection(id: string, body: CollectionBody): Observable<void> {
    return this.http.put<void>(`${this.base}/media/collections/${id}`, body).pipe(catchError(toProblem));
  }

  /** Order comes from position. Answers the item count. */
  setCollectionItems(id: string, mediaIds: string[]): Observable<number> {
    return this.http.put<number>(`${this.base}/media/collections/${id}/items`, { mediaIds }).pipe(catchError(toProblem));
  }

  /** The folder goes; the images stay in the library. */
  deleteCollection(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/media/collections/${id}`).pipe(catchError(toProblem));
  }
}

/** SHA-256 of a local file, in hex: what the checksum field holds, computed rather than typed. */
export async function sha256(file: File): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', await file.arrayBuffer());
  return [...new Uint8Array(digest)].map(b => b.toString(16).padStart(2, '0')).join('');
}
