import { DatePipe, LowerCasePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AudienceApi } from './audience-api';
import { FeedbackActions } from './feedback-actions';
import { RemoteState, remote } from './remote';
import { WorkNames } from './work-names';

/**
 * One piece of feedback in full: the body, who wrote it and from where, the consent and the
 * screening, the reply if there is one. The reply is written here, starting from the draft the
 * API offers in the owner's voice; the API refuses a reply before approval, and says so beside
 * the form.
 */
@Component({
  selector: 'folio-admin-feedback-detail',
  imports: [RouterLink, DatePipe, LowerCasePipe, FeedbackActions, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/feedback" [queryParams]="backQuery()">Back to the queue</a></p>
      @let r = item.value();
      @switch (r.state) {
        @case ('ready') {
          @let f = r.value;
          <header class="screen__head">
            <div>
              <h1 class="screen__title">{{ f.content.authorName }}</h1>
              <p class="screen__lead">{{ f.content.kind }}@if (f.content.authorContext) {, {{ f.content.authorContext }}} — {{ f.status }}, {{ f.source | lowercase }}</p>
            </div>
            <span class="state" [class.state--published]="f.status === 'Published'">{{ f.status }}</span>
          </header>

          <section class="panel">
            @if (f.content.rating != null) { <p class="note">Rated {{ f.content.rating }} of 5</p> }
            <blockquote class="body">{{ f.content.body }}</blockquote>
            <dl class="facts">
              <dt>About</dt><dd>@if (f.content.workItemId) { <a [routerLink]="['/admin/work', f.content.workItemId]">{{ names.title(f.content.workItemId) || 'A piece no longer listed' }}</a> } @else { The site }</dd>
              <dt>Submitted</dt><dd>{{ f.content.submittedAt | date: 'd MMM yyyy, HH:mm' }}</dd>
              <dt>Email</dt><dd>{{ f.authorEmail || '—' }}</dd>
              <dt>From</dt><dd>{{ f.country || 'unknown country' }}@if (f.referrerHost) {, via {{ f.referrerHost }}}@if (f.page) {, on {{ f.page }}}</dd>
              <dt>Consent</dt><dd>@if (f.consentedAt) { {{ f.consentedAt | date: 'd MMM yyyy' }}@if (f.consentText) { — {{ f.consentText }}} } @else { <span class="note--bad">not recorded</span> }</dd>
              <dt>Screening</dt><dd>@if (f.screening) { {{ f.screening }}@if (f.screenedAt) { on {{ f.screenedAt | date: 'd MMM yyyy' }}}@if (f.screeningNote) { — {{ f.screeningNote }}} } @else { not screened }</dd>
              @if (f.rejectionReason) { <dt>Reason</dt><dd>{{ f.rejectionReason }}</dd> }
            </dl>
            <folio-feedback-actions [item]="f" (changed)="item.reload()" (deleted)="gone()" />
          </section>

          <section class="panel">
            <h2 class="panel__title">Reply</h2>
            @if (f.content.reply; as reply) {
              <p class="note">Replied {{ reply.at | date: 'd MMM yyyy' }}. A new reply replaces it.</p>
              <blockquote class="body">{{ reply.text }}</blockquote>
            }
            @if (f.status !== 'Published') {
              <p class="note">A reply goes with a published item; approve this one first.</p>
            }
            <form class="reply" (submit)="$event.preventDefault(); sendReply()">
              <label class="field">
                <span class="field__label">Your reply <em>shown under the feedback on the site</em></span>
                <textarea class="input input--area" [value]="replyText()" (input)="replyText.set(asArea($event).value)" rows="5"></textarea>
              </label>
              @if (draftedBy(); as by) { <p class="note">Drafted by {{ by }}; correct it before it goes.</p> }
              <div class="actions">
                <button class="button button--quiet" type="button" (click)="draft()" [disabled]="busy()">Draft a reply</button>
                <button class="button" type="submit" [disabled]="!replyText().trim() || busy()">Post reply</button>
                @if (replyNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
              </div>
            </form>
          </section>
        }
        @case ('error') { <folio-remote-state [problem]="r.problem" (retry)="item.reload()" /> }
        @default { <folio-remote-state /> }
      }
    </div>
  `,
  styles: `
    .body { margin: 0; padding-inline-start: var(--folio-space-3); border-inline-start: 2px solid var(--folio-border); max-inline-size: 62ch; line-height: 1.5; white-space: pre-wrap; }
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; }
    .reply { display: grid; gap: var(--folio-space-2); }
    .button { min-block-size: 44px; }
    .button:focus-visible, .input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class FeedbackDetail {
  private readonly api = inject(AudienceApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly names = inject(WorkNames);

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null });
  readonly item = remote(() => this.id(), id => (id ? this.api.feedbackItem(id) : null));
  readonly backQuery = computed(() => { const r = this.item.value(); return r.state === 'ready' ? { status: r.value.status } : {}; });

  readonly replyText = signal('');
  readonly draftedBy = signal<string | null>(null);
  readonly busy = signal(false);
  readonly replyNote = signal<{ text: string; bad: boolean } | null>(null);

  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }

  async draft(): Promise<void> {
    const id = this.id(); if (!id) return;
    this.busy.set(true); this.replyNote.set(null);
    try {
      const d = await firstValueFrom(this.api.replyDraft(id));
      this.replyText.set(d.text);
      this.draftedBy.set(d.draftedBy);
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  async sendReply(): Promise<void> {
    const id = this.id(); if (!id) return;
    this.busy.set(true); this.replyNote.set(null);
    try {
      await firstValueFrom(this.api.reply(id, this.replyText().trim()));
      this.replyNote.set({ text: 'Posted.', bad: false });
      this.replyText.set(''); this.draftedBy.set(null);
      this.item.reload();
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  gone(): void { void this.router.navigate(['/admin/feedback']); }

  private fail(e: unknown): void { const p = e as ApiProblem; this.replyNote.set({ text: p.detail || p.title, bad: true }); }
}
