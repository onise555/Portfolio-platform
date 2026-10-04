import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AudienceApi } from './audience-api';
import { RemoteState, remote } from './remote';
import { WorkNames } from './work-names';

const LENSES = ['Recruiter', 'Engineer', 'Client'] as const;

/**
 * One share link: its facts, the parts that can still be changed (label, lens, expiry, intro,
 * the pieces put first, headline and bio), the way to revoke or delete it, and every time it
 * was opened - when, from which country, from which site, through which lens, and which piece
 * the reader went on to.
 */
@Component({
  selector: 'folio-admin-share-link-detail',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, RemoteState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/share-links">Back to the links</a></p>
      @let r = link.value();
      @switch (r.state) {
        @case ('ready') {
          @let l = r.value;
          <header class="screen__head">
            <div>
              <h1 class="screen__title">{{ l.label }}</h1>
              <p class="screen__lead">Made {{ l.createdAt | date: 'd MMM yyyy' }}, opened {{ l.viewCount }} {{ l.viewCount === 1 ? 'time' : 'times' }}@if (l.lastViewedAt) {, last on {{ l.lastViewedAt | date: 'd MMM yyyy' }}}.</p>
            </div>
            @if (l.revokedAt) { <span class="state">revoked {{ l.revokedAt | date: 'd MMM yyyy' }}</span> }
            @else if (l.isActive) { <span class="state state--published">active</span> }
            @else { <span class="state">expired</span> }
          </header>

          <section class="panel">
            <dl class="facts">
              <dt>Reach</dt><dd>{{ l.includesDrafts ? 'Drafts included' : 'Published pieces only' }}@if (l.scopedTo) {, only {{ names.title(l.scopedTo) || 'one piece' }}}@if (l.focus) {, leaning to one discipline}</dd>
              @if (l.privateNote) { <dt>Private note</dt><dd>{{ l.privateNote }}</dd> }
            </dl>
            <div class="actions">
              @if (l.isActive) { <button class="button button--quiet" type="button" (click)="revoke()" [disabled]="busy()">Revoke</button> }
              <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">{{ confirming() ? 'Delete for good' : 'Delete' }}</button>
              @if (actionNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </section>

          <form class="panel" [formGroup]="form" (ngSubmit)="save()" novalidate>
            <h2 class="panel__title">What can still change</h2>
            <div class="row row--3">
              <label class="field"><span class="field__label">Label</span><input class="input" formControlName="label" required /></label>
              <label class="field">
                <span class="field__label">Lens</span>
                <select class="input" formControlName="lens">@for (x of lenses; track x) { <option [value]="x">{{ x }}</option> }</select>
              </label>
              <label class="field"><span class="field__label">Expires</span><input class="input" type="date" formControlName="expiresOn" required /></label>
            </div>
            <label class="field"><span class="field__label">Intro</span><textarea class="input input--area" formControlName="introMessage" rows="3"></textarea></label>
            <p class="note">Put first:</p>
            <div class="choices">
              @for (w of names.items(); track w.id) {
                <label class="check"><input type="checkbox" [checked]="highlighted().has(w.id)" (change)="toggle(w.id)" /> {{ w.title }}</label>
              }
            </div>
            <div class="row row--2">
              <label class="field"><span class="field__label">Headline</span><input class="input" formControlName="headline" /></label>
              <label class="field"><span class="field__label">Bio</span><textarea class="input input--area" formControlName="bio" rows="3"></textarea></label>
            </div>
            <div class="actions">
              <button class="button" type="submit" [disabled]="form.invalid || busy()">Save</button>
              @if (saveNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </form>

          <section class="panel">
            <h2 class="panel__title">Opened</h2>
            @let vr = views.value();
            @switch (vr.state) {
              @case ('ready') {
                @if (vr.value.length) {
                  <table class="table">
                    <thead><tr><th>When</th><th>Country</th><th>From</th><th>Lens</th><th>Went on to</th></tr></thead>
                    <tbody>
                      @for (v of vr.value; track $index) {
                        <tr>
                          <td>{{ v.openedAt | date: 'd MMM yyyy, HH:mm' }}</td>
                          <td>{{ v.country || '—' }}</td>
                          <td>{{ v.referrerHost || 'direct' }}</td>
                          <td>{{ v.lens }}</td>
                          <td>@if (v.workSlug) { {{ names.bySlug().get(v.workSlug)?.title || v.workSlug }} } @else { — }</td>
                        </tr>
                      }
                    </tbody>
                  </table>
                } @else { <p class="empty">Not opened yet.</p> }
              }
              @case ('error') { <folio-remote-state [problem]="vr.problem" (retry)="views.reload()" /> }
              @default { <folio-remote-state /> }
            }
          </section>
        }
        @case ('error') { <folio-remote-state [problem]="r.problem" (retry)="link.reload()" /> }
        @default { <folio-remote-state /> }
      }
    </div>
  `,
  styles: `
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; }
    .choices { display: grid; grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr)); }
    .check { min-block-size: 44px; }
    .button { min-block-size: 44px; }
    .button:focus-visible, .input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class ShareLinkDetail {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(AudienceApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly names = inject(WorkNames);

  readonly lenses = LENSES;
  private readonly id = toSignal(this.route.paramMap.pipe(map(p => p.get('id'))), { initialValue: null });
  readonly link = remote(() => this.id(), id => (id ? this.api.shareLink(id) : null));
  readonly views = remote(() => this.id(), id => (id ? this.api.shareLinkViews(id) : null));

  readonly form = this.fb.group({
    label: ['', Validators.required],
    lens: ['Recruiter' as string],
    expiresOn: ['', Validators.required],
    introMessage: [''],
    headline: [''],
    bio: ['']
  });
  readonly highlighted = signal(new Set<string>());
  readonly busy = signal(false);
  readonly confirming = signal(false);
  readonly saveNote = signal<{ text: string; bad: boolean } | null>(null);
  readonly actionNote = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    effect(() => {
      const r = this.link.value();
      if (r.state !== 'ready') return;
      const l = r.value;
      this.form.reset({ label: l.label, lens: l.lens, expiresOn: l.expiresAt.slice(0, 10), introMessage: l.introMessage ?? '', headline: l.headline ?? '', bio: l.bio ?? '' });
      this.highlighted.set(new Set(l.highlighted));
    });
  }

  toggle(id: string): void {
    this.highlighted.update(s => { const next = new Set(s); if (next.has(id)) next.delete(id); else next.add(id); return next; });
  }

  async save(): Promise<void> {
    const id = this.id(); if (!id) return;
    const v = this.form.getRawValue();
    this.busy.set(true); this.saveNote.set(null);
    try {
      await firstValueFrom(this.api.updateShareLink(id, {
        label: v.label.trim(), lens: v.lens,
        expiresAt: new Date(v.expiresOn + 'T23:59:59').toISOString(),
        introMessage: v.introMessage.trim() || null,
        highlightedWorkItems: [...this.highlighted()],
        headline: v.headline.trim() || null,
        bio: v.bio.trim() || null
      }));
      this.saveNote.set({ text: 'Saved.', bad: false });
      this.link.reload();
    } catch (e) { this.saveNote.set(this.fail(e)); } finally { this.busy.set(false); }
  }

  async revoke(): Promise<void> {
    const id = this.id(); if (!id) return;
    this.busy.set(true); this.actionNote.set(null);
    try { await firstValueFrom(this.api.revokeShareLink(id)); this.actionNote.set({ text: 'Revoked. The address no longer opens.', bad: false }); this.link.reload(); }
    catch (e) { this.actionNote.set(this.fail(e)); } finally { this.busy.set(false); }
  }

  async remove(): Promise<void> {
    const id = this.id(); if (!id) return;
    if (!this.confirming()) { this.confirming.set(true); this.actionNote.set({ text: 'Once more to delete the link and its views; it cannot be brought back.', bad: false }); return; }
    this.busy.set(true); this.actionNote.set(null);
    try { await firstValueFrom(this.api.deleteShareLink(id)); await this.router.navigate(['/admin/share-links']); }
    catch (e) { this.actionNote.set(this.fail(e)); this.confirming.set(false); } finally { this.busy.set(false); }
  }

  private fail(e: unknown): { text: string; bad: boolean } { const p = e as ApiProblem; return { text: p.detail || p.title, bad: true }; }
}
