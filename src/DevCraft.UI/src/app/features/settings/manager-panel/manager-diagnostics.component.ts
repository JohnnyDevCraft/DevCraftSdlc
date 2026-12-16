import { Component, DestroyRef, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { ApiService, errorMessage } from '../../../core/api.service';
import { DialogService } from '../../../core/dialog.service';
import { EventsService } from '../../../core/events.service';
import { ManagerCompleteness, ManagerHeldItem, ManagerHeldPage, ManagerHeldQuery, ManagerRecordRef } from '../../../core/models';

const MANAGER_EVENT_KIND = 'manager';
const PAGE_SIZE = 25;

/**
 * Completeness, the held list and the recovery actions of the DevCraft Manager panel (WI-151 TASK-106, R19 to R22). The held
 * list is paged and searchable and each retry is confirmed once; the records Manager is missing are looked up only when the
 * operator asks, because that reads Manager's own data. Everything shown arrives redacted from the service.
 */
@Component({
  selector: 'dc-manager-diagnostics',
  imports: [DatePipe],
  template: `
    <section class="manager-diagnostics" data-manager-diagnostics>
      @if (error()) {
        <p class="error-text small" role="alert" data-diagnostics-error>{{ error() }}</p>
      }

      @if (completeness(); as c) {
        <h3 class="label accent">Completeness</h3>
        <table class="table small" data-completeness>
          <thead>
            <tr><th>Type or Project</th><th>On Manager</th><th>Pending</th><th>Held</th><th>Kept here</th></tr>
          </thead>
          <tbody>
            @for (row of c.types; track row.entityType) {
              <tr><td>{{ row.name }}</td><td>{{ row.acknowledged }}</td><td>{{ row.pending }}</td><td>{{ row.held }}</td><td>{{ row.excluded }}</td></tr>
            }
            @for (row of c.projects; track row.projectId ?? 'none') {
              <tr><td>{{ row.name }}</td><td>{{ row.acknowledged }}</td><td>{{ row.pending }}</td><td>{{ row.held }}</td><td>{{ row.excluded }}</td></tr>
            }
          </tbody>
        </table>
      }

      <h3 class="label accent">Held records</h3>
      <div class="actions left">
        <input name="heldSearch" placeholder="Name, Project or ID" [value]="search()" (input)="search.set(text($event))" (keydown.enter)="find()" />
        <button type="button" class="btn ghost small" data-held-search-go (click)="find()">Search</button>
        <button type="button" class="btn ghost small" data-held-retry-all (click)="retryAll()" [disabled]="!page()?.items?.length">Retry all</button>
      </div>
      @if (page(); as p) {
        <p class="muted small" data-held-total>{{ p.total ?? p.items.length }} held{{ p.total === null ? ' matching' : '' }} · page {{ cursors().length }}</p>
        <ul class="plain small">
          @for (h of p.items; track h.entityType + h.sourceId) {
            <li data-held-item>
              {{ h.entityType }} <strong>{{ h.displayName ?? h.sourceId }}</strong>
              <span class="muted">({{ h.projectName ?? 'no single Project' }})</span>:
              <span class="warn-text">{{ h.reason }}</span>
              <span class="muted">[{{ h.holdKind }}, {{ h.holdAttempts }} attempts@if (h.nextAttemptAt) {, next {{ h.nextAttemptAt | date: 'short' }}}]</span>
              <button type="button" class="btn ghost small" data-held-retry (click)="retry(h)">Retry</button>
              @if (h.projectId) {
                <button type="button" class="btn ghost small" data-held-retry-project (click)="retryProject(h)">Retry Project</button>
              }
            </li>
          } @empty {
            <li class="muted">No held records match.</li>
          }
        </ul>
        <div class="actions left">
          @if (cursors().length > 1) {
            <button type="button" class="btn ghost small" data-held-first (click)="first()">First page</button>
          }
          @if (p.nextCursor) {
            <button type="button" class="btn ghost small" data-held-next (click)="next(p.nextCursor)">Next page</button>
          }
        </div>
      }

      <h3 class="label accent">Records Manager is missing</h3>
      <div class="actions left">
        <button type="button" class="btn ghost small" data-resend-find (click)="findMissing()">Check Manager's inventory</button>
        @if (missing(); as m) {
          <span class="small" data-resend-count>{{ m.length }} missing</span>
          <button type="button" class="btn ghost small" data-resend-go (click)="resendMissing(m)" [disabled]="m.length === 0">Resend</button>
        }
      </div>
      @if (missingReason()) {
        <p class="muted small" data-resend-reason>{{ missingReason() }}</p>
      }
      @if (notice()) {
        <p class="accent small" role="status" data-diagnostics-notice>{{ notice() }}</p>
      }
    </section>
  `,
})
export class ManagerDiagnosticsComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);
  private readonly events = inject(EventsService);

  protected readonly completeness = signal<ManagerCompleteness | null>(null);
  protected readonly page = signal<ManagerHeldPage | null>(null);
  protected readonly cursors = signal<(string | undefined)[]>([undefined]);
  protected readonly search = signal('');
  protected readonly missing = signal<ManagerRecordRef[] | null>(null);
  protected readonly missingReason = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  private query: ManagerHeldQuery = { pageSize: PAGE_SIZE };

  constructor() {
    void this.refresh();
    this.events.messages
      .pipe(
        filter((e) => e.kind === MANAGER_EVENT_KIND),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.refresh());
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected async find(): Promise<void> {
    this.query = { pageSize: PAGE_SIZE, text: this.search().trim() || undefined };
    this.cursors.set([undefined]);
    await this.loadPage();
  }

  protected async next(cursor: string): Promise<void> {
    this.cursors.update((all) => [...all, cursor]);
    await this.loadPage();
  }

  protected async first(): Promise<void> {
    this.cursors.set([undefined]);
    await this.loadPage();
  }

  protected async retry(item: ManagerHeldItem): Promise<void> {
    await this.act(`Retry ${item.entityType} ${item.displayName ?? item.sourceId}?`, () =>
      this.api.retryManagerHeld({ scope: 'Record', entityType: item.entityType, sourceId: item.sourceId }),
    );
  }

  protected async retryProject(item: ManagerHeldItem): Promise<void> {
    await this.act(`Retry every held record of ${item.projectName ?? item.projectId}?`, () =>
      this.api.retryManagerHeld({ scope: 'Project', projectId: item.projectId! }),
    );
  }

  protected async retryAll(): Promise<void> {
    await this.act('Retry all held records?', () => this.api.retryManagerHeld({ scope: 'All' }));
  }

  protected async findMissing(): Promise<void> {
    try {
      const view = await this.api.managerResendCandidates();
      this.missing.set(view.available ? view.candidates : null);
      this.missingReason.set(view.available ? null : view.reason);
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async resendMissing(records: ManagerRecordRef[]): Promise<void> {
    // Getting the candidates again asks Manager (an ask-first read), so keep them unless the resend went through.
    if (await this.act(`Resend ${records.length} records Manager is missing?`, () => this.api.resendManager({ records }))) {
      this.missing.set(null);
    }
  }

  /** Confirms once, then calls; true only when the call succeeded (declining or a failed call returns false). */
  private async act(question: string, call: () => Promise<{ changed: number }>): Promise<boolean> {
    if (!(await this.dialogs.confirm(question, { confirmLabel: 'Yes' }))) return false;
    try {
      const result = await call();
      this.notice.set(`${result.changed} records will be sent in the next sync.`);
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
      return false;
    }
    await this.refresh();
    return true;
  }

  private async refresh(): Promise<void> {
    await Promise.all([this.loadPage(), this.loadCompleteness()]);
  }

  private async loadPage(): Promise<void> {
    try {
      const cursors = this.cursors();
      this.page.set(await this.api.managerHeld({ ...this.query, cursor: cursors[cursors.length - 1] }));
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  private async loadCompleteness(): Promise<void> {
    try {
      this.completeness.set(await this.api.managerCompleteness());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
