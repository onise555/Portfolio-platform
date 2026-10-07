import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { allWork } from '../audience/audience-format';
import { unsavedGuard } from '../shared/unsaved';
import { FEEDBACK_LIMITS, FeedbackApi } from './feedback-api';

/**
 * A testimonial the owner already has - from a client email, a review on another platform -
 * carried over by hand. It is published on arrival and marked Imported, and its consent is
 * recorded as the owner's statement that the author agreed where the words were first
 * published, said in so many words on the record. The form takes exactly what the import
 * request takes: who, in what role, about which piece, the rating, the words and the date
 * they were written; the limits are the domain's (a name of 80, a role of 120, a body of
 * 10 to 2000 characters, a rating of 1 to 5).
 */
@Component({
  selector: 'folio-admin-feedback-import',
  imports: [ReactiveFormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Import a testimonial</h1>
          <p class="screen__lead">Words someone already wrote about your work elsewhere. They go on the site at once, marked as imported.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/feedback">All feedback</a>
      </header>

      <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <div class="row row--2">
          <label class="field"><span class="field__label">Author <em>empty reads as Anonymous</em></span>
            <input class="input" formControlName="authorName" [attr.maxlength]="limits.authorName" /></label>
          <label class="field"><span class="field__label">Role or context <em>"CTO, Acme"</em></span>
            <input class="input" formControlName="authorContext" [attr.maxlength]="limits.authorContext" /></label>
        </div>
        <label class="field"><span class="field__label">What they wrote <em>{{ limits.bodyMin }} to {{ limits.bodyMax }} characters</em></span>
          <textarea class="input input--area" rows="7" formControlName="body" [attr.maxlength]="limits.bodyMax" required></textarea>
          <span class="field__help">{{ form.controls.body.value.trim().length }} / {{ limits.bodyMax }}</span></label>
        <div class="row row--3">
          <label class="field"><span class="field__label">About <em>a piece, or the portfolio as a whole</em></span>
            <select class="input" formControlName="workItemId">
              <option value="">The portfolio</option>
              @for (w of work(); track w.id) { <option [value]="w.id">{{ w.title }}{{ w.state === 'Published' ? '' : ' (not on the site yet)' }}</option> }
            </select></label>
          <label class="field"><span class="field__label">Rating</span>
            <select class="input" formControlName="rating">
              <option value="">None</option>
              @for (n of [5, 4, 3, 2, 1]; track n) { <option [value]="'' + n">{{ n }} of 5</option> }
            </select></label>
          <label class="field"><span class="field__label">Written on <em>empty is today</em></span>
            <input class="input" type="date" formControlName="originalDate" /></label>
        </div>
        <p class="field__help">Importing records consent as given where this was first published. Only import words the author agreed to have quoted.</p>
        <div class="actions">
          <button class="button" type="submit" [disabled]="form.invalid || busy()">Import and publish</button>
          @if (note(); as n) { <span class="note note--bad" role="status">{{ n }}</span> }
        </div>
      </form>
    </div>
  `
})
export class FeedbackImport {
  private readonly api = inject(FeedbackApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly limits = FEEDBACK_LIMITS;
  readonly form = this.fb.group({
    authorName: ['', Validators.maxLength(FEEDBACK_LIMITS.authorName)],
    authorContext: ['', Validators.maxLength(FEEDBACK_LIMITS.authorContext)],
    body: ['', [Validators.required, (c: AbstractControl<string>) => {
      const n = (c.value ?? '').trim().length;
      return n < FEEDBACK_LIMITS.bodyMin || n > FEEDBACK_LIMITS.bodyMax ? { length: true } : null;
    }]],
    workItemId: [''],
    rating: [''],
    originalDate: ['']
  });
  readonly work = signal<WorkItemSummary[]>([]);
  readonly busy = signal(false);
  readonly note = signal<string | null>(null);

  private readonly guard = unsavedGuard(() => this.form.dirty && !this.busy(), 'this testimonial');
  askLeave() { return this.guard.ask(); }

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.loadWork(p.id);
    });
  }

  private async loadWork(id: string): Promise<void> {
    try {
      // Every piece, drafts included: a testimonial may be about one not yet on the site.
      this.work.set(await allWork(this.admin, id));
    } catch (e) {
      this.fail(e);
    }
  }

  async save(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id || this.form.invalid) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.note.set(null);
    try {
      const created = await firstValueFrom(this.api.importTestimonial(id, {
        workItemId: v.workItemId || null,
        authorName: v.authorName.trim() || null,
        authorContext: v.authorContext.trim() || null,
        rating: v.rating ? Number(v.rating) : null,
        body: v.body.trim(),
        originalDate: v.originalDate ? new Date(`${v.originalDate}T12:00:00Z`).toISOString() : null
      }));
      this.form.markAsPristine();
      await this.router.navigate(['/admin/feedback', created]);
    } catch (e) {
      this.fail(e);
    } finally {
      this.busy.set(false);
    }
  }

  private fail(e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.note.set(p.detail || p.title || 'That did not go through.');
  }
}
