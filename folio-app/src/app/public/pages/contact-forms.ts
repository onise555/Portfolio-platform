import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioApi, problemText } from '../../core/api/portfolio-api';
import { ApiProblem, PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { VisitBeacon } from '../../core/site/visits';
import { Turnstile } from '../shell/turnstile';

type Sent = 'idle' | 'sending' | 'sent' | 'failed';

/** What the first form is being used for: a note to the owner, or a reference others may read. */
export type NoteMode = 'note' | 'reference';

/**
 * The two forms on the Contact page - FRONTEND-DESIGN §13, §15.
 *
 * "Write to me" has two modes, chosen in words before anything is typed. A note - the default -
 * goes to the owner alone: it is sent as a `PrivateNote` whatever else is ticked, and the "you may
 * quote this" box only records that the writer agreed, for the owner to act on; ticking it never
 * publishes anything by itself. A reference is the visitor explicitly writing something for the
 * site's References: it is sent as a `Testimonial`, it is the only mode that asks for a rating, and
 * it says plainly that it may appear on the site. Opened from a case study's "Say something about
 * this piece", the form is a reference about that piece (`workItemId`) and says which.
 *
 * Every field is 44px and says what is wrong with it under itself once the reader has been there
 * or tried to send - the button is never silently dead. Email is optional where the owner's policy
 * allows an anonymous note. "Your role, company" travels as `authorContext`, which is how a
 * reference is attributed. "Send me the CV" posts a request (`CvRequestRequest`) whose email
 * carries a private link; where the site cannot send mail it is not drawn at all, and the CV page
 * is offered instead.
 *
 * The visit beacon hears that a form was begun, and - when the reader leaves the page with one
 * begun and not sent - that it was abandoned: SPEC 4.1's two form events, by the form's name and
 * nothing that was typed into it. Both forms carry the three things the API's form guard reads
 * (SPEC 7.3): a `website` field a person never sees and a script always fills, the moment the form
 * opened, and - when the owner switched the human check on - the token from Cloudflare's widget,
 * with a sentence when that widget could not load.
 */
@Component({
  selector: 'folio-contact-forms',
  imports: [ReactiveFormsModule, Icon, Turnstile, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="forms">
      @if (policy().acceptsFeedback) {
      <form #noteForm class="form" [formGroup]="note" (ngSubmit)="sendNote()" (focusin)="started('note')" novalidate>
        <h2 class="form__title">Write to me</h2>

        <fieldset class="modes">
          <legend class="field__label">What are you writing?</legend>
          <label class="mode" [class.mode--on]="mode() === 'note'">
            <input type="radio" name="mode" value="note" [checked]="mode() === 'note'" (change)="setMode('note')" />
            <span><b>A note to me</b><small>A project, a role, a question. Only I read it.</small></span>
          </label>
          <label class="mode" [class.mode--on]="mode() === 'reference'">
            <input type="radio" name="mode" value="reference" [checked]="mode() === 'reference'" (change)="setMode('reference')" />
            <span><b>A reference</b><small>About working with me, for the References on this site.</small></span>
          </label>
        </fieldset>

        @if (piece(); as w) {
          <p class="form__about">
            About <b>{{ w.title }}</b>
            <button type="button" class="form__unlink" (click)="aboutCleared.set(true)">Not about this piece</button>
          </p>
        }

        <label class="field">
          <span class="field__label">Your name @if (policy().allowsAnonymous) { <em>optional</em> }</span>
          <input class="field__input" type="text" formControlName="authorName" autocomplete="name" [attr.maxlength]="80"
                 [attr.aria-invalid]="bad(note.controls.authorName)" [attr.aria-describedby]="bad(note.controls.authorName) ? 'note-name-error' : null" />
          @if (bad(note.controls.authorName)) { <span class="field__error" id="note-name-error">Your name, please - this site does not take anonymous notes.</span> }
        </label>
        <label class="field">
          <span class="field__label">Your role, company <em>optional</em></span>
          <input class="field__input" type="text" formControlName="authorContext" autocomplete="organization-title" [attr.maxlength]="120"
                 placeholder="Producer, Harbour Films" />
        </label>
        <label class="field">
          <span class="field__label">Email @if (emailOptional()) { <em>optional, so I can answer</em> } @else { <em>so I can answer</em> }</span>
          <input class="field__input" type="email" formControlName="authorEmail" autocomplete="email" [attr.maxlength]="254"
                 [attr.aria-invalid]="bad(note.controls.authorEmail)" [attr.aria-describedby]="bad(note.controls.authorEmail) ? 'note-email-error' : null" />
          @if (bad(note.controls.authorEmail)) {
            <span class="field__error" id="note-email-error">{{ note.controls.authorEmail.hasError('required') ? 'An email address, please - this site does not take anonymous notes.' : 'That does not look like an email address.' }}</span>
          }
        </label>
        <label class="field">
          <span class="field__label">{{ mode() === 'reference' ? 'Your reference' : 'Message' }}</span>
          <textarea class="field__input field__input--area" formControlName="body" rows="5" [attr.maxlength]="2000"
                    [attr.aria-invalid]="bad(note.controls.body)" [attr.aria-describedby]="bad(note.controls.body) ? 'note-body-error' : null"></textarea>
          @if (bad(note.controls.body)) {
            <span class="field__error" id="note-body-error">{{ note.controls.body.hasError('required') ? 'Write a few words first.' : 'A little more, please - ten characters at least.' }}</span>
          }
        </label>

        @if (mode() === 'reference') {
          <div class="field" role="radiogroup" aria-labelledby="note-rating-label" [attr.aria-describedby]="bad(note.controls.rating) ? 'note-rating-error' : null">
            <span class="field__label" id="note-rating-label">How was it, one to five @if (!policy().requiresRating) { <em>optional</em> }</span>
            <div class="rating">
              @for (n of [1, 2, 3, 4, 5]; track n) {
                <label class="rating__mark" [class.rating__mark--on]="(note.controls.rating.value ?? 0) >= n">
                  <input type="radio" formControlName="rating" [value]="n" [attr.aria-label]="n + ' out of 5'" />
                  <span aria-hidden="true">{{ n }}</span>
                </label>
              }
            </div>
            @if (bad(note.controls.rating)) { <span class="field__error" id="note-rating-error">Choose one to five.</span> }
          </div>
          <label class="check">
            <input type="checkbox" formControlName="consentsToPublication" />
            <span>{{ consentLabel() }}</span>
          </label>
          @if (bad(note.controls.consentsToPublication)) { <span class="field__error">A reference is shown on the site, so it needs your yes. For a private word, choose "A note to me".</span> }
        } @else {
          <label class="check">
            <input type="checkbox" formControlName="consentsToPublication" />
            <span>{{ consentLabel() }} I will ask before I do.</span>
          </label>
        }

        <div class="form__trap" aria-hidden="true">
          <label>Website <input type="text" formControlName="website" tabindex="-1" autocomplete="off" /></label>
        </div>
        @if (siteKey(); as key) { <folio-turnstile #noteCheck [siteKey]="key" (token)="noteToken.set($event)" (failed)="checkFailed.set(true)" /> }
        @if (checkFailed()) {
          <p class="field__error" role="alert">The human check did not load - something on this network or in the browser blocked it. Reload the page, or write to the email above.</p>
        } @else if (noteNeedsCheck()) {
          <p class="field__error" role="alert">One moment - the human check above has not finished yet.</p>
        }

        @if (noteState() === 'sent') {
          <p class="form__result form__result--ok" role="status"><folio-icon name="mail" />{{ noteSent() }}</p>
        } @else if (noteState() === 'failed') {
          <p class="form__result form__result--bad" role="alert">{{ noteProblemText() }}</p>
        }

        <button class="folio-button folio-button--primary form__submit" type="submit" [disabled]="noteState() === 'sending'">
          {{ noteState() === 'sending' ? 'Sending…' : mode() === 'reference' ? 'Send the reference' : 'Send the note' }}
        </button>
      </form>
      } @else {
        <div class="form">
          <h2 class="form__title">Write to me</h2>
          <p class="form__lead">Notes are closed for now.@if (hasEmail()) { Email reaches me the same.}</p>
        </div>
      }

      @if (site.cvByEmail()) {
      <form #cvForm class="form" [formGroup]="cv" (ngSubmit)="sendCv()" (focusin)="started('cv')" novalidate>
        <h2 class="form__title">Send me the CV</h2>
        <p class="form__lead">A private link to my CV and work, sent to your inbox. Or <a routerLink="/cv" [queryParams]="site.carried()">open the CV now</a> and print it.</p>

        <label class="field">
          <span class="field__label">Your name <em>optional</em></span>
          <input class="field__input" type="text" formControlName="name" autocomplete="name" [attr.maxlength]="80" />
        </label>
        <label class="field">
          <span class="field__label">Email</span>
          <input class="field__input" type="email" formControlName="email" autocomplete="email" [attr.maxlength]="254"
                 [attr.aria-invalid]="bad(cv.controls.email)" [attr.aria-describedby]="bad(cv.controls.email) ? 'cv-email-error' : null" />
          @if (bad(cv.controls.email)) {
            <span class="field__error" id="cv-email-error">{{ cv.controls.email.hasError('required') ? 'The address to send it to, please.' : 'That does not look like an email address.' }}</span>
          }
        </label>
        <label class="field">
          <span class="field__label">What is it for? <em>optional</em></span>
          <input class="field__input" type="text" formControlName="context" [attr.maxlength]="500" placeholder="A backend role in Berlin, a Unity contract…" />
        </label>
        <div class="form__trap" aria-hidden="true">
          <label>Website <input type="text" formControlName="website" tabindex="-1" autocomplete="off" /></label>
        </div>
        @if (siteKey(); as key) { <folio-turnstile #cvCheck [siteKey]="key" (token)="cvToken.set($event)" (failed)="checkFailed.set(true)" /> }
        @if (checkFailed()) {
          <p class="field__error" role="alert">The human check did not load. Reload the page, or <a routerLink="/cv" [queryParams]="site.carried()">open the CV</a> instead.</p>
        } @else if (cvNeedsCheck()) {
          <p class="field__error" role="alert">One moment - the human check above has not finished yet.</p>
        }

        @if (cvState() === 'sent') {
          <p class="form__result form__result--ok" role="status"><folio-icon name="mail" />On its way. Check the inbox in a few minutes.</p>
        } @else if (cvState() === 'failed') {
          <p class="form__result form__result--bad" role="alert">
            @if (cvProblem()?.code === 'cv.no_email_channel') {
              This site cannot send email just now. <a routerLink="/cv" [queryParams]="site.carried()">The CV is here</a>, ready to print.
            } @else {
              {{ cvProblemText() }}
            }
          </p>
        }

        <button class="folio-button folio-button--primary form__submit" type="submit" [disabled]="cvState() === 'sending'">
          {{ cvState() === 'sending' ? 'Sending…' : 'Request the CV' }}
        </button>
      </form>
      } @else {
        <div class="form">
          <h2 class="form__title">The CV</h2>
          <p class="form__lead">This site does not send the CV by email. <a routerLink="/cv" [queryParams]="site.carried()">Open the CV</a> to read or print it.</p>
        </div>
      }
    </div>
  `,
  styles: `
    :host { display: block; }
    .forms { display: grid; gap: var(--folio-space-5); }
    @media (min-width: 900px) { .forms { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: var(--folio-space-5) var(--folio-space-6); } }

    .form {
      display: grid;
      gap: var(--folio-space-3);
      align-content: start;
      padding-block-start: var(--folio-space-4);
      border-block-start: 1px solid var(--folio-border);
    }
    .form__title { font-size: var(--folio-step-2); }
    .form__lead { margin: 0 0 var(--folio-space-2); color: var(--folio-text-muted); }
    .form__lead a { color: var(--folio-text); }

    /* The two modes as two labelled choices, each a sentence: what it is and who reads it. */
    .modes { display: grid; gap: var(--folio-space-2); margin: 0; padding: 0; border: 0; min-inline-size: 0; }
    .modes legend { padding: 0; margin-block-end: var(--folio-space-1); }
    .mode { display: flex; gap: var(--folio-space-2); align-items: start; min-block-size: 44px; padding: var(--folio-space-2) var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); cursor: pointer; }
    .mode input { margin-block-start: 0.3em; accent-color: var(--folio-accent); }
    .mode span { display: grid; gap: 2px; }
    .mode small { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .mode--on { border-color: var(--folio-text); }
    .mode:has(:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .form__about { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2) var(--folio-space-3); margin: 0; color: var(--folio-text-muted); }
    .form__about b { color: var(--folio-text); font-weight: 500; }
    .form__unlink { font: inherit; font-size: var(--folio-step--1); color: var(--folio-text-muted); background: none; border: 0; padding: 0; min-block-size: 44px; text-decoration: underline; cursor: pointer; }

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
    .field__input[aria-invalid='true'] { border-color: var(--folio-accent); }
    .field__input--area { resize: vertical; min-block-size: 8rem; line-height: 1.5; }
    .field__error { margin: 0; font-size: var(--folio-step--1); color: var(--folio-accent); }
    .field__error a { color: inherit; }

    /* The rating, in reference mode only: five marks, the reached ones in ink. */
    .rating { display: flex; gap: var(--folio-space-1); }
    .rating__mark { position: relative; display: grid; place-items: center; inline-size: 44px; block-size: 44px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); cursor: pointer; color: var(--folio-text-muted); font-weight: 500; }
    .rating__mark input { position: absolute; opacity: 0; inline-size: 0; block-size: 0; }
    .rating__mark--on { background: var(--folio-text); color: var(--folio-bg); border-color: var(--folio-text); }
    .rating__mark:has(:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .check { display: flex; gap: var(--folio-space-2); align-items: start; color: var(--folio-text-muted); font-size: var(--folio-step--1); min-block-size: 44px; }
    .check input { inline-size: 18px; block-size: 18px; margin-block-start: 0.15em; accent-color: var(--folio-accent); }

    .form__submit { justify-self: start; }

    /* The honeypot: out of sight and out of the tab order, but in the DOM a script reads. */
    .form__trap { position: absolute; inset-inline-start: -10000px; inline-size: 1px; block-size: 1px; overflow: hidden; }

    .form__result { display: inline-flex; align-items: center; gap: 0.5em; margin: 0; }
    .form__result--ok { color: var(--folio-text); }
    .form__result--ok folio-icon { color: var(--folio-text-muted); }
    .form__result--bad { color: var(--folio-accent); display: block; }
    .form__result--bad a { color: inherit; }
  `
})
export class ContactForms {
  private readonly api = inject(PortfolioApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly beacon = inject(VisitBeacon);
  readonly site = inject(SiteStore);
  /** When this page put the forms in front of the reader; the API refuses a send under two seconds later. */
  private readonly openedAt = new Date().toISOString();
  /** The forms begun on this page and not yet sent. */
  private readonly begun = new Set<'note' | 'cv'>();
  private readonly sent = new Set<'note' | 'cv'>();

  readonly portfolio = input.required<PublicPortfolio>();
  /** The piece the reader came from (`?about=` its slug), when they came to say something about it. */
  readonly about = input<string | null>(null);

  private readonly noteForm = viewChild<ElementRef<HTMLFormElement>>('noteForm');
  private readonly cvForm = viewChild<ElementRef<HTMLFormElement>>('cvForm');

  readonly note = this.fb.group({
    authorName: [''],
    authorContext: [''],
    authorEmail: ['', [Validators.email]],
    body: ['', [Validators.required, Validators.minLength(10)]],
    rating: [null as number | null],
    consentsToPublication: [false],
    website: ['']
  });

  readonly cv = this.fb.group({
    name: [''],
    email: ['', [Validators.required, Validators.email]],
    context: [''],
    website: ['']
  });

  /** The human check's public key: present only when the API verifies tokens. */
  readonly siteKey = computed(() => this.site.settings()?.turnstileSiteKey ?? null);
  readonly noteToken = signal<string | null>(null);
  readonly cvToken = signal<string | null>(null);
  /** Cloudflare's widget could not run; a token will not come. */
  readonly checkFailed = signal(false);
  private readonly noteCheck = viewChild<Turnstile>('noteCheck');
  private readonly cvCheck = viewChild<Turnstile>('cvCheck');
  /** A send was tried before the check had answered; said under the form, not by a dead button. */
  readonly noteNeedsCheck = signal(false);
  readonly cvNeedsCheck = signal(false);

  /**
   * What the owner's policy asks of the form. The API refuses what the policy forbids, so this
   * is not a second check - it is the form knowing in advance what will be refused: no form at
   * all when feedback is off, a name and an email when anonymity is not allowed, a rating on a
   * reference when one is required, and the right sentence after sending when approval comes first.
   */
  readonly policy = computed(() => this.portfolio().feedbackPolicy ?? {
    acceptsFeedback: true, requiresApproval: true, allowsAnonymous: true, requiresRating: false
  });

  /** A note with no email is an anonymous note, which only some owners take. */
  readonly emailOptional = computed(() => this.policy().allowsAnonymous);
  readonly hasEmail = computed(() => !!this.portfolio().contact.email);

  /** Chosen by the reader; a link from a case study opens on a reference. */
  private readonly chosen = signal<NoteMode | null>(null);
  readonly mode = computed<NoteMode>(() => this.chosen() ?? (this.about() ? 'reference' : 'note'));

  /** The reader said this is not about the piece they came from. */
  readonly aboutCleared = signal(false);
  readonly piece = computed(() => (this.aboutCleared() ? null : this.site.pieceBySlug(this.about())));

  readonly noteState = signal<Sent>('idle');
  readonly noteProblem = signal<ApiProblem | null>(null);
  readonly cvState = signal<Sent>('idle');
  readonly cvProblem = signal<ApiProblem | null>(null);
  /** Set by a send, so every field says what is wrong with it at once. */
  private readonly tried = signal({ note: false, cv: false });

  constructor() {
    this.site.wantAllWork();
    this.note.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.formValue.update(n => n + 1));
    inject(DestroyRef).onDestroy(() => {
      for (const form of this.begun) if (!this.sent.has(form)) this.beacon.event('FormAbandoned', form);
    });
    effect(() => {
      const p = this.policy();
      const reference = this.mode() === 'reference';
      const c = this.note.controls;
      c.authorName.setValidators(p.allowsAnonymous ? [] : [Validators.required]);
      c.authorEmail.setValidators(p.allowsAnonymous ? [Validators.email] : [Validators.required, Validators.email]);
      c.rating.setValidators(reference && p.requiresRating ? [Validators.required] : []);
      c.consentsToPublication.setValidators(reference ? [Validators.requiredTrue] : []);
      for (const ctl of [c.authorName, c.authorEmail, c.rating, c.consentsToPublication]) ctl.updateValueAndValidity({ emitEvent: false });
    });
  }

  setMode(mode: NoteMode): void {
    this.chosen.set(mode);
    if (mode === 'note') this.note.controls.rating.setValue(null);
  }

  /** Bumped on every change to the note, so what is computed from its fields follows them. */
  private readonly formValue = signal(0);

  /** "You may quote this on the site, with my name." - the name only when there is one to quote. */
  readonly consentLabel = computed(() => {
    this.formValue();
    const named = !!this.note.controls.authorName.value.trim();
    const where = this.mode() === 'reference' ? 'You may show this on the site' : 'You may quote this on the site';
    return named ? `${where}, with my name.` : `${where}.`;
  });

  /** A field says what is wrong once it has been left, or once a send was tried. */
  bad(control: AbstractControl): boolean {
    this.formValue();
    const form = Object.values(this.note.controls).includes(control as never) ? 'note' : 'cv';
    return control.invalid && (control.touched || this.tried()[form]);
  }

  readonly noteSent = computed(() => {
    if (this.mode() !== 'reference') return 'Sent. I read every note, and answer the ones with an email.';
    return this.policy().requiresApproval
      ? 'Thank you. It appears under References once I have read it.'
      : 'Thank you. It is under References now.';
  });

  readonly noteProblemText = computed(() => problemText(this.noteProblem(), 'It did not go through. Try once more.'));
  readonly cvProblemText = computed(() => problemText(this.cvProblem(), 'It did not go through. Try once more.'));

  started(form: 'note' | 'cv'): void {
    if (this.begun.has(form)) return;
    this.begun.add(form);
    this.beacon.event('FormStarted', form);
  }

  sendNote(): void {
    this.tried.update(t => ({ ...t, note: true }));
    this.note.markAllAsTouched();
    this.formValue.update(n => n + 1);
    if (this.note.invalid) { this.focusFirstInvalid(this.noteForm()); return; }
    if (this.siteKey() && !this.noteToken()) { this.noteNeedsCheck.set(!this.checkFailed()); return; }
    this.noteNeedsCheck.set(false);

    const v = this.note.getRawValue();
    const reference = this.mode() === 'reference';
    this.noteState.set('sending');
    this.api.submitFeedback(this.portfolio().id, {
      // A note is private whatever the box says: the box records the writer's yes for the owner
      // to act on. Only the mode the reader chose as "A reference" is sent as one.
      kind: reference ? 'Testimonial' : 'PrivateNote',
      workItemId: this.piece()?.id ?? null,
      authorName: v.authorName.trim() || null,
      authorEmail: v.authorEmail.trim() || null,
      authorContext: v.authorContext.trim() || null,
      body: v.body,
      rating: reference ? v.rating ?? null : null,
      consentsToPublication: v.consentsToPublication,
      website: v.website || null,
      formOpenedAt: this.openedAt,
      turnstileToken: this.noteToken()
    }).subscribe({
      next: () => {
        this.noteState.set('sent');
        this.sent.add('note');
        this.note.reset();
        this.tried.update(t => ({ ...t, note: false }));
        this.noteCheck()?.reset();
      },
      error: (p: ApiProblem) => { this.noteProblem.set(p); this.noteState.set('failed'); this.noteCheck()?.reset(); }
    });
  }

  sendCv(): void {
    this.tried.update(t => ({ ...t, cv: true }));
    this.cv.markAllAsTouched();
    this.formValue.update(n => n + 1);
    if (this.cv.invalid) { this.focusFirstInvalid(this.cvForm()); return; }
    if (this.siteKey() && !this.cvToken()) { this.cvNeedsCheck.set(!this.checkFailed()); return; }
    this.cvNeedsCheck.set(false);

    const v = this.cv.getRawValue();
    this.cvState.set('sending');
    this.api.requestCv(this.portfolio().slug, {
      email: v.email.trim(),
      name: v.name.trim() || null,
      context: v.context.trim() || null,
      website: v.website || null,
      formOpenedAt: this.openedAt,
      turnstileToken: this.cvToken()
    }).subscribe({
      next: () => {
        this.cvState.set('sent');
        this.sent.add('cv');
        this.cv.reset();
        this.tried.update(t => ({ ...t, cv: false }));
        this.cvCheck()?.reset();
      },
      error: (p: ApiProblem) => { this.cvProblem.set(p); this.cvState.set('failed'); this.cvCheck()?.reset(); }
    });
  }

  /** The first field with something to fix gets the focus, so its message is read first. */
  private focusFirstInvalid(form: ElementRef<HTMLFormElement> | undefined): void {
    setTimeout(() => form?.nativeElement.querySelector<HTMLElement>('input.ng-invalid, textarea.ng-invalid')?.focus());
  }
}
