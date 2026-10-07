import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** The tone a status is drawn in; each is a `.state--*` pill in admin.css (neutral is the plain pill). */
export type StatusTone = 'published' | 'draft' | 'scheduled' | 'archived' | 'ok' | 'warn' | 'bad' | 'neutral';

/** The tone of the states the API speaks; anything else is neutral. */
const TONES: Record<string, StatusTone> = {
  published: 'published', live: 'published', active: 'ok', ready: 'ok', done: 'ok', connected: 'ok', approved: 'ok', handled: 'ok',
  draft: 'draft', scheduled: 'scheduled',
  archived: 'archived', revoked: 'archived', expired: 'archived', disabled: 'archived',
  pending: 'warn', waiting: 'warn', held: 'warn',
  failed: 'bad', rejected: 'bad', locked: 'bad', error: 'bad'
};

/**
 * A status pill with its dot: published green, draft faint, scheduled in the accent, archived
 * hollow, waiting orange, failed red. Give it the API's own state and it picks the tone and says
 * the state; `tone` and `label` say otherwise outright.
 *
 * ```html
 * <folio-admin-status [state]="w.state" />
 * <folio-admin-status tone="warn" label="2 waiting" />
 * ```
 */
@Component({
  selector: 'folio-admin-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../../admin.css',
  template: `<span [class]="'state state--' + resolved()">{{ label() ?? state() }}</span>`,
  styles: `:host { display: inline-flex; vertical-align: middle; }`
})
export class StatusBadge {
  readonly state = input<string | null>(null);
  readonly tone = input<StatusTone | null>(null);
  readonly label = input<string | null>(null);

  readonly resolved = computed<StatusTone>(() => this.tone() ?? TONES[(this.state() ?? '').trim().toLowerCase()] ?? 'neutral');
}
