import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Icon } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, PublicPortfolio } from '../../core/api/models';

type Sent = 'idle' | 'sending' | 'sent' | 'failed';

/**
 * The two forms on the Contact page - FRONTEND-DESIGN §13, §15.
 *
 * "Write to me" posts a note (`SubmitFeedbackRequest`, kind Note) and "Send me the CV" posts a
 * request (`CvRequestRequest`); each is one column, every field 44px, and the reply is the
 * server's: success in a sentence, failure by the stable code with the detail the API wrote,
 * never a status number. Nothing is validated twice - the browser checks what a form can
 * (required, email) and the domain checks the rest.
 */
@Component({
  selector: 'folio-contact-forms',
  imports: [ReactiveFormsModule, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="forms">
      @if (policy().acceptsFeedback) {
      <form class="form" [formGroup]="note" (ngSubmit)="sendNote()" novalidate>
        <h2 class="form__title">Write to me</h2>
        <p class="form__lead">A project, a role, a question about a piece of work. I read everything.</p>

        <label class="field">
          <span class="field__label">Your name @if (policy().allowsAnonymous) { <em>optional</em> }</span>
          <input class="field__input" type="text" formControlName="authorName" autocomplete="name" [required]="!policy().allowsAnonymous" />
        </label>
        <label class="field">
          <span class="field__label">Email <em>so I can answer</em></span>
          <input class="field__input" type="email" formControlName="authorEmail" autocomplete="email" required />
        </label>
        <label class="field">
          <span class="field__label">Message</span>
          <textarea class="field__input field__input--area" formControlName="body" rows="5" required></textarea>
        </label>
        @if (policy().requiresRating) {
          <div class="field" role="radiogroup" aria-label="How was it, one to five">
            <span class="field__label">How was it</span>
            <div class="rating">
              @for (n of [1, 2, 3, 4, 5]; track n) {
                <label class="rating__mark" [class.rating__mark--on]="(note.controls.rating.value ?? 0) >= n">
                  <input type="radio" formControlName="rating" [value]="n" />
                  <span>{{ n }}</span>
                </label>
              }
            </div>
          </div>
        }
        <label class="check">
          <input type="checkbox" formControlName="consentsToPublication" />
          <span>You may quote this on the site, with my name.</span>
        </label>

        @if (noteState() === 'sent') {
          <p class="form__result form__result--ok" role="status"><folio-icon name="mail" />{{ policy().requiresApproval ? 'Sent. I read everything; what I may quote appears once I have.' : 'Sent. I answer within a day, usually sooner.' }}</p>
        } @else if (noteState() === 'failed') {
          <p class="form__result form__result--bad" role="alert">{{ noteProblem()?.detail || noteProblem()?.title || 'It did not go through. Try once more.' }}</p>
        }

        <button class="form__submit" type="submit" [disabled]="note.invalid || noteState() === 'sending'">
          {{ noteState() === 'sending' ? 'Sending…' : 'Send the note' }} <folio-icon name="arrow" />
        </button>
      </form>
      } @else {
        <div class="form">
          <h2 class="form__title">Write to me</h2>
          <p class="form__lead">Notes are closed for now - email reaches me the same.</p>
        </div>
      }

      <form class="form" [formGroup]="cv" (ngSubmit)="sendCv()" novalidate>
        <h2 class="form__title">Send me the CV</h2>
        <p class="form__lead">The history on the About page, formatted to print, in your inbox.</p>

        <label class="field">
          <span class="field__label">Your name</span>
          <input class="field__input" type="text" formControlName="name" autocomplete="name" />
        </label>
        <label class="field">
          <span class="field__label">Email</span>
          <input class="field__input" type="email" formControlName="email" autocomplete="email" required />
        </label>
        <label class="field">
          <span class="field__label">What is it for? <em>optional</em></span>
          <input class="field__input" type="text" formControlName="context" placeholder="A backend role in Berlin, a Unity contract…" />
        </label>

        @if (cvState() === 'sent') {
          <p class="form__result form__result--ok" role="status"><folio-icon name="download" />On its way. Check the inbox in a few minutes.</p>
        } @else if (cvState() === 'failed') {
          <p class="form__result form__result--bad" role="alert">{{ cvProblem()?.detail || cvProblem()?.title || 'It did not go through. Try once more.' }}</p>
        }

        <button class="form__submit" type="submit" [disabled]="cv.invalid || cvState() === 'sending'">
          {{ cvState() === 'sending' ? 'Sending…' : 'Request the CV' }} <folio-icon name="arrow" />
        </button>
      </form>
    </div>
  `,
  styles: `
    :host { display: block; }
    .forms { display: grid; gap: var(--folio-space-6); }
    @media (min-width: 900px) { .forms { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: var(--folio-space-6) var(--folio-space-7); } }

    .form {
      display: grid;
      gap: var(--folio-space-3);
      align-content: start;
      padding-block-start: var(--folio-space-4);
      border-block-start: 1px solid var(--folio-border);
    }
    .form__title { font-size: var(--folio-step-2); }
    .form__lead { margin: 0 0 var(--folio-space-2); color: var(--folio-text-muted); }

    .field { display: grid; gap: var(--folio-space-1); }
    .field__label { font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-text); }
    .field__label em { font-style: normal; font-weight: 400; color: var(--folio-text-muted); margin-inline-start: 0.35em; }
    .field__input {
      font: inherit;
      color: var(--folio-text);
      background: var(--folio-surface);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      padding: var(--folio-space-2) var(--folio-space-3);
      min-block-size: 44px;
      inline-size: 100%;
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .field__input::placeholder { color: var(--folio-text-muted); opacity: 0.7; }
    .field__input:hover { border-color: var(--folio-text-muted); }
    .field__input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-color: var(--folio-accent); }
    .field__input--area { resize: vertical; min-block-size: 8rem; line-height: 1.5; }

    /* The rating, when the policy asks for one: five marks, the reached ones in ink. */
    .rating { display: flex; gap: var(--folio-space-1); }
    .rating__mark { display: grid; place-items: center; inline-size: 44px; block-size: 44px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); cursor: pointer; color: var(--folio-text-muted); font-weight: 500; }
    .rating__mark input { position: absolute; opacity: 0; inline-size: 0; block-size: 0; }
    .rating__mark--on { background: var(--folio-text); color: var(--folio-bg); border-color: var(--folio-text); }
    .rating__mark:has(:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .check { display: flex; gap: var(--folio-space-2); align-items: start; color: var(--folio-text-muted); font-size: var(--folio-step--1); min-block-size: 44px; }
    .check input { inline-size: 18px; block-size: 18px; margin-block-start: 0.15em; accent-color: var(--folio-accent); }

    .form__submit {
      display: inline-flex; align-items: center; gap: 0.5em;
      justify-self: start;
      padding: var(--folio-space-2) var(--folio-space-4);
      min-block-size: 44px;
      border: 1px solid var(--folio-text);
      border-radius: var(--folio-radius-2);
      background: var(--folio-text);
      color: var(--folio-bg);
      font-size: var(--folio-step-0);
      cursor: pointer;
      transition: background var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease);
    }
    .form__submit:hover:not(:disabled) { background: var(--folio-accent); border-color: var(--folio-accent); }
    .form__submit:disabled { opacity: 0.5; cursor: not-allowed; }

    .form__result { display: inline-flex; align-items: center; gap: 0.5em; margin: 0; }
    .form__result--ok { color: var(--folio-text); }
    .form__result--ok folio-icon { color: var(--folio-text-muted); }
    .form__result--bad { color: var(--folio-accent); }
    .form__submit folio-icon { display: none; }
  `
})
export class ContactForms {
  private readonly api = inject(PortfolioApi);
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly portfolio = input.required<PublicPortfolio>();

  readonly note = this.fb.group({
    authorName: [''],
    authorEmail: ['', [Validators.required, Validators.email]],
    body: ['', [Validators.required, Validators.minLength(10)]],
    rating: [null as number | null],
    consentsToPublication: [false]
  });

  /**
   * What the owner's policy asks of the form. The API refuses what the policy forbids, so this
   * is not a second check - it is the form knowing in advance what will be refused: no form at
   * all when feedback is off, a name required when anonymity is not allowed, a rating asked for
   * when one is required, and the right sentence after sending when approval comes first.
   */
  readonly policy = computed(() => this.portfolio().feedbackPolicy ?? {
    acceptsFeedback: true, requiresApproval: true, allowsAnonymous: true, requiresRating: false
  });

  constructor() {
    effect(() => {
      const p = this.policy();
      const name = this.note.controls.authorName;
      const rating = this.note.controls.rating;
      name.setValidators(p.allowsAnonymous ? [] : [Validators.required]);
      rating.setValidators(p.requiresRating ? [Validators.required] : []);
      name.updateValueAndValidity({ emitEvent: false });
      rating.updateValueAndValidity({ emitEvent: false });
    });
  }

  readonly cv = this.fb.group({
    name: [''],
    email: ['', [Validators.required, Validators.email]],
    context: ['']
  });

  readonly noteState = signal<Sent>('idle');
  readonly noteProblem = signal<ApiProblem | null>(null);
  readonly cvState = signal<Sent>('idle');
  readonly cvProblem = signal<ApiProblem | null>(null);

  sendNote(): void {
    if (this.note.invalid) return;
    const v = this.note.getRawValue();
    this.noteState.set('sending');
    this.api.submitFeedback(this.portfolio().id, {
      kind: v.consentsToPublication ? 'Testimonial' : 'Note',
      authorName: v.authorName || null,
      authorEmail: v.authorEmail,
      body: v.body,
      rating: v.rating ?? null,
      consentsToPublication: v.consentsToPublication
    }).subscribe({
      next: () => { this.noteState.set('sent'); this.note.reset(); },
      error: (p: ApiProblem) => { this.noteProblem.set(p); this.noteState.set('failed'); }
    });
  }

  sendCv(): void {
    if (this.cv.invalid) return;
    const v = this.cv.getRawValue();
    this.cvState.set('sending');
    this.api.requestCv(this.portfolio().slug, {
      email: v.email,
      name: v.name || null,
      context: v.context || null
    }).subscribe({
      next: () => { this.cvState.set('sent'); this.cv.reset(); },
      error: (p: ApiProblem) => { this.cvProblem.set(p); this.cvState.set('failed'); }
    });
  }
}
