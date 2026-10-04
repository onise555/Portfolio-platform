import { Injectable, computed, inject } from '@angular/core';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { remote } from './remote';

/**
 * Every piece's title and slug by id, asked once and kept, so a feedback row, a share link or
 * a visitor's path can name the piece it is about without a request per row.
 */
@Injectable({ providedIn: 'root' })
export class WorkNames {
  private readonly api = inject(AdminApi);
  private readonly session = inject(AdminSession);

  private readonly page = remote(() => this.session.portfolio()?.id, id => (id ? this.api.work(id, 1, 200) : null));

  readonly items = computed<WorkItemSummary[]>(() => { const p = this.page.value(); return p.state === 'ready' ? p.value.items : []; });
  readonly byId = computed(() => new Map(this.items().map(w => [w.id, w])));
  readonly bySlug = computed(() => new Map(this.items().map(w => [w.slug, w])));

  title(id: string | null | undefined): string | null {
    return id ? this.byId().get(id)?.title ?? null : null;
  }
}
