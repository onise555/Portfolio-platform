import { Directive, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminApi, Discipline, PortfolioAdmin } from '../admin-api';
import { AdminSession } from '../admin-session';
import { HistoryApi } from './history-api';
import { ListEditor, Row } from './list-editor';

/**
 * A history list that belongs to the portfolio. The list is read from the portfolio the owner
 * is editing, since the API has no read route per list, and the practices every row can be
 * filed under are read beside it.
 */
@Directive()
export abstract class PortfolioListEditor<D, R extends Row> extends ListEditor<D, R> {
  protected readonly session = inject(AdminSession);
  protected readonly admin = inject(AdminApi);
  protected readonly history = inject(HistoryApi);

  readonly disciplines = signal<Discipline[]>([]);

  /** Which list of the portfolio's content this screen edits. */
  protected abstract pick(content: PortfolioAdmin['content']): D[];

  protected source(): string | null | undefined {
    return this.session.portfolio()?.id;
  }

  protected async fetch(portfolioId: string): Promise<D[]> {
    const admin = await firstValueFrom(this.admin.portfolio(portfolioId));
    return this.pick(admin.content);
  }

  protected override async prepare(): Promise<void> {
    this.disciplines.set(await firstValueFrom(this.admin.disciplines()));
  }
}
