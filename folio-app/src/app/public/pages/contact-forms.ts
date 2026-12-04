import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, Injector, afterNextRender, computed, effect, inject, input, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioApi, problemText } from '../../core/api/portfolio-api';
import { ApiProblem, PublicPortfolio } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { VisitBeacon } from '../../core/site/visits';
import { Turnstile } from '../shell/turnstile';
import { TPipe } from '../copy-pipe';
import { copy } from '../copy';

type Sent = 'idle' | 'sending' | 'sent' | 'failed';

/** What the first form is being used for: a note to the owner, or a reference others may read. */
export type NoteMode = 'note' | 'reference';

/**
 * The two forms on the Contact page - FRONTEND-DESIGN §13, §15. `part` draws one of them, so the
 * page can set the note in its wide column and the CV request in its aside; without it both.
 *
 * "Write to me" has two modes, chosen on a segmented control before anything is typed. A note -
 * the default - goes to the owner alone: it is sent as a `PrivateNote` whatever else is ticked,
 * and the "you may quote this" box only records that the writer agreed, for the owner to act on;
 * ticking it never publishes anything by itself. A reference is the visitor explicitly writing
 * something for the site's References: it is sent as a `Testimonial`, it is the only mode that
 * asks for a rating, and it says plainly that it may appear on the site. Opened from a case
 * study's "Say something about this piece", the form is a reference about that piece
 * (`workItemId`) and says which.
 *
 * Every field has its label above and its help or its error below, and says what is wrong with
 * it once the reader has been there or tried to send - the button is never silently dead. Email
 * is optional where the owner's policy allows an anonymous note. "Your role, company" travels as
 * `authorContext`, which is how a reference is attributed. Sent, the form gives way to a short
 * confirmation and "Write another". "Send me the CV" posts a request (`CvRequestRequest`) whose
 * email carries a private link; where the site cannot send mail it is not drawn at all, and the
 * CV page is offered instead (by the page).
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
  imports: [ReactiveFormsModule, NgTemplateOutlet, Icon, Turnstile, RouterLink, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (part() !== 'cv' && policy().acceptsFeedback) {
      <section class="block" [class.block--plain]="plain()" aria-labelledby="note-title">
        <h2 class="block__title" [class.block__title--card]="simple()" [class.folio-visually-hidden]="plain()" id="note-title">{{ simple() ? (mode() === 'reference' ? ('A reference' | t) : ('Write to me' | t)) : 'Write to me' }}</h2>

        @if (noteState() === 'sent') {
          <div class="done" role="status" tabindex="-1" #noteDone>
            <folio-icon class="done__mark" name="check-circle" />
            <p class="done__title">{{ noteConfirm().title }}</p>
            <p class="done__text">{{ noteConfirm().text }}</p>
            <button type="button" class="folio-button" (click)="writeAnother()"><folio-icon name="pencil" />{{ 'Write another' | t }}</button>
          </div>
        } @else {
          <form #noteForm class="form" [formGroup]="note" (ngSubmit)="sendNote()" (focusin)="started('note')" novalidate>
            <fieldset class="modes" [class.modes--hidden]="simple() && !about()">
              <legend class="folio-field__label">{{ 'What are you writing?' | t }}</legend>
              <div class="segments">
                <label class="segment" [class.segment--on]="mode() === 'note'">
                  <input type="radio" name="mode" value="note" [checked]="mode() === 'note'" (change)="setMode('note')" />
                  {{ 'A note to me' | t }}
                </label>
                <label class="segment" [class.segment--on]="mode() === 'reference'">
                  <input type="radio" name="mode" value="reference" [checked]="mode() === 'reference'" (change)="setMode('reference')" />
                  {{ 'A reference' | t }}
                </label>
              </div>
              <p class="folio-field__help">{{ mode() === 'reference' ? ('About working with me, for the References on this site.' | t) : ('A project, a role, a question. Only I read it.' | t) }}</p>
            </fieldset>

            @if (piece(); as w) {
              <p class="about-piece">
                <span>About <b>{{ w.title }}</b></span>
                <button type="button" class="folio-button folio-button--ghost folio-button--small" (click)="aboutCleared.set(true)">{{ 'Not about this piece' | t }}</button>
              </p>
            }

            <div class="pair">
              <div class="folio-field">
                <label class="folio-field__label" for="note-name">{{ (plain() ? 'Name' : 'Your name') | t }} @if (policy().allowsAnonymous) { <span class="opt">{{ 'optional' | t }}</span> }</label>
                <input id="note-name" class="folio-input" type="text" formControlName="authorName" autocomplete="name" [attr.maxlength]="80"
                       [placeholder]="plain() ? ('Your name' | t) : ''"
                       [attr.aria-invalid]="bad(note.controls.authorName) || null" [attr.aria-describedby]="bad(note.controls.authorName) ? 'note-name-error' : null" />
                @if (bad(note.controls.authorName)) { <p class="folio-field__error" id="note-name-error">{{ 'Your name, please - this site does not take anonymous notes.' | t }}</p> }
              </div>
              @if (plain()) {
                <ng-container *ngTemplateOutlet="emailField" />
              } @else {
                <div class="folio-field">
                  <label class="folio-field__label" for="note-context">{{ 'Your role, company' | t }} <span class="opt">{{ 'optional' | t }}</span></label>
                  <input id="note-context" class="folio-input" type="text" formControlName="authorContext" autocomplete="organization-title" [attr.maxlength]="120"
                         [placeholder]="'Producer, Harbour Films' | t" />
                </div>
              }
            </div>

            @if (!plain()) { <ng-container *ngTemplateOutlet="emailField" /> }

            <ng-template #emailField>
              <div class="folio-field">
                <label class="folio-field__label" for="note-email">{{ 'Email' | t }} @if (emailOptional()) { <span class="opt">{{ 'optional' | t }}</span> }</label>
                <input id="note-email" class="folio-input" type="email" formControlName="authorEmail" autocomplete="email" [attr.maxlength]="254"
                       [placeholder]="plain() ? 'you@company.com' : ''"
                       [attr.aria-invalid]="bad(note.controls.authorEmail) || null"
                       [attr.aria-describedby]="bad(note.controls.authorEmail) ? 'note-email-error' : (plain() ? null : 'note-email-help')" />
                @if (bad(note.controls.authorEmail)) {
                  <p class="folio-field__error" id="note-email-error">{{ (note.controls.authorEmail.hasError('required') ? 'An email address, please - this site does not take anonymous notes.' : 'That does not look like an email address.') | t }}</p>
                } @else if (!plain()) {
                  <p class="folio-field__help" id="note-email-help">{{ 'So the answer has somewhere to go.' | t }}</p>
                }
              </div>
            </ng-template>

            <!-- The sheet's "What is it about?": which of the owner's faces, or something else. -->
            @if (plain() && faces().length > 1) {
              <div class="folio-field">
                <label class="folio-field__label" for="note-face">{{ 'What is it about?' | t }}</label>
                <span class="folio-select-wrap">
                  <select id="note-face" class="folio-select" formControlName="face">
                    @for (f of faces(); track f.slug) { <option [value]="f.slug">{{ f.title }}</option> }
                    <option value="">{{ 'Something else' | t }}</option>
                  </select>
                </span>
              </div>
            }

            <div class="folio-field">
              <label class="folio-field__label" [class.label--split]="plain()" for="note-body">{{ (mode() === 'reference' ? 'Your reference' : 'Message') | t }}@if (plain()) { <span class="opt">{{ 'a few lines are enough' | t }}</span> }</label>
              <textarea id="note-body" class="folio-textarea" formControlName="body" rows="6" [attr.maxlength]="2000"
                        [placeholder]="plain() ? ('What are you building, and when?' | t) : ''"
                        [attr.aria-invalid]="bad(note.controls.body) || null"
                        [attr.aria-describedby]="bad(note.controls.body) ? 'note-body-error' : (plain() ? null : 'note-body-help')"></textarea>
              @if (bad(note.controls.body)) {
                <p class="folio-field__error" id="note-body-error">{{ (note.controls.body.hasError('required') ? 'Write a few words first.' : 'A little more, please - ten characters at least.') | t }}</p>
              } @else if (!plain()) {
                <p class="folio-field__help" id="note-body-help">{{ 'Ten characters at least, two thousand at most.' | t }}</p>
              }
            </div>

            @if (mode() === 'reference') {
              <div class="folio-field" role="radiogroup" aria-labelledby="note-rating-label" [attr.aria-describedby]="bad(note.controls.rating) ? 'note-rating-error' : null">
                <span class="folio-field__label" id="note-rating-label">{{ 'How was it, one to five' | t }} @if (!policy().requiresRating) { <span class="opt">{{ 'optional' | t }}</span> }</span>
                <div class="rating">
                  @for (n of [1, 2, 3, 4, 5]; track n) {
                    <label class="rating__mark" [class.rating__mark--on]="(note.controls.rating.value ?? 0) >= n">
                      <input type="radio" formControlName="rating" [value]="n" [attr.aria-label]="n + ' out of 5'" />
                      <span aria-hidden="true">{{ n }}</span>
                    </label>
                  }
                </div>
                @if (bad(note.controls.rating)) { <p class="folio-field__error" id="note-rating-error">{{ 'Choose one to five.' | t }}</p> }
              </div>
              <div class="folio-field">
                <label class="folio-check"><input type="checkbox" formControlName="consentsToPublication" [attr.aria-invalid]="bad(note.controls.consentsToPublication) || null" />{{ consentLabel() }}</label>
                @if (bad(note.controls.consentsToPublication)) { <p class="folio-field__error">{{ 'A reference is shown on the site, so it needs your yes. For a private word, choose A note to me.' | t }}</p> }
              </div>
            } @else {
              <label class="folio-check"><input type="checkbox" formControlName="consentsToPublication" />{{ consentLabel() }} {{ 'I will ask before I do.' | t }}</label>
            }

            <div class="trap" aria-hidden="true">
              <label>Website <input type="text" formControlName="website" tabindex="-1" autocomplete="off" /></label>
            </div>

            @if (siteKey(); as key) {
              <div class="check">
                <folio-turnstile #noteCheck [siteKey]="key" (token)="noteToken.set($event)" (failed)="checkFailed.set(true)" />
                @if (checkFailed()) {
                  <p class="folio-field__error" role="alert">{{ 'The human check did not load - something on this network or in the browser blocked it. Reload the page, or write to the email on this page.' | t }}</p>
                } @else if (noteNeedsCheck()) {
                  <p class="folio-field__error" role="alert">{{ 'One moment - the human check has not finished yet.' | t }}</p>
                } @else {
                  <p class="folio-field__help"><folio-icon name="shield" />{{ 'A quick check that you are a person, by Cloudflare.' | t }}</p>
                }
              </div>
            }

            @if (noteState() === 'failed') {
              <p class="folio-field__error form__problem" role="alert"><folio-icon name="alert" />{{ noteProblemText() }}</p>
            }

            <div class="form__actions" [class.form__actions--full]="plain()">
              <button class="folio-button folio-button--primary" type="submit" [disabled]="noteState() === 'sending'" [attr.aria-busy]="noteState() === 'sending' || null">
                @if (plain()) {
                  {{ noteState() === 'sending' ? ('Sending' | t) : ('Send message' | t) }}
                  @if (noteState() !== 'sending') { <folio-icon name="arrow" /> }
                } @else {
                  @if (noteState() !== 'sending') { <folio-icon name="send" /> }
                  {{ noteState() === 'sending' ? ('Sending' | t) : mode() === 'reference' ? ('Send the reference' | t) : ('Send the note' | t) }}
                }
              </button>
              @if (plain()) { <p class="form__hint">{{ 'No account needed. Kept: the message, how to answer it, and the country it came from.' | t }}</p> }
            </div>
          </form>
        }
      </section>
    }

    @if (part() !== 'note' && site.cvByEmail()) {
      <section class="block block--cv" aria-labelledby="cv-title">
        <h2 class="block__title block__title--small" id="cv-title">{{ 'Send me the CV' | t }}</h2>

        @if (cvState() === 'sent') {
          <div class="done" role="status" tabindex="-1" #cvDone>
            <folio-icon class="done__mark" name="check-circle" />
            <p class="done__title">{{ 'On its way.' | t }}</p>
            <p class="done__text">{{ 'A private link to the CV and the work, in the inbox within a few minutes.' | t }}</p>
            <button type="button" class="folio-button folio-button--small" (click)="cvState.set('idle'); cvToken.set(null)">{{ 'Send to another address' | t }}</button>
          </div>
        } @else {
          <p class="block__lead">{{ 'A private link to my CV and work, sent to your inbox. Or' | t }} <a routerLink="/cv" [queryParams]="site.carried()">{{ 'open the CV' | t }}</a> {{ 'and print it.' | t }}</p>
          <form #cvForm class="form" [formGroup]="cv" (ngSubmit)="sendCv()" (focusin)="started('cv')" novalidate>
            <div class="folio-field">
              <label class="folio-field__label" for="cv-email">{{ 'Email' | t }}</label>
              <input id="cv-email" class="folio-input" type="email" formControlName="email" autocomplete="email" [attr.maxlength]="254"
                     [attr.aria-invalid]="bad(cv.controls.email) || null" [attr.aria-describedby]="bad(cv.controls.email) ? 'cv-email-error' : null" />
              @if (bad(cv.controls.email)) {
                <p class="folio-field__error" id="cv-email-error">{{ cv.controls.email.hasError('required') ? ('The address to send it to, please.' | t) : ('That does not look like an email address.' | t) }}</p>
              }
            </div>
            <div class="folio-field">
              <label class="folio-field__label" for="cv-name">{{ 'Your name' | t }} <span class="opt">{{ 'optional' | t }}</span></label>
              <input id="cv-name" class="folio-input" type="text" formControlName="name" autocomplete="name" [attr.maxlength]="80" />
            </div>
            <div class="folio-field">
              <label class="folio-field__label" for="cv-context">{{ 'What is it for?' | t }} <span class="opt">{{ 'optional' | t }}</span></label>
              <input id="cv-context" class="folio-input" type="text" formControlName="context" [attr.maxlength]="500" [placeholder]="'A backend role in Berlin, a Unity contract' | t" />
            </div>
            <div class="trap" aria-hidden="true">
              <label>Website <input type="text" formControlName="website" tabindex="-1" autocomplete="off" /></label>
            </div>
            @if (siteKey(); as key) {
              <div class="check">
                <folio-turnstile #cvCheck [siteKey]="key" (token)="cvToken.set($event)" (failed)="checkFailed.set(true)" />
                @if (checkFailed()) {
                  <p class="folio-field__error" role="alert">{{ 'The human check did not load. Reload the page, or' | t }} <a routerLink="/cv" [queryParams]="site.carried()">{{ 'open the CV' | t }}</a> {{ 'instead.' | t }}</p>
                } @else if (cvNeedsCheck()) {
                  <p class="folio-field__error" role="alert">{{ 'One moment - the human check has not finished yet.' | t }}</p>
                }
              </div>
            }

            @if (cvState() === 'failed') {
              <p class="folio-field__error form__problem" role="alert">
                <folio-icon name="alert" />
                @if (cvProblem()?.code === 'cv.no_email_channel') {
                  <span>{{ 'This site cannot send email just now.' | t }} <a routerLink="/cv" [queryParams]="site.carried()">{{ 'The CV is here' | t }}</a>{{ ', ready to print.' | t }}</span>
                } @else {
                  <span>{{ cvProblemText() }}</span>
                }
              </p>
            }

            <div class="form__actions">
              <button class="folio-button" type="submit" [disabled]="cvState() === 'sending'" [attr.aria-busy]="cvState() === 'sending' || null">
                @if (cvState() !== 'sending') { <folio-icon name="mail" /> }
                {{ cvState() === 'sending' ? ('Sending' | t) : ('Request the CV' | t) }}
              </button>
            </div>
          </form>
        }
      </section>
    }
  `,
  styles: `
    :host { display: grid; gap: var(--folio-space-6); align-content: start; }

    .block { display: grid; gap: var(--folio-space-4); align-content: start; min-inline-size: 0; }
    .block__title { margin: 0; font-size: var(--folio-step-2); line-height: 1.2; letter-spacing: -0.01em; color: var(--folio-text-title); }
    .block__title--small { font-size: var(--folio-step-1); }
    .block__lead { margin: calc(-1 * var(--folio-space-2)) 0 0; color: var(--folio-text-muted); line-height: 1.5; }
    .block__lead a, .folio-field__error a, .form__problem a { color: var(--folio-text-title); font-weight: 600; text-decoration: none; }
    .block__lead a:hover { color: var(--folio-accent); }

    .form { display: grid; gap: var(--folio-space-4); }
    .opt { margin-inline-start: 0.4em; font-weight: 400; color: var(--folio-text-faint); }
    .pair { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 600px) { .pair { grid-template-columns: repeat(2, minmax(0, 1fr)); } }

    /* The two modes as a segmented control: one edge around both, the chosen one in ink. */
    .modes { display: grid; gap: 6px; margin: 0; padding: 0; border: 0; min-inline-size: 0; }
    /* The Contact page's one form: a note, and the switch stays away until a piece is named. */
    .modes--hidden { display: none; }
    .block__title--card { font-size: 1.25rem; letter-spacing: -0.02em; }
    .modes legend { padding: 0; margin-block-end: 6px; }
    .segments {
      display: inline-grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      justify-self: start;
      inline-size: min(100%, 24rem);
      padding: 3px;
      gap: 3px;
      border: 1px solid var(--folio-control);
      border-radius: var(--folio-radius-control);
      background: var(--folio-surface);
    }
    .segment {
      position: relative;
      display: grid;
      place-items: center;
      min-block-size: calc(var(--folio-control-height) - 8px);
      padding-inline: var(--folio-space-3);
      border-radius: calc(var(--folio-radius-control) - 3px);
      font-size: 0.9375rem;
      font-weight: 500;
      color: var(--folio-text-muted);
      cursor: pointer;
      white-space: nowrap;
      transition: background var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .segment input { position: absolute; opacity: 0; inline-size: 1px; block-size: 1px; pointer-events: none; }
    .segment:hover { color: var(--folio-text-title); }
    .segment--on, .segment--on:hover { background: var(--folio-text-title); color: var(--folio-bg); }
    .segment:has(:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .about-piece { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2) var(--folio-space-3); margin: 0; color: var(--folio-text-muted); }
    .about-piece b { color: var(--folio-text-title); font-weight: 600; }

    /* The rating, in reference mode only: five marks, the reached ones in ink. */
    .rating { display: flex; gap: var(--folio-space-2); }
    .rating__mark {
      position: relative; display: grid; place-items: center;
      inline-size: var(--folio-control-height); block-size: var(--folio-control-height);
      border: 1px solid var(--folio-control); border-radius: var(--folio-radius-control);
      background: var(--folio-surface); color: var(--folio-text-muted); font-weight: 500; cursor: pointer;
      font-variant-numeric: tabular-nums;
      transition: background var(--folio-duration-small) var(--folio-ease), border-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .rating__mark:hover { border-color: var(--folio-text-title); color: var(--folio-text-title); }
    .rating__mark input { position: absolute; opacity: 0; inline-size: 0; block-size: 0; }
    .rating__mark--on, .rating__mark--on:hover { background: var(--folio-text-title); color: var(--folio-bg); border-color: var(--folio-text-title); }
    .rating__mark:has(:focus-visible) { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .folio-check { align-items: flex-start; padding-block: 12px; min-block-size: 0; color: var(--folio-text-muted); line-height: 1.45; }
    .folio-check input { margin-block-start: 1px; }

    .check { display: grid; gap: 6px; }
    .check .folio-field__help { display: inline-flex; align-items: center; gap: 6px; }
    .check folio-icon, .form__problem folio-icon { inline-size: 16px; block-size: 16px; flex-shrink: 0; }
    .form__problem { display: flex; gap: 6px; align-items: flex-start; font-size: var(--folio-step--1); }
    .form__actions { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    /* The Contact page's note, as the sheet sets it: 18 apart, the button the card's width. */
    .block--plain .form { gap: 18px; }
    .form__actions--full { display: grid; gap: 10px; }
    .form__actions--full .folio-button { inline-size: 100%; }
    .form__hint { margin: 0; font-size: 0.8125rem; line-height: 1.45; color: var(--folio-text-faint); }
    .label--split { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; }
    .label--split .opt { margin-inline-start: 0; }

    /* The honeypot: out of sight and out of the tab order, but in the DOM a script reads. */
    .trap { position: absolute; inset-inline-start: -10000px; inline-size: 1px; block-size: 1px; overflow: hidden; }

    /* Sent: the form gives way to what happened and the way to write again. */
    .done { display: grid; gap: var(--folio-space-2); justify-items: start; padding-block: var(--folio-space-4); border-block: 1px solid var(--folio-border); outline: none; }
    .done__mark { inline-size: 24px; block-size: 24px; color: var(--folio-accent); }
    .done__title { margin: 0; font-family: var(--folio-font-display); font-size: var(--folio-step-1); font-weight: 600; color: var(--folio-text-title); }
    .done__text { margin: 0 0 var(--folio-space-2); color: var(--folio-text-muted); max-inline-size: 46ch; }
  `
})
export class ContactForms {
  /** For afterNextRender outside the constructor: a focus moved once the view is drawn. */
  private readonly injector = inject(Injector);
  private readonly api = inject(PortfolioApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly beacon = inject(VisitBeacon);
  readonly site = inject(SiteStore);
  /**
   * When the reader arrived, which the API's timing check measures from: a send under two seconds
   * later is a script's. The page that holds the forms says (`since`), because the CV form is only
   * made when it is opened, and a quick person with autofill - open, fill, send - could otherwise
   * come in under two seconds from that and be told they look automated.
   */
  readonly since = input<string | null>(null);
  private readonly made = new Date().toISOString();
  private openedAt(): string { return this.since() ?? this.made; }
  /** The forms begun on this page and not yet sent. */
  private readonly begun = new Set<'note' | 'cv'>();
  private readonly sent = new Set<'note' | 'cv'>();

  readonly portfolio = input.required<PublicPortfolio>();
  /** The piece the reader came from (`?about=` its slug), when they came to say something about it. */
  readonly about = input<string | null>(null);
  /** Which form this instance draws: the note, the CV request, or both. */
  readonly part = input<'note' | 'cv' | 'both'>('both');
  /** The Contact page's form: one note, no mode switch unless a piece is named (`about`). */
  readonly simple = input(false);

  private readonly noteForm = viewChild<ElementRef<HTMLFormElement>>('noteForm');
  private readonly cvForm = viewChild<ElementRef<HTMLFormElement>>('cvForm');
  private readonly noteDoneEl = viewChild<ElementRef<HTMLElement>>('noteDone');
  private readonly cvDoneEl = viewChild<ElementRef<HTMLElement>>('cvDone');

  readonly note = this.fb.group({
    authorName: [''],
    authorContext: [''],
    authorEmail: ['', [Validators.email]],
    body: ['', [Validators.required, Validators.minLength(10)]],
    rating: [null as number | null],
    consentsToPublication: [false],
    face: [''],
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

  /** The Contact page's plain note - the sheet's form - rather than a reference or the full form. */
  readonly plain = computed(() => this.simple() && this.mode() === 'note');

  /** The owner's faces, in their order and the reader's language, for "What is it about?". */
  readonly faces = computed(() => this.site.professions().map(f => ({ slug: f.slug, title: f.title })));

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
  /** What was sent, for the confirmation: which mode, and whether there is an address to answer. */
  private readonly sentNote = signal<{ reference: boolean; email: boolean }>({ reference: false, email: false });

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
    // "What is it about?" opens on the face the reader is looking at, until they choose.
    effect(() => {
      const face = this.site.profession()?.slug;
      const c = this.note.controls.face;
      if (face && c.pristine && !c.value) c.setValue(face, { emitEvent: false });
    });
    // Sent: focus moves to the confirmation, so a screen reader hears it and the keyboard is not lost.
    effect(() => { if (this.noteState() === 'sent') afterNextRender(() => this.noteDoneEl()?.nativeElement.focus(), { injector: this.injector }); });
    effect(() => { if (this.cvState() === 'sent') afterNextRender(() => this.cvDoneEl()?.nativeElement.focus(), { injector: this.injector }); });
  }

  setMode(mode: NoteMode): void {
    this.chosen.set(mode);
    if (mode === 'note') this.note.controls.rating.setValue(null);
  }

  /** Bumped on every change to the note, so what is computed from its fields follows them. */
  private readonly formValue = signal(0);

  /** "You may quote this on the site, with my name." - the name only when there is one to quote; in the reader's language. */
  readonly consentLabel = computed(() => {
    this.formValue();
    this.site.language();
    const named = !!this.note.controls.authorName.value.trim();
    const where = this.mode() === 'reference' ? 'You may show this on the site' : 'You may quote this on the site';
    return copy(named ? `${where}, with my name.` : `${where}.`, this.site.language() ?? 'en');
  });

  /** A field says what is wrong once it has been left, or once a send was tried. */
  bad(control: AbstractControl): boolean {
    this.formValue();
    const form = Object.values(this.note.controls).includes(control as never) ? 'note' : 'cv';
    return control.invalid && (control.touched || this.tried()[form]);
  }

  /** The confirmation in place of the form: received, and where the answer goes - or thanks. */
  readonly noteConfirm = computed(() => {
    const s = this.sentNote();
    if (s.reference) {
      return this.policy().requiresApproval
        ? { title: copy('Thank you.'), text: copy('It appears under References once I have read it.') }
        : { title: copy('Thank you.'), text: copy('It is under References now.') };
    }
    return s.email
      ? { title: copy('Received.'), text: copy('I read every note, and the answer goes to your email.') }
      : { title: copy('Thank you.'), text: copy('I read every note.') };
  });

  readonly noteProblemText = computed(() => problemText(this.noteProblem(), 'It did not go through. Try once more.'));
  readonly cvProblemText = computed(() => problemText(this.cvProblem(), 'It did not go through. Try once more.'));

  started(form: 'note' | 'cv'): void {
    if (this.begun.has(form)) return;
    this.begun.add(form);
    this.beacon.event('FormStarted', form);
  }

  /** Back to an empty form after a send. */
  writeAnother(): void {
    this.noteToken.set(null);
    this.noteProblem.set(null);
    this.noteState.set('idle');
    afterNextRender(() => this.noteForm()?.nativeElement.querySelector<HTMLElement>('textarea')?.focus(), { injector: this.injector });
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
      // Which face it is about - only the plain note asks, and only an owner with more than one.
      face: this.plain() && this.faces().length > 1 ? v.face || null : null,
      website: v.website || null,
      formOpenedAt: this.openedAt(),
      turnstileToken: this.noteToken()
    }).subscribe({
      next: () => {
        this.sentNote.set({ reference, email: !!v.authorEmail.trim() });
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
      formOpenedAt: this.openedAt(),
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
    afterNextRender(() => form?.nativeElement.querySelector<HTMLElement>('input.ng-invalid, textarea.ng-invalid')?.focus(), { injector: this.injector });
  }
}
