import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable, firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { FeedbackAuthorRights } from './feedback-author-rights';
import { FEEDBACK_LIMITS, FeedbackAdmin, FeedbackApi, kindLabel } from './feedback-api';
import { AdminSession } from '../admin-session';

type Section = 'load' | 'consent' | 'screen' | 'decide' | 'withdraw' | 'reply' | 'delete';

/**
 * One piece of feedback, read in full, with everything that can be decided about it.
 *
 * What the screen offers follows the record's state, because the domain allows each decision
 * from one state only: a pending item can be screened (once), approved or rejected with a
 * reason; a published one can be replied to or withdrawn with a reason; consent can be
 * recorded once, for the yes that arrived by email afterwards. A testimonial cannot be
 * approved before its author consents, and the screen says so beside the button rather than
 * waiting for the refusal. After every decision the record is read again, so what is shown
 * is what was stored. Deletion and erasure ask twice; withdrawal keeps the record, deletion
 * does not.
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
              <span class="state" [class.state--published]="f.status === 'Published'">{{ f.status }}</span>
              {{ label(f.content.kind) }} · received {{ f.content.submittedAt | date: 'd MMM yyyy, HH:mm' }}
            </p>
          }
        </div>
        <a class="button button--quiet" routerLink="/admin/feedback">All feedback</a>
      </header>

      @if (item(); as f) {
        <section class="panel">
          <h2 class="panel__title">What they wrote</h2>
          <blockquote class="body">{{ f.content.body }}</blockquote>
          <dl class="facts">
            <dt>Author</dt><dd>{{ f.content.authorName }}</dd>
            <dt>Email</dt><dd>{{ f.authorEmail || '—' }}</dd>
            <dt>Role or context</dt><dd>{{ f.content.authorContext || '—' }}</dd>
            <dt>Rating</dt><dd>{{ f.content.rating != null ? f.content.rating + ' of 5' : '—' }}</dd>
            <dt>About</dt><dd>@if (f.content.workItemId) { <a [routerLink]="['/admin/work', f.content.workItemId]">{{ f.workTitle || 'a piece of work' }}</a> } @else { the portfolio }</dd>
          </dl>
        </section>

        <section class="panel">
          <h2 class="panel__title">Where it came from</h2>
          <dl class="facts">
            <dt>Arrived by</dt><dd>{{ sourceLabel(f.source) }}</dd>
            <dt>Country</dt><dd>{{ f.country || '—' }}</dd>
            <dt>Referred by</dt><dd>{{ f.referrerHost || '—' }}</dd>
            <dt>Page on this site</dt><dd>{{ f.page || '—' }}</dd>
          </dl>
        </section>

        <section class="panel">
          <h2 class="panel__title">Consent to publish</h2>
          @if (f.consentedAt) {
            <p class="note note--ok">Given {{ f.consentedAt | date: 'd MMM yyyy, HH:mm' }}.</p>
            @if (f.consentText) { <p class="note">They agreed to: “{{ f.consentText }}”</p> }
          } @else {
            <p class="note">Not given. Record it when the author’s yes arrives by reply. It is recorded once, dated now, and cannot be moved.</p>
            <div class="actions">
              @if (confirmConsent()) {
                <button class="button" type="button" (click)="recordConsent()" [disabled]="busy()">Yes, they agreed</button>
                <button class="button button--quiet" type="button" (click)="confirmConsent.set(false)">Not yet</button>
              } @else {
                <button class="button button--quiet" type="button" (click)="confirmConsent.set(true)" [disabled]="busy()">Record consent</button>
              }
            </div>
          }
          @if (notes()['consent']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>

        <section class="panel">
          <h2 class="panel__title">Screening</h2>
          @if (f.screening) {
            <p class="note note--ok">{{ f.screening }}@if (f.screenedAt) { , {{ f.screenedAt | date: 'd MMM yyyy, HH:mm' }} }.</p>
            @if (f.screeningNote) { <p class="note">{{ f.screeningNote }}</p> }
          } @else {
            <p class="note">Not screened. The model reads a pending item once: it publishes, rejects with its reason, or leaves it for you with a note.</p>
            @if (f.status === 'Pending') {
              <div class="actions"><button class="button button--quiet" type="button" (click)="screen()" [disabled]="busy()">Screen it</button></div>
            }
          }
          @if (notes()['screen']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>

        <section class="panel">
          <h2 class="panel__title">Decision</h2>
          @switch (f.status) {
            @case ('Pending') {
              <div class="actions">
                <button class="button" type="button" (click)="approve()" [disabled]="busy() || needsConsent()">Approve and publish</button>
                @if (needsConsent()) { <span class="note">A testimonial is published only after its author consents.</span> }
              </div>
              <label class="field"><span class="field__label">Reason for rejecting <em>kept with the record; required</em></span>
                <textarea class="input input--area" rows="2" [value]="rejectReason()" (input)="rejectReason.set(asArea($event).value)"></textarea></label>
              <div class="actions"><button class="button button--quiet" type="button" (click)="reject()" [disabled]="busy() || !rejectReason().trim()">Reject</button></div>
            }
            @case ('Published') {
              <p class="note">On the site. Withdrawing takes it off and keeps the record with your reason.</p>
              <label class="field"><span class="field__label">Reason for withdrawing <em>required</em></span>
                <textarea class="input input--area" rows="2" [value]="withdrawReason()" (input)="withdrawReason.set(asArea($event).value)"></textarea></label>
              <div class="actions"><button class="button button--quiet" type="button" (click)="withdraw()" [disabled]="busy() || !withdrawReason().trim()">Withdraw from the site</button></div>
            }
            @default {
              <p class="note">{{ f.withdrawn ? 'Withdrawn from the site after it was published' : f.status }}.@if (f.rejectionReason) { Reason: {{ f.rejectionReason }} }</p>
            }
          }
          @if (f.publishedAt || f.moderatedAt) {
            <dl class="facts">
              @if (f.publishedAt) { <dt>Published</dt><dd>{{ f.publishedAt | date: 'd MMM yyyy, HH:mm' }}</dd> }
              @if (f.moderatedAt) { <dt>Decided</dt><dd>{{ f.moderatedAt | date: 'd MMM yyyy, HH:mm' }}@if (f.moderatedBy) { , {{ moderator(f.moderatedBy) }} }</dd> }
            </dl>
          }
          @if (notes()['decide']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>

        <section class="panel">
          <h2 class="panel__title">Your reply <em class="note">shown under the quote on the site</em></h2>
          @if (f.content.reply; as r) { <p class="note">Posted {{ r.at | date: 'd MMM yyyy' }}. Posting again replaces it.</p> }
          @if (f.status === 'Published') {
            <label class="field"><span class="field__label">Reply <em>up to {{ limits.reply }} characters</em></span>
              <textarea class="input input--area" rows="4" [value]="replyText()" (input)="replyText.set(asArea($event).value)" [maxLength]="limits.reply"></textarea>
              @if (draftedBy()) { <span class="field__help">Drafted by {{ draftedBy() }}. Edit it before you post.</span> }</label>
            <div class="actions">
              <button class="button button--quiet" type="button" (click)="draft()" [disabled]="busy()">Draft a reply</button>
              <button class="button" type="button" (click)="reply()" [disabled]="busy() || !replyText().trim() || replyText().trim().length > limits.reply">Post the reply</button>
            </div>
          } @else {
            <p class="note">A reply can be posted once this is published.</p>
          }
          @if (notes()['reply']; as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        </section>

        <section class="panel">
          <h2 class="panel__title">Delete</h2>
          <p class="note">Removes this record for good. To take it off the site and keep it, withdraw it instead.</p>
          <div class="actions">
            @if (confirmDelete()) {
              <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">Yes, delete it</button>
              <button class="button button--quiet" type="button" (click)="confirmDelete.set(false)">Keep it</button>
            } @else {
              <button class="button button--danger" type="button" (click)="confirmDelete.set(true)" [disabled]="busy()">Delete</button>
            }
          </div>
          @if (notes()['delete']; as n) { <p class="note note--bad" role="status">{{ n.text }}</p> }
        </section>

        <folio-admin-feedback-author-rights [author]="f.authorEmail" heading="This author’s data" (erased)="onErased($event)" />
      } @else if (notes()['load']; as n) {
        <p class="note note--bad" role="status">{{ n.text }}</p>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .body { margin: 0; white-space: pre-wrap; line-height: 1.6; padding-inline-start: var(--folio-space-3); border-inline-start: 2px solid var(--folio-border); }
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; }
    .panel__title em { font-size: var(--folio-step--1); font-weight: 400; font-style: normal; }
  `
})
export class FeedbackDetail {
  private readonly api = inject(FeedbackApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly label = kindLabel;
  readonly limits = FEEDBACK_LIMITS;

  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null as string | null });
  readonly item = signal<FeedbackAdmin | null>(null);
  readonly busy = signal(false);
  readonly notes = signal<Partial<Record<Section, { text: string; bad: boolean }>>>({});

  readonly rejectReason = signal('');
  readonly withdrawReason = signal('');
  readonly replyText = signal('');
  readonly draftedBy = signal<string | null>(null);
  readonly confirmDelete = signal(false);
  readonly confirmConsent = signal(false);

  readonly needsConsent = computed(() => {
    const f = this.item();
    return !!f && f.content.kind === 'Testimonial' && !f.consentedAt;
  });

  constructor() {
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
    });
  }

  private async load(id: string): Promise<void> {
    try {
      const f = await firstValueFrom(this.api.get(id));
      this.item.set(f);
      this.replyText.set(f.content.reply?.text ?? '');
      this.draftedBy.set(null);
    } catch (e) {
      this.say('load', e);
    }
  }

  async recordConsent(): Promise<void> {
    await this.act('consent', () => this.api.recordConsent(this.idOf()), 'Consent is recorded.');
    this.confirmConsent.set(false);
  }

  async screen(): Promise<void> {
    await this.run('screen', async () => {
      const f = await firstValueFrom(this.api.screen(this.idOf()));
      this.item.set(f);
      this.ok('screen', `Screened: ${f.screening ?? 'no verdict'}.`);
    });
  }

  async approve(): Promise<void> {
    await this.act('decide', () => this.api.moderate(this.idOf(), { approve: true, rejectionReason: null }), 'Approved and on the site.');
  }

  async reject(): Promise<void> {
    const reason = this.rejectReason().trim();
    if (!reason) return;
    await this.act('decide', () => this.api.moderate(this.idOf(), { approve: false, rejectionReason: reason }), 'Rejected.');
    this.rejectReason.set('');
  }

  async withdraw(): Promise<void> {
    const reason = this.withdrawReason().trim();
    if (!reason) return;
    await this.act('decide', () => this.api.withdraw(this.idOf(), reason), 'Withdrawn from the site.');
    this.withdrawReason.set('');
  }

  async draft(): Promise<void> {
    await this.run('reply', async () => {
      const d = await firstValueFrom(this.api.replyDraft(this.idOf()));
      this.replyText.set(d.text);
      this.draftedBy.set(d.draftedBy);
    });
  }

  async reply(): Promise<void> {
    const text = this.replyText().trim();
    if (!text) return;
    await this.act('reply', () => this.api.reply(this.idOf(), text), 'The reply is posted.');
  }

  async remove(): Promise<void> {
    await this.run('delete', async () => {
      await firstValueFrom(this.api.delete(this.idOf()));
      await this.router.navigate(['/admin/feedback']);
    });
  }

  onErased(count: number): void {
    if (count > 0) void this.router.navigate(['/admin/feedback']);
  }

  /** Who decided: you, or another account on this installation (the API names an id, not a person). */
  moderator(id: string): string {
    return id === this.session.user()?.userId ? 'by you' : 'by another account';
  }

  sourceLabel(source: string): string {
    return source === 'Visitor' ? 'The form on the site'
      : source === 'Assistant' ? 'The assistant, passing on a conversation'
      : source === 'Imported' ? 'Imported by you'
      : source;
  }

  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }

  private idOf(): string { return this.item()!.content.id; }

  /** A 204 write, then the record read again so the screen shows what was stored. */
  private async act(section: Section, call: () => Observable<void>, done: string): Promise<void> {
    await this.run(section, async () => {
      await firstValueFrom(call());
      const f = await firstValueFrom(this.api.get(this.idOf()));
      this.item.set(f);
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
