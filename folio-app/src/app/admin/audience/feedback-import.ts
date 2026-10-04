import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AudienceApi } from './audience-api';
import { WorkNames } from './work-names';

/**
 * A testimonial given somewhere else - a LinkedIn note, an email - brought in by the owner.
 * It is published as it comes, with consent recorded as the owner's: the API writes that
 * sentence itself. The original date keeps it in its place in the list.
 */
@Component({
  selector: 'folio-admin-feedback-import',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/feedback">Back to the queue</a></p>
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Import a testimonial</h1>
          <p class="screen__lead">Something said about the work elsewhere. It goes on the site as it is, dated when it was said.</p>
        </div>
      </header>
      <form class="panel" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="row row--2">
          <label class="field">
            <span class="field__label">Author <em>blank for anonymous</em></span>
            <input class="input" formControlName="authorName" />
          </label>
          <label class="field">
            <span class="field__label">Context <em>role, company</em></span>
            <input class="input" formControlName="authorContext" />
          </label>
        </div>
        <label class="field">
          <span class="field__label">What they said</span>
          <textarea class="input input--area" formControlName="body" rows="5" required></textarea>
        </label>
        <div class="row row--3">
          <label class="field">
            <span class="field__label">About <em>optional</em></span>
            <select class="input" formControlName="workItemId">
              <option value="">The site as a whole</option>
              @for (w of names.items(); track w.id) { <option [value]="w.id">{{ w.title }}</option> }
            </select>
          </label>
          <label class="field">
            <span class="field__label">Rating <em>1 to 5, optional</em></span>
            <input class="input" type="number" min="1" max="5" formControlName="rating" />
          </label>
          <label class="field">
            <span class="field__label">Said on <em>optional</em></span>
            <input class="input" type="date" formControlName="originalDate" />
          </label>
        </div>
        <div class="actions">
          <button class="button" type="submit" [disabled]="form.invalid || busy()">{{ busy() ? 'Importing…' : 'Import' }}</button>
          @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
        </div>
      </form>
    </div>
  `,
  styles: `
    .button { min-block-size: 44px; }
    .button:focus-visible, .input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class FeedbackImport {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  readonly names = inject(WorkNames);

  readonly form = this.fb.group({
    authorName: [''],
    authorContext: [''],
    body: ['', Validators.required],
    workItemId: [''],
    rating: [null as number | null],
    originalDate: ['']
  });
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  async submit(): Promise<void> {
    const id = this.session.portfolio()?.id; if (!id) return;
    const v = this.form.getRawValue();
    this.busy.set(true); this.note.set(null);
    try {
      const created = await firstValueFrom(this.api.importTestimonial(id, {
        authorName: v.authorName.trim() || null,
        authorContext: v.authorContext.trim() || null,
        body: v.body.trim(),
        workItemId: v.workItemId || null,
        rating: v.rating == null || v.rating === ('' as unknown) ? null : Number(v.rating),
        originalDate: v.originalDate ? new Date(v.originalDate).toISOString() : null
      }));
      await this.router.navigate(['/admin/feedback', created]);
    } catch (e) {
      const p = e as ApiProblem;
      this.note.set({ text: p.detail || p.title, bad: true });
    } finally { this.busy.set(false); }
  }
}
