import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map } from 'rxjs';
import { API_ORIGIN } from '../../core/api/api-origin';
import type { components } from '../../core/api/schema';
import { toProblem } from '../admin-api';

type Schemas = components['schemas'];
export type Experience = Schemas['ExperienceDto'];
export type SkillSuggestion = Schemas['SkillSuggestionDto'];
export type Education = Schemas['EducationDto'];
export type Certificate = Schemas['CertificateDto'];
export type Language = Schemas['LanguageDto'];
export type Skill = Schemas['SkillDto'];
export type Award = Schemas['AwardDto'];
export type Technology = Schemas['TechnologyDto'];
export type WorkItemFull = Schemas['WorkItemDto'];
type PortfolioAdmin = Schemas['PortfolioAdminDto'];

/**
 * The owner's history: the lists the CV and the About page read - jobs, schooling,
 * certificates, languages, the curated skills - and the awards each piece of work carries.
 *
 * Every write here replaces a whole list, because that is how the API keeps them: order is
 * array position, and a removed row is simply a row not sent. There is no read route of their
 * own for the portfolio lists - the current values come from the portfolio itself
 * (`AdminApi.portfolio(id).content`) - so this client is the writes plus the two reads the
 * portfolio does not carry: the technology vocabulary and a work item's awards.
 */
@Injectable({ providedIn: 'root' })
export class HistoryApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ORIGIN).replace(/\/$/, '');
  private readonly base = `${this.origin}/api/v1`;

  replaceExperience(portfolioId: string, entries: Experience[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/experience`, { entries }).pipe(catchError(toProblem));
  }

  replaceEducation(portfolioId: string, entries: Education[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/education`, { entries }).pipe(catchError(toProblem));
  }

  replaceCertificates(portfolioId: string, entries: Certificate[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/certificates`, { entries }).pipe(catchError(toProblem));
  }

  replaceLanguages(portfolioId: string, entries: Language[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/languages`, { entries }).pipe(catchError(toProblem));
  }

  /** Curated emphasis: a technology at most once, Advanced and Expert only with evidence. */
  replaceSkills(portfolioId: string, entries: Skill[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/skills`, { entries }).pipe(catchError(toProblem));
  }

  /** The vocabulary a skill is chosen from; each carries the icon key `folio-brand` draws. */
  /**
   * A skill written from the portfolio: the pieces whose code names the technology (evidence),
   * their practices, a tier and a level they carry, and the jobs that list it.
   */
  skillSuggestion(portfolioId: string, technologyId: string): Observable<SkillSuggestion> {
    return this.http.get<SkillSuggestion>(`${this.base}/portfolios/${portfolioId}/skills/suggestion`, { params: { technologyId } })
      .pipe(catchError(toProblem));
  }

  technologies(): Observable<Technology[]> {
    return this.http.get<Technology[]>(`${this.base}/technologies`).pipe(catchError(toProblem));
  }

  /** A new technology in the shared vocabulary; the server makes its slug. Answers its id. */
  createTechnology(name: string, category: string): Observable<string> {
    return this.http.post<string>(`${this.base}/technologies`, { name, category }).pipe(catchError(toProblem));
  }

  /** The whole piece - the summary list does not carry its awards. */
  workItem(workItemId: string): Observable<WorkItemFull> {
    return this.http.get<WorkItemFull>(`${this.base}/work/${workItemId}`).pipe(catchError(toProblem));
  }

  /** Stored newest first whatever order they are sent in. */
  replaceAwards(workItemId: string, awards: Award[]): Observable<void> {
    return this.http.put<void>(`${this.base}/work/${workItemId}/awards`, { awards }).pipe(catchError(toProblem));
  }

  /** The owner's own awards - the ones that name no piece - as the admin read carries them. */
  portfolioAwards(portfolioId: string): Observable<Award[]> {
    return this.http.get<PortfolioAdmin>(`${this.base}/portfolios/${portfolioId}`).pipe(map(p => p.awards ?? []), catchError(toProblem));
  }

  replacePortfolioAwards(portfolioId: string, awards: Award[]): Observable<void> {
    return this.http.put<void>(`${this.base}/portfolios/${portfolioId}/awards`, { awards }).pipe(catchError(toProblem));
  }
}
