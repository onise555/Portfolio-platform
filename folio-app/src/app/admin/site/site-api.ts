import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, Signal, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Observable, catchError, map, of, startWith, switchMap, throwError } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import { ApiProblem, Block, OwnerPage, Thread, WorkItem, WorkItemSummary } from '../../core/api/models';
import type { components } from '../../core/api/schema';

type Schemas = components['schemas'];

// --- the shapes this half of the admin reads and writes ---------------------------------------
export type PortfolioExport = Schemas['PortfolioExportDto'];
export type PortfolioAdmin = Schemas['PortfolioAdminDto'];
export type SiteSettings = Schemas['SiteSettingsDto'];
export type SiteSettingsRequest = Schemas['SiteSettingsRequest'];
export type PageRequest = Schemas['PageRequest'];
export type UpdatePageRequest = Schemas['UpdatePageRequest'];
export type PageTranslationRequest = Schemas['PageTranslationRequest'];
export type ThreadRequest = Schemas['ThreadRequest'];
export type ThreadEvidence = Schemas['ThreadEvidenceDto'];
export type ThreadTranslationRequest = Schemas['ThreadTranslationRequest'];
export type Discipline = Schemas['DisciplineDto'];
export type DisciplineRequest = Schemas['DisciplineRequest'];
export type Technology = Schemas['TechnologyDto'];
export type Tool = Schemas['ToolDto'];
export type Tag = Schemas['TagDto'];
export type TaxonomyRequest = Schemas['TaxonomyRequest'];
export type TagRequest = Schemas['TagRequest'];
export type PresentationRequest = Schemas['PresentationRequest'];
export type Redirect = Schemas['RedirectDto'];
export type RedirectRequest = Schemas['RedirectRequest'];
export type Theme = Schemas['ThemeDto'];
export type ThemePayload = Schemas['ThemePayload'];
export type Palette = Schemas['PaletteDto'];
export type Snapshot = Schemas['ContentSnapshotDto'];
export type Preset = Schemas['SpecPresetDto'];
export type PresetRequest = Schemas['SpecPresetRequest'];
export type Section = Schemas['SectionDto'];
export type FeedbackPolicy = Schemas['FeedbackPolicyRequest'];
export type ProfileTranslationRequest = Schemas['ProfileTranslationRequest'];
export type ContactRequest = Schemas['UpdateContactRequest'];
export type SocialLink = Schemas['SocialLinkDto'];
export type SeoRequest = Schemas['PortfolioSeoRequest'];
export type Experience = Schemas['ExperienceDto'];
export type Education = Schemas['EducationDto'];
export type Certificate = Schemas['CertificateDto'];
export type LanguageEntry = Schemas['LanguageDto'];
export type Skill = Schemas['SkillDto'];
export type MediaAsset = Schemas['MediaAssetDto'];
export type { OwnerPage, Thread, WorkItem, WorkItemSummary, Block };

/** The two languages the domain knows; the portfolio's own is one, the translation the other. */
export const LANGUAGES = ['en', 'ka'] as const;

// --- three states, never one null ---------------------------------------------------------------

/** What a data-bound view holds: still asking, answered, or refused - and why. */
export type Remote<T> = { state: 'loading' } | { state: 'ready'; data: T } | { state: 'error'; problem: ApiProblem };

/**
 * A `Remote` signal that re-asks when its inputs change and when `reload()` is called. The call
 * returns null while an input is missing (no portfolio yet), which reads as loading. Call it in
 * an injection context - a field initialiser is one.
 */
export function remote<T>(call: () => Observable<T> | null): { value: Signal<Remote<T>>; reload: () => void } {
  const tick = signal(0);
  const value = toSignal(
    toObservable(computed(() => ({ source: call(), n: tick() }))).pipe(
      switchMap(({ source }) =>
        source
          ? source.pipe(
              map((data): Remote<T> => ({ state: 'ready', data })),
              startWith({ state: 'loading' } as Remote<T>),
              catchError(problem => of<Remote<T>>({ state: 'error', problem: problem as ApiProblem }))
            )
          : of<Remote<T>>({ state: 'loading' })
      )
    ),
    { initialValue: { state: 'loading' } as Remote<T> }
  );
  return { value, reload: () => tick.update(n => n + 1) };
}

/** One line that names the cause - the server's own sentence when it gave one. */
export function reason(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  return p.detail || p.title || 'That did not go through.';
}

/** The count a 409 carries ("...referenced by 3 item(s)..."), as "In use by 3", or the detail. */
export function inUse(e: unknown): string {
  const p = e as Partial<ApiProblem>;
  const m = /by (\d+)/.exec(p.detail ?? '');
  if (p.code?.endsWith('in_use') && m) return `In use by ${m[1]}. Detach it before deleting.`;
  return reason(e);
}

/**
 * The owner's side of the site itself: pages, throughlines, the vocabulary, redirects, themes,
 * and the portfolio's settings. The same cookie, the same antiforgery header, the same
 * `ApiProblem` on refusal as `AdminApi`; kept apart so that file stays about the work.
 *
 * Two reads are not what they look like. There is no owner route that lists pages or threads -
 * the public lists hide drafts and need a published portfolio - so both come from the export,
 * which is the owner's whole portfolio in one answer. It is heavier than a list but it is the
 * only read that shows a draft page, and a page is a draft from the moment it is made.
 */
@Injectable({ providedIn: 'root' })
export class SiteApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${inject(API_ORIGIN).replace(/\/$/, '')}/api/v1`;

  // --- the portfolio, whole ----------------------------------------------------------------------

  portfolio(id: string): Observable<PortfolioAdmin> {
    return this.get(`/portfolios/${id}`);
  }

  /** Everything the owner has, including the draft pages no other read shows. */
  export(portfolioId: string): Observable<PortfolioExport> {
    return this.get(`/portfolios/${portfolioId}/export`);
  }

  work(portfolioId: string): Observable<WorkItemSummary[]> {
    const params = new HttpParams().set('page', 1).set('size', 200);
    return this.http.get<{ items: WorkItemSummary[] }>(`${this.base}/portfolios/${portfolioId}/work`, { params })
      .pipe(map(p => p.items), catchError(toProblem));
  }

  media(): Observable<MediaAsset[]> {
    const params = new HttpParams().set('page', 1).set('size', 200);
    return this.http.get<{ items: MediaAsset[] }>(`${this.base}/media`, { params }).pipe(map(p => p.items), catchError(toProblem));
  }

  // --- pages ---------------------------------------------------------------------------------------

  createPage(portfolioId: string, body: PageRequest): Observable<string> { return this.post(`/portfolios/${portfolioId}/pages`, body); }
  updatePage(id: string, body: UpdatePageRequest): Observable<void> { return this.put(`/pages/${id}`, body); }
  replacePageBlocks(id: string, blocks: Block[]): Observable<number> { return this.put(`/pages/${id}/blocks`, { blocks }); }
  publishPage(id: string): Observable<void> { return this.post(`/pages/${id}/publish`, {}); }
  unpublishPage(id: string): Observable<void> { return this.post(`/pages/${id}/unpublish`, {}); }
  deletePage(id: string): Observable<void> { return this.delete(`/pages/${id}`); }
  setPageTranslation(id: string, language: string, body: PageTranslationRequest): Observable<void> {
    return this.put(`/pages/${id}/translations/${language}`, body);
  }
  deletePageTranslation(id: string, language: string): Observable<void> { return this.delete(`/pages/${id}/translations/${language}`); }
  /** The published page in a language, from the public side; null when it is not there to read. */
  publicPage(portfolioSlug: string, pageSlug: string, lang: string): Observable<OwnerPage | null> {
    const params = new HttpParams().set('lang', lang);
    return this.http.get<OwnerPage>(`${this.base}/public/portfolios/${portfolioSlug}/pages/${pageSlug}`, { params }).pipe(catchError(() => of(null)));
  }

  // --- threads ------------------------------------------------------------------------------------

  createThread(portfolioId: string, body: ThreadRequest): Observable<string> { return this.post(`/portfolios/${portfolioId}/threads`, body); }
  updateThread(id: string, body: ThreadRequest): Observable<void> { return this.put(`/threads/${id}`, body); }
  deleteThread(id: string): Observable<void> { return this.delete(`/threads/${id}`); }
  setThreadTranslation(id: string, language: string, body: ThreadTranslationRequest): Observable<void> {
    return this.put(`/threads/${id}/translations/${language}`, body);
  }
  deleteThreadTranslation(id: string, language: string): Observable<void> { return this.delete(`/threads/${id}/translations/${language}`); }
  publicThread(portfolioSlug: string, threadSlug: string, lang: string): Observable<Thread | null> {
    const params = new HttpParams().set('lang', lang);
    return this.http.get<Thread>(`${this.base}/public/portfolios/${portfolioSlug}/threads/${threadSlug}`, { params }).pipe(catchError(() => of(null)));
  }

  // --- the vocabulary -------------------------------------------------------------------------------

  disciplines(): Observable<Discipline[]> { return this.get('/disciplines'); }
  discipline(id: string): Observable<Discipline> { return this.get(`/disciplines/${id}`); }
  createDiscipline(body: DisciplineRequest): Observable<string> { return this.post('/disciplines', body); }
  updateDiscipline(id: string, body: DisciplineRequest): Observable<void> { return this.put(`/disciplines/${id}`, body); }
  deleteDiscipline(id: string): Observable<void> { return this.delete(`/disciplines/${id}`); }

  technologies(): Observable<Technology[]> { return this.get('/technologies'); }
  technology(id: string): Observable<Technology> { return this.get(`/technologies/${id}`); }
  createTechnology(body: TaxonomyRequest): Observable<string> { return this.post('/technologies', body); }
  updateTechnology(id: string, body: TaxonomyRequest): Observable<void> { return this.put(`/technologies/${id}`, body); }
  setTechnologyPresentation(id: string, body: PresentationRequest): Observable<void> { return this.put(`/technologies/${id}/presentation`, body); }
  deleteTechnology(id: string): Observable<void> { return this.delete(`/technologies/${id}`); }

  tools(): Observable<Tool[]> { return this.get('/tools'); }
  tool(id: string): Observable<Tool> { return this.get(`/tools/${id}`); }
  createTool(body: TaxonomyRequest): Observable<string> { return this.post('/tools', body); }
  updateTool(id: string, body: TaxonomyRequest): Observable<void> { return this.put(`/tools/${id}`, body); }
  setToolPresentation(id: string, body: PresentationRequest): Observable<void> { return this.put(`/tools/${id}/presentation`, body); }
  deleteTool(id: string): Observable<void> { return this.delete(`/tools/${id}`); }

  tags(): Observable<Tag[]> { return this.get('/tags'); }
  tag(id: string): Observable<Tag> { return this.get(`/tags/${id}`); }
  createTag(body: TagRequest): Observable<string> { return this.post('/tags', body); }
  updateTag(id: string, body: TagRequest): Observable<void> { return this.put(`/tags/${id}`, body); }
  deleteTag(id: string): Observable<void> { return this.delete(`/tags/${id}`); }

  /** What a piece is filed under: its practices and its tags. */
  setWorkDisciplines(workItemId: string, disciplineIds: string[]): Observable<void> { return this.put(`/work/${workItemId}/disciplines`, { disciplineIds }); }
  setWorkTags(workItemId: string, tagIds: string[]): Observable<void> { return this.put(`/work/${workItemId}/tags`, { tagIds }); }

  // --- redirects -----------------------------------------------------------------------------------

  redirects(portfolioId: string): Observable<Redirect[]> { return this.get(`/portfolios/${portfolioId}/redirects`); }
  createRedirect(portfolioId: string, body: RedirectRequest): Observable<string> { return this.post(`/portfolios/${portfolioId}/redirects`, body); }
  updateRedirect(id: string, body: RedirectRequest): Observable<void> { return this.put(`/redirects/${id}`, body); }
  deleteRedirect(id: string): Observable<void> { return this.delete(`/redirects/${id}`); }

  // --- themes and presets -----------------------------------------------------------------------------

  themes(portfolioId: string): Observable<Theme[]> { return this.get(`/portfolios/${portfolioId}/themes`); }
  theme(id: string): Observable<Theme> { return this.get(`/themes/${id}`); }
  createTheme(portfolioId: string, name: string, theme: ThemePayload): Observable<string> { return this.post(`/portfolios/${portfolioId}/themes`, { name, theme }); }
  updateTheme(id: string, name: string, theme: ThemePayload): Observable<void> { return this.put(`/themes/${id}`, { name, theme }); }
  deleteTheme(id: string): Observable<void> { return this.delete(`/themes/${id}`); }
  themeRevisions(id: string): Observable<Snapshot[]> { return this.get(`/themes/${id}/revisions`); }
  restoreThemeRevision(id: string, snapshotId: string): Observable<void> { return this.post(`/themes/${id}/revisions/${snapshotId}/restore`, {}); }
  /** Null takes the portfolio back to the built-in tokens. */
  applyTheme(portfolioId: string, themeId: string | null): Observable<void> { return this.put(`/portfolios/${portfolioId}/theme`, { themeId }); }

  presets(portfolioId: string): Observable<Preset[]> { return this.get(`/portfolios/${portfolioId}/presets`); }
  createPreset(portfolioId: string, body: PresetRequest): Observable<string> { return this.post(`/portfolios/${portfolioId}/presets`, body); }
  updatePreset(id: string, body: PresetRequest): Observable<void> { return this.put(`/presets/${id}`, body); }
  deletePreset(id: string): Observable<void> { return this.delete(`/presets/${id}`); }

  // --- the portfolio's settings ------------------------------------------------------------------------

  site(portfolioId: string): Observable<SiteSettings> { return this.get(`/portfolios/${portfolioId}/site`); }
  updateSite(portfolioId: string, body: SiteSettingsRequest): Observable<void> { return this.put(`/portfolios/${portfolioId}/site`, body); }
  setSections(id: string, sections: Section[]): Observable<void> { return this.put(`/portfolios/${id}/sections`, { sections }); }
  setShowcase(id: string, workItemIds: string[]): Observable<void> { return this.put(`/portfolios/${id}/showcase`, { workItemIds }); }
  setFeedbackPolicy(id: string, body: FeedbackPolicy): Observable<void> { return this.put(`/portfolios/${id}/feedback-policy`, body); }
  setLocale(id: string, locale: string): Observable<void> { return this.put(`/portfolios/${id}/locale`, { locale }); }
  setProfileTranslation(id: string, language: string, body: ProfileTranslationRequest): Observable<void> {
    return this.put(`/portfolios/${id}/translations/${language}`, body);
  }
  deleteProfileTranslation(id: string, language: string): Observable<void> { return this.delete(`/portfolios/${id}/translations/${language}`); }
  /** The profile as the public side says it in a language; null when it cannot be read. */
  publicPortfolio(slug: string, lang: string): Observable<{ headline?: string | null; bio?: string | null; availabilityNote?: string | null; language?: string | null; sections: Section[] } | null> {
    const params = new HttpParams().set('lang', lang);
    return this.http.get<{ headline?: string | null; bio?: string | null; availabilityNote?: string | null; language?: string | null; sections: Section[] }>(
      `${this.base}/public/portfolios/${slug}`, { params }).pipe(catchError(() => of(null)));
  }
  setContact(id: string, body: ContactRequest): Observable<void> { return this.put(`/portfolios/${id}/contact`, body); }
  /** The old slug goes on redirecting: the API writes the redirect itself when this succeeds. */
  changeSlug(id: string, slug: string): Observable<void> { return this.put(`/portfolios/${id}/slug`, { slug }); }
  setSeo(id: string, body: SeoRequest): Observable<void> { return this.put(`/portfolios/${id}/seo`, body); }
  setExperience(id: string, entries: Experience[]): Observable<void> { return this.put(`/portfolios/${id}/experience`, { entries }); }
  setEducation(id: string, entries: Education[]): Observable<void> { return this.put(`/portfolios/${id}/education`, { entries }); }
  setCertificates(id: string, entries: Certificate[]): Observable<void> { return this.put(`/portfolios/${id}/certificates`, { entries }); }
  setLanguages(id: string, entries: LanguageEntry[]): Observable<void> { return this.put(`/portfolios/${id}/languages`, { entries }); }
  setSkills(id: string, entries: Skill[]): Observable<void> { return this.put(`/portfolios/${id}/skills`, { entries }); }

  /** An asset's address, from its storage key. */
  mediaUrl(storageKey: string): string {
    return storageKey.startsWith('/') ? storageKey : `/media/${storageKey}`;
  }

  // --- the verbs -----------------------------------------------------------------------------------

  private get<T>(path: string): Observable<T> { return this.http.get<T>(this.base + path).pipe(catchError(toProblem)); }
  private post<T>(path: string, body: unknown): Observable<T> { return this.http.post<T>(this.base + path, body).pipe(catchError(toProblem)); }
  private put<T>(path: string, body: unknown): Observable<T> { return this.http.put<T>(this.base + path, body).pipe(catchError(toProblem)); }
  private delete<T>(path: string): Observable<T> { return this.http.delete<T>(this.base + path).pipe(catchError(toProblem)); }
}

function toProblem(error: HttpErrorResponse) {
  const body = (error.error ?? {}) as Partial<ApiProblem> & { title?: string };
  const problem: ApiProblem = {
    status: error.status,
    title: body.title ?? error.statusText ?? 'Request failed',
    detail: body.detail ?? null,
    code: body.code ?? (error.status === 0 ? 'network.unavailable' : error.status === 401 ? 'auth.required' : `http.${error.status}`),
    traceId: body.traceId
  };
  return throwError(() => problem);
}
