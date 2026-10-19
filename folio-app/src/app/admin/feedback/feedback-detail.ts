import { AdminConfirm } from '../shared/confirm';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { AdminCrumb } from '../shared/crumb';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable, firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { PeopleNames } from '../audience/people';
import { unsavedGuard } from '../shared/unsaved';
import { FeedbackAuthorRights } from './feedback-author-rights';
import { FEEDBACK_LIMITS, FeedbackAdmin, FeedbackApi, kindLabel, screeningLabel, sourceLabel, statusLabel } from './feedback-api';
import { AdminSession } from '../admin-session';
import { SystemApi } from '../system/system-api';

type Section = 'load' | 'consent' | 'screen' | 'decide' | 'mail' | 'reply' | 'delete' | 'next';

/**
 * One piece of feedback, read in full, with everything that can be decided about it.
 *
 * The decision and the answer come first, because they are why the owner opened it; the facts
 * about where it came from sit beside them. What the screen offers follows the record's state,
 * because the domain allows each decision from one state only: a waiting item can be checked
 * automatically (once), approved or rejected with a reason; a published one can be replied to
 * on the site or withdrawn with a reason; consent can be recorded once, for the yes that
 * arrived by email afterwards. A private note is never published, so it is answered and then
 * closed rather than approved. A testimonial cannot be approved before its author consents,
 * and the screen says so beside the button rather than waiting for the refusal.
 *
 * A private note or a question is dealt with rather than judged: marked handled (and reopened
 * if that was too soon), or answered by email. When the server has email configured the site
 * sends the answer itself, queued through the outbox, and records when; otherwise the owner's
 * own mail app opens with the drafted words, and nothing here claims it was sent. After every
 * decision the record is read again, so what is shown is what was stored, and "Next waiting"
 * moves through the queue without going back to the list.
 */
@Component({
  selector: 'folio-admin-feedback-detail',
  imports: [DatePipe, RouterLink, FeedbackAuthorRights],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">{{ item() ? 'From ' + item()!.content.authorName : 'Feedback' }}</h1>
          @if (item(); as f) {
            <p class="screen__lead">
              <span class="state" [class.state--published]="f.status === 'Published'">{{ stateOf(f) }}</span>
              {{ label(f.content.kind) }} · received {{ f.content.submittedAt | date: 'd MMM yyyy, HH:mm' }}
            </p>
          }
        </div>
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="nextWaiting()" [disabled]="busy()">Next waiting</button>
          <a class="button button--quiet" routerLink="/admin/feedback">All feedback</a>
        </div>
      </header>
      @if (notes()['next']; as n) { <p class="note" [class.note--bad]="n.bad" role="status">{{ n.text }}</p> }

      @if (item(); as f) {
        <div class="layout">
          <div class="main">
            <section class="panel">
              <h2 class="panel__title">What they wrote</h2>
              <blockquote class="body">{{ f.content.body }}</blockquote>
              @if (f.content.rating != null) { <p class="note">Rated {{ f.content.rating }} of 5.</p> }
            </section>

            <section class="panel">
              <h2 class="panel__title">Decision</h2>
              @switch (f.status) {
                @case ('Pending') {
                  @if (f.content.kind === 'PrivateNote') {
                    <p class="note">A private note is never put on the site. Answer it below, which also marks it handled, or mark it handled when it needs nothing more.</p>
                    <div class="actions"><button class="button" type="button" (click)="markHandled()" [disabled]="busy()">Mark handled</button></div>
                  } @else {
                    <div class="actions">
                      <button class="button" type="button" (click)="approve()" [disabled]="busy() || needsConsent()">Approve and publish</button>
                      @if (needsConsent()) { <span class="note">A testimonial goes on the site only after its author consents. Record their yes beside this first.</span> }
                    </div>
                    <label class="field"><span class="field__label">Reason for rejecting <em>kept with the record; required</em></span>
                      <textarea class="input input--area" rows="2" [value]="rejectReason()" (input)="rejectReason.set(asArea($event).value)"></textarea></label>
                    <div class="actions"><button class="button button--quiet" type="button" (click)="reject('Rejected.')" [disabled]="busy() || !rejectReason().trim()">Reject</button></div>
                    @if (f.content.kind === 'Question') {
                      <p class="note">Or keep it off the site: answer it by email below, then mark it handled.</p>
                      <div class="actions"><button class="button button--quiet" type="button" (click)="markHandled()" [disabled]="busy()">Mark handled</button></div>
                    }
                  }
                }
                @case ('Handled') {
                  <p class="note">{{ f.handledAt ? 'Handled ' + (f.handledAt | date: 'd MMM yyyy, HH:mm') + '.' : 'Handled.' }} Nothing of it is on the site.</p>
                  <div class="actions"><button class="button button--quiet" type="button" (click)="reopen()" [disabled]="busy()">Reopen</button></div>
                }
                @case ('Published') {
                  <p class="note">On the site. Withdrawing takes it off and keeps the record with your reason.</p>
                  <label class="field"><span class="field__label">Reason for withdrawing <em>required</em></span>
                    <textarea class="input input--area" rows="2" [value]="withdrawReason()" (input)="withdrawReason.set(asArea($event).value)"></textarea></label>
                  <div class="actions"><button class="button button--quiet" type="button" (click)="withdraw()" [disabled]="busy() || !withdrawReason().trim()">Withdraw from the site</button></div>
                }
                @default {
                  <p class="note">{{ f.withdrawn ? 'Withdrawn from the site after it was published.' : stateOf(f) + '.' }}@if (f.rejectionReason) { {{ f.content.kind === 'PrivateNote' ? 'Your note:' : 'Reason:' }} {{ f.rejectionReason }} }</p>
                }
              }
              @if (f.publishedAt || f.moderatedAt) {
                <dl class="facts">
                  @if (f.publishedAt) { <dt>Published</dt><dd>{{ f.publishedAt | date: 'd MMM yyyy, HH:mm' }}</dd> }
                  @if (f.moderatedAt) { <dt>Decided</dt><dd>{{ f.moderatedAt | date: 'd MMM yyyy, HH:mm' }}@if (f.moderatedBy) { , by {{ decider(f.moderatedBy) }} }</dd> }
                </dl>
              }
              @if (notes()['decide']; as n) {
                <div class="actions">
                  <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span>
                  @if (!n.bad) { <button class="button button--quiet" type="button" (click)="nextWaiting()" [disabled]="busy()">Next waiting</button> }
                </div>
              }
            </section>

            @if (f.authorEmail) {
              <section class="panel">
                <h2 class="panel__title">Answer by email <em class="note">to {{ f.authorEmail }}</em></h2>
                @if (f.answeredAt) {
                  <div class="sent">
                    <p class="note note--ok">Answered {{ f.answeredAt | date: 'd MMM yyyy, HH:mm' }}. Answering again replaces what is kept here.</p>
                    @if (f.answer) { <blockquote class="body">{{ f.answer }}</blockquote> }
                  </div>
                }
                <label class="field"><span class="field__label">Your answer <em>up to {{ limits.answer }} characters</em></span>
                  <textarea class="input input--area" rows="6" [value]="mailText()" (input)="mailText.set(asArea($event).value); mailHanded.set(false)" [attr.maxlength]="limits.answer"></textarea>
                  @if (mailDraftedBy()) { <span class="field__help">{{ draftLabel(mailDraftedBy()!) }} Read it and make it yours before you send it.</span> }</label>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="draftMail()" [disabled]="busy()">{{ mailText().trim() ? 'Draft it again' : 'Draft it for me' }}</button>
                  @if (canSend(f)) {
                    <button class="button" type="button" (click)="sendAnswer()" [disabled]="busy() || !mailText().trim()">Send the answer</button>
                    <a class="button button--quiet" [class.is-off]="!mailText().trim()" [attr.aria-disabled]="!mailText().trim()" [href]="mailto(f)" (click)="handOver($event)">Open in your mail app</a>
                  } @else {
                    <a class="button" [class.is-off]="!mailText().trim()" [attr.aria-disabled]="!mailText().trim()" [href]="mailto(f)" (click)="handOver($event)">Open in your mail app</a>
                  }
                </div>
                <p class="field__help">{{ canSend(f)
                  ? 'Send the answer mails it from the site’s own address and records when. Your mail app sends it from your own address, and nothing is recorded here.'
                  : f.content.kind === 'Testimonial'
                    ? 'Your mail app sends it, from your own address; this page does not record that it was sent.'
                    : emailReady() === false
                      ? 'Email is not set up on the server, so your mail app sends it, from your own address; this page does not record that it was sent.'
                      : 'Your mail app sends it, from your own address; this page does not record that it was sent.' }}</p>
                @if (notes()['mail']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
              </section>
            }

            @if (f.content.kind !== 'PrivateNote') {
              <section class="panel">
                <h2 class="panel__title">Reply on the site <em class="note">shown under their words, for everyone</em></h2>
                @if (f.content.reply; as r) { <p class="note">Posted {{ r.at | date: 'd MMM yyyy' }}. Posting again replaces it.</p> }
                @if (f.status === 'Published') {
                  <label class="field"><span class="field__label">Reply <em>up to {{ limits.reply }} characters</em></span>
                    <textarea class="input input--area" rows="4" [value]="replyText()" (input)="replyText.set(asArea($event).value)" [attr.maxlength]="limits.reply"></textarea>
                    @if (draftedBy()) { <span class="field__help">{{ draftLabel(draftedBy()!) }} Edit it before you post.</span> }</label>
                  <div class="actions">
                    <button class="button button--quiet" type="button" (click)="draft()" [disabled]="busy()">Draft a reply</button>
                    <button class="button" type="button" (click)="reply()" [disabled]="busy() || !replyText().trim() || replyText().trim().length > limits.reply || replyText().trim() === (f.content.reply?.text ?? '')">Post the reply</button>
                  </div>
                } @else {
                  <p class="note">A reply can be posted once this is on the site.</p>
                }
                @if (notes()['reply']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
              </section>
            }

            <section class="panel">
              <h2 class="panel__title">Delete</h2>
              <p class="note">Removes this record for good.@if (f.status === 'Published') { To take it off the site and keep it, withdraw it instead. }</p>
              <div class="actions">
                <button class="button button--danger" type="button" (click)="askDelete()" [disabled]="busy()">Delete</button>
              </div>
              @if (notes()['delete']; as n) { <p class="note note--bad" role="status">{{ n.text }}</p> }
            </section>
          </div>

          <aside class="side">
            <section class="panel">
              <h2 class="panel__title">About it</h2>
              <dl class="facts">
                <dt>Author</dt><dd>{{ f.content.authorName }}</dd>
                <dt>Email</dt><dd>{{ f.authorEmail || 'Not given' }}</dd>
                @if (f.content.authorContext) { <dt>Role</dt><dd>{{ f.content.authorContext }}</dd> }
                <dt>About</dt><dd>@if (f.content.workItemId) { <a [routerLink]="['/admin/work', f.content.workItemId]">{{ f.workTitle || 'a piece of work' }}</a> } @else if (f.faceTitle) { {{ f.faceTitle }} } @else { the portfolio }</dd>
                <dt>Arrived by</dt><dd>{{ source(f.source) }}</dd>
                @if (f.conversationId) { <dt>Conversation</dt><dd><a [routerLink]="['/admin/studio/assistant']" [queryParams]="{ conversation: f.conversationId }">Read it</a></dd> }
                <dt>Country</dt><dd>{{ f.country || '—' }}</dd>
                <dt>Came from</dt><dd>{{ f.referrerHost || '—' }}</dd>
                <dt>Page</dt><dd>{{ f.page || '—' }}</dd>
              </dl>
            </section>

            @if (f.content.kind === 'Testimonial') {
              <section class="panel">
                <h2 class="panel__title">Consent to publish</h2>
                @if (f.consentedAt) {
                  <p class="note note--ok">Given {{ f.consentedAt | date: 'd MMM yyyy, HH:mm' }}.</p>
                  @if (f.consentText) { <p class="note">They agreed to: “{{ f.consentText }}”</p> }
                } @else {
                  <p class="note">Not given. Record it when the author’s yes arrives by reply. It is recorded once, dated now, and cannot be moved.</p>
                  <div class="actions">
                    <button class="button button--quiet" type="button" (click)="askConsent()" [disabled]="busy()">Record consent</button>
                  </div>
                }
                @if (notes()['consent']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
              </section>
            }

            <section class="panel">
              <h2 class="panel__title">Auto-check</h2>
              @if (f.screening) {
                <p class="note note--ok">{{ screening(f.screening) }}@if (f.screenedAt) { , {{ f.screenedAt | date: 'd MMM yyyy, HH:mm' }} }.</p>
                @if (f.screeningNote) { <p class="note">{{ f.screeningNote }}</p> }
              } @else {
                <p class="note">Not checked. The AI model reads a waiting item once: it publishes it, turns it down with its reason, or leaves it for you with a note.</p>
                @if (f.status === 'Pending' && !noModel()) {
                  <div class="actions"><button class="button button--quiet" type="button" (click)="screen()" [disabled]="busy()">Check it now</button></div>
                }
              }
              @if (notes()['screen']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
            </section>

            @if (f.authorEmail) {
              <folio-admin-feedback-author-rights [author]="f.authorEmail" heading="This author’s data" (erased)="onErased($event)" />
            }
          </aside>
        </div>
      } @else if (notes()['load']; as n) {
        <p class="note note--bad" role="alert">{{ n.text }} <button class="button button--quiet" type="button" (click)="retry()">Try again</button></p>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .layout { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 1000px) { .layout { grid-template-columns: minmax(0, 2fr) minmax(16rem, 1fr); align-items: start; } }
    .main, .side { display: grid; gap: var(--folio-space-4); }
    .body { margin: 0; white-space: pre-wrap; line-height: 1.6; padding-inline-start: var(--folio-space-3); border-inline-start: 2px solid var(--folio-border); }
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; }
    .panel__title em { font-size: var(--folio-step--1); font-weight: 400; font-style: normal; }
    .is-off { opacity: 0.45; pointer-events: none; }
    .sent { display: grid; gap: var(--folio-space-2); }
  `
})
export class FeedbackDetail {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(FeedbackApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly system = inject(SystemApi);
  readonly people = inject(PeopleNames);
  /** Whether the server can send email itself; null while it is being asked. */
  readonly emailReady = signal<boolean | null>(null);

  readonly label = kindLabel;
  readonly stateOf = statusLabel;
  readonly screening = screeningLabel;
  readonly source = sourceLabel;
  readonly limits = FEEDBACK_LIMITS;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly item = signal<FeedbackAdmin | null>(null);
  readonly busy = signal(false);
  readonly notes = signal<Partial<Record<Section, { text: string; bad: boolean }>>>({});

  readonly rejectReason = signal('');
  readonly withdrawReason = signal('');
  readonly replyText = signal('');
  readonly draftedBy = signal<string | null>(null);
  readonly mailText = signal('');
  readonly mailDraftedBy = signal<string | null>(null);
  /** The answer has gone to the mail app since it was last edited. */
  readonly mailHanded = signal(false);

  readonly needsConsent = computed(() => {
    const f = this.item();
    return !!f && f.content.kind === 'Testimonial' && !f.consentedAt;
  });

  private readonly guard = unsavedGuard(() => {
    const f = this.item();
    return !!this.rejectReason().trim() || !!this.withdrawReason().trim()
      || (!!f && this.replyText().trim() !== (f.content.reply?.text ?? '') && f.status === 'Published')
      || (!!this.mailText().trim() && !this.mailHanded());
  }, 'what you have written here');
  askLeave() { return this.guard.ask(); }

  /** The top bar names this item, not the route's generic title. */
  private readonly crumbs = inject(AdminCrumb);

  constructor() {
    effect(() => this.crumbs.set(this.item() ? 'From ' + this.item()!.content.authorName : null));
    void this.people.load();
    firstValueFrom(this.system.integrations()).then(
      i => this.emailReady.set(i.channels.find(c => c.channel === 'Email')?.configured ?? false),
      () => this.emailReady.set(false));
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
    });
  }

  retry(): void {
    const id = this.id();
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.notes.set({});
    this.item.set(null);
    this.rejectReason.set('');
    this.withdrawReason.set('');
    this.mailText.set('');
    this.mailDraftedBy.set(null);
    this.mailHanded.set(false);
    try {
      const f = await firstValueFrom(this.api.get(id));
      this.item.set(f);
      this.replyText.set(f.content.reply?.text ?? '');
      this.draftedBy.set(null);
    } catch (e) {
      this.say('load', e);
    }
  }

  /** The newest waiting item that is not this one; the list is the API's own order. */
  async nextWaiting(): Promise<void> {
    const portfolioId = this.session.portfolio()?.id;
    if (!portfolioId) return;
    if (!(await this.guard.confirmDiscard())) return;
    this.busy.set(true);
    try {
      const page = await firstValueFrom(this.api.list(portfolioId, 'Pending', 1, 20));
      const next = page.items.find(f => f.content.id !== this.item()?.content.id);
      if (next) {
        this.rejectReason.set('');
        this.withdrawReason.set('');
        this.mailText.set('');
        await this.router.navigate(['/admin/feedback', next.content.id]);
      } else {
        this.notes.update(n => ({ ...n, next: { text: 'Nothing else is waiting.', bad: false } }));
      }
    } catch (e) {
      this.say('next', e);
    } finally {
      this.busy.set(false);
    }
  }

  async askConsent(): Promise<void> {
    const yes = await this.dialog.ask({
      title: 'Record their consent?',
      text: 'Only once their yes has arrived by reply. It is recorded once, dated now, and cannot be moved.',
      yes: 'They agreed'
    });
    if (yes) await this.recordConsent();
  }

  async askDelete(): Promise<void> {
    const published = this.item()?.status === 'Published';
    const yes = await this.dialog.ask({
      title: 'Delete this feedback?',
      text: 'The record goes for good.' + (published ? ' To take it off the site and keep it, withdraw it instead.' : ''),
      yes: 'Delete', danger: true
    });
    if (yes) await this.remove();
  }

  async recordConsent(): Promise<void> {
    await this.act('consent', () => this.api.recordConsent(this.idOf()), 'Consent is recorded.');
  }

  /**
   * The server has no model to screen with (moderation.unavailable, said before anything is
   * read). Not a failure of this item: the queue is a person's, so the button goes and the
   * server's sentence stays as a plain note.
   */
  readonly noModel = signal(false);

  async screen(): Promise<void> {
    await this.run('screen', async () => {
      try {
        const f = await firstValueFrom(this.api.screen(this.idOf()));
        this.item.set(f);
        this.ok('screen', `Checked: ${screeningLabel(f.screening).toLowerCase()}.`);
      } catch (e) {
        const p = e as Partial<ApiProblem>;
        if (p.code !== 'moderation.unavailable' || !/No model is configured/.test(p.detail ?? '')) throw e;
        this.noModel.set(true);
        this.ok('screen', p.detail ?? 'No model is configured to screen feedback; moderate it by hand.');
      }
    });
  }

  async markHandled(): Promise<void> {
    await this.act('decide', () => this.api.handled(this.idOf()), 'Marked handled. Nothing of it is on the site.');
  }

  async reopen(): Promise<void> {
    await this.act('decide', () => this.api.reopen(this.idOf()), 'Reopened. It is waiting again.');
  }

  /** The site sends it only for a note or a question with an address, and only with email set up. */
  canSend(f: FeedbackAdmin): boolean {
    return this.emailReady() === true && !!f.authorEmail && f.content.kind !== 'Testimonial';
  }

  async sendAnswer(): Promise<void> {
    const body = this.mailText().trim();
    if (!body) return;
    await this.act('mail', () => this.api.answer(this.idOf(), body), 'Queued. The site mails it in a moment and records it as answered.');
    if (!this.notes()['mail']?.bad) { this.mailText.set(''); this.mailDraftedBy.set(null); this.mailHanded.set(false); }
  }

  async approve(): Promise<void> {
    await this.act('decide', () => this.api.moderate(this.idOf(), { approve: true, rejectionReason: null }), 'Approved and on the site.');
  }

  async reject(done: string): Promise<void> {
    const reason = this.rejectReason().trim();
    if (!reason) return;
    await this.act('decide', () => this.api.moderate(this.idOf(), { approve: false, rejectionReason: reason }), done);
    if (!this.notes()['decide']?.bad) this.rejectReason.set('');
  }

  async withdraw(): Promise<void> {
    const reason = this.withdrawReason().trim();
    if (!reason) return;
    await this.act('decide', () => this.api.withdraw(this.idOf(), reason), 'Withdrawn from the site.');
    if (!this.notes()['decide']?.bad) this.withdrawReason.set('');
  }

  async draft(): Promise<void> {
    await this.run('reply', async () => {
      const d = await firstValueFrom(this.api.replyDraft(this.idOf()));
      this.replyText.set(d.text);
      this.draftedBy.set(d.draftedBy);
    });
  }

  async draftMail(): Promise<void> {
    await this.run('mail', async () => {
      const d = await firstValueFrom(this.api.replyDraft(this.idOf()));
      this.mailText.set(d.text);
      this.mailDraftedBy.set(d.draftedBy);
      this.mailHanded.set(false);
    });
  }

  /** The owner's mail app, addressed and filled in; the subject names what they wrote about. */
  mailto(f: FeedbackAdmin): string {
    const subject = f.workTitle ? `Your note about ${f.workTitle}` : 'Your note on my portfolio';
    return `mailto:${encodeURIComponent(f.authorEmail ?? '')}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(this.mailText().trim())}`;
  }

  handOver(e: Event): void {
    if (!this.mailText().trim()) { e.preventDefault(); return; }
    this.mailHanded.set(true);
    this.ok('mail', 'Handed to your mail app. Send it from there.');
  }

  /** "you", a colleague's name, or "another account". */
  decider(id: string): string {
    const who = this.people.name(id);
    return who === 'You' || who === 'Another account' ? who.toLowerCase() : who;
  }

  draftLabel(by: string): string {
    return by === 'model' ? 'Drafted by the AI model.' : by === 'template' ? 'Started from a template.' : 'Drafted for you.';
  }

  async reply(): Promise<void> {
    const text = this.replyText().trim();
    if (!text) return;
    await this.act('reply', () => this.api.reply(this.idOf(), text), 'The reply is posted.');
  }

  async remove(): Promise<void> {
    await this.run('delete', async () => {
      await firstValueFrom(this.api.delete(this.idOf()));
      this.rejectReason.set('');
      this.withdrawReason.set('');
      this.mailText.set('');
      this.replyText.set(this.item()?.content.reply?.text ?? '');
      await this.router.navigate(['/admin/feedback']);
    });
  }

  onErased(n: number): void {
    if (n > 0) void this.router.navigate(['/admin/feedback']);
  }

  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private idOf(): string { return this.item()!.content.id; }

  /** A 204 write, then the record read again so the screen shows what was stored. */
  private async act(section: Section, call: () => Observable<void>, done: string): Promise<void> {
    await this.run(section, async () => {
      await firstValueFrom(call());
      const f = await firstValueFrom(this.api.get(this.idOf()));
      this.item.set(f);
      if (section === 'reply') this.replyText.set(f.content.reply?.text ?? '');
      this.ok(section, done);
    });
  }

  private async run(section: Section, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.notes.set({});
    try { await work(); } catch (e) { this.say(section, e); } finally { this.busy.set(false); }
  }

  private ok(section: Section, text: string): void { this.notes.update(n => ({ ...n, [section]: { text, bad: false } })); }
  private say(section: Section, e: unknown): void {
    const p = e as Partial<ApiProblem>;
    this.notes.update(n => ({ ...n, [section]: { text: p.detail || p.title || 'That did not go through.', bad: true } }));
  }
}
