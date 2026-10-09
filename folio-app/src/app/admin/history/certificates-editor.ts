import { ChangeDetectionStrategy, Component } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { PortfolioAdmin } from '../admin-api';
import { MediaPicker } from '../shared/media-picker';
import type { Certificate } from './history-api';
import { DisciplineChecks, HISTORY_STYLES, LoadState, RowTools, SaveBar } from './history-parts';
import { RowErrors, date, longest, nullable, only, required, webUrl } from './list-editor';
import { PortfolioListEditor } from './portfolio-list';

import { SectionTabs } from '../shared/section-tabs';
interface CertificateRow {
  key: number;
  title: string;
  issuer: string;
  issuedOn: string;
  credentialUrl: string;
  /** The issuer's number for it: "AZ-204". */
  credentialId: string;
  imageId: string | null;
  disciplineIds: string[];
}

/**
 * Certificates: a course or an exam finished, who issued it, when, and where a reader can check
 * it. The link to the credential is the part that turns a line into a claim someone can verify,
 * so it sits beside the title; the image is the certificate itself, or the issuer's badge,
 * picked from the media library. Awards are not filed here - a jury's decision belongs to the
 * work it was given for, on the Awards screen.
 */
@Component({
  selector: 'folio-admin-certificates',
  imports: [SectionTabs, RowTools, DisciplineChecks, LoadState, SaveBar, MediaPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  styles: HISTORY_STYLES,
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Certificates</h1>
          <p class="screen__lead">Courses and exams finished, in the order the page shows them. A credential link lets a reader check it.</p>
        </div>
      </header>
      <folio-admin-tabs />
      <folio-load-state [editor]="this" />

      @if (phase() === 'ready') {
        <ol class="entries">
          @for (r of rows(); track r.key; let i = $index) {
            <li class="entry" [class.entry--open]="isOpen(r.key)" [attr.data-entry]="r.key">
              <div class="entry__head">
                <button type="button" class="entry__name" (click)="toggle(r.key)" [attr.aria-expanded]="isOpen(r.key)"><span class="entry__n">{{ i + 1 }}</span><span class="entry__words"><b>{{ r.title || 'New certificate' }}{{ r.issuer ? ' · ' + r.issuer : '' }}</b>@if (meta(r); as m) { <small>{{ m }}</small> }</span>@if (flagged(i)) { <span class="entry__flag">Needs a look</span> }</button>
                <folio-row-tools [editor]="this" [index]="i" [key]="r.key" />
              </div>
              @if (isOpen(r.key)) {
              <div class="entry__body entry__body--split">
                <div class="entry__main">
                  <div class="row row--2">
                    <label class="field"><span class="field__label">Title</span>
                      <input class="input" [value]="r.title" (input)="patch(i, { title: val($event) })" maxlength="120" required />
                      @if (err(i, 'title'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">Issuer</span>
                      <input class="input" [value]="r.issuer" (input)="patch(i, { issuer: val($event) })" maxlength="120" required />
                      @if (err(i, 'issuer'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                  <div class="row row--3">
                    <label class="field"><span class="field__label">Credential link <em>optional</em></span>
                      <input class="input" type="url" inputmode="url" [value]="r.credentialUrl" (input)="patch(i, { credentialUrl: val($event) })" placeholder="https://" />
                      @if (err(i, 'credentialUrl'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">Credential id <em>optional - the issuer's number, e.g. AZ-204</em></span>
                      <input class="input" [value]="r.credentialId" (input)="patch(i, { credentialId: val($event) })" maxlength="80" />
                      @if (err(i, 'credentialId'); as e) { <p class="field-error">{{ e }}</p> }</label>
                    <label class="field"><span class="field__label">Issued on</span>
                      <input class="input" type="date" [value]="r.issuedOn" (input)="patch(i, { issuedOn: val($event) })" required />
                      @if (err(i, 'issuedOn'); as e) { <p class="field-error">{{ e }}</p> }</label>
                  </div>
                </div>
                <div class="entry__side">
                  <div class="field"><span class="field__label">Image <em>the certificate or its badge</em></span>
                    <folio-media-picker [value]="r.imageId" [label]="'Image for ' + (r.title || 'this certificate')" (picked)="patch(i, { imageId: $event?.id ?? null })" /></div>
                  <folio-discipline-checks [disciplines]="disciplines()" [value]="r.disciplineIds" (changed)="patch(i, { disciplineIds: $event })" />
                </div>
              </div>
              }
            </li>
          } @empty {
            <li class="empty">No certificates yet.</li>
          }
        </ol>
        <folio-save-bar [editor]="this" label="the certificates" />
      }
    </div>
  `
})
export class CertificatesEditor extends PortfolioListEditor<Certificate, CertificateRow> {
  readonly max = 30;
  readonly noun = 'certificate';
  readonly plural = 'certificates';

  override meta(r: CertificateRow): string {
    return [r.issuedOn ? `Issued ${r.issuedOn.slice(0, 7)}` : '', r.credentialUrl ? 'credential linked' : ''].filter(Boolean).join(' · ');
  }

  protected pick(c: PortfolioAdmin['content']): Certificate[] { return c.certificates; }

  protected persist(portfolioId: string, entries: Certificate[]): Promise<void> {
    return firstValueFrom(this.history.replaceCertificates(portfolioId, entries));
  }

  protected toRow(d: Certificate): Omit<CertificateRow, 'key'> {
    return {
      title: d.title, issuer: d.issuer, issuedOn: d.issuedOn, credentialUrl: d.credentialUrl ?? '', credentialId: d.credentialId ?? '',
      imageId: d.imageId ?? null, disciplineIds: [...(d.disciplineIds ?? [])]
    };
  }

  protected toDto(r: CertificateRow): Certificate {
    return {
      title: r.title.trim(), issuer: r.issuer.trim(), issuedOn: r.issuedOn, credentialUrl: nullable(r.credentialUrl), credentialId: nullable(r.credentialId),
      imageId: r.imageId, disciplineIds: r.disciplineIds
    };
  }

  protected blank(): Omit<CertificateRow, 'key'> {
    return { title: '', issuer: '', issuedOn: '', credentialUrl: '', credentialId: '', imageId: null, disciplineIds: [] };
  }

  protected check(r: CertificateRow): RowErrors {
    return only({
      title: required(r.title, 120, 'Title'),
      issuer: required(r.issuer, 120, 'Issuer'),
      issuedOn: date(r.issuedOn, 'The date issued'),
      credentialUrl: webUrl(r.credentialUrl),
      credentialId: longest(r.credentialId, 80, 'The credential id')
    });
  }
}
