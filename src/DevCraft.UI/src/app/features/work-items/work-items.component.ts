import { Component, DestroyRef, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime, filter } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { EventsService } from '../../core/events.service';
import { WorkItemSummary } from '../../core/models';
import { ImportFromUrlModalComponent } from './import-from-url-modal.component';
import { AiAssistButtonComponent } from '../../shared/ai-assist-button.component';

@Component({
  selector: 'dc-work-items',
  imports: [RouterLink, DatePipe, ImportFromUrlModalComponent, AiAssistButtonComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Intake</p>
        <h1>Work Items</h1>
      </div>
      <span class="spacer"></span>
      <a class="btn primary small" routerLink="/work-items/new">New Work Item</a>
      <button type="button" class="btn ghost small" (click)="importing.set(true)">Import from URL</button>
      <button type="button" class="btn ghost small" data-refresh [disabled]="refreshing()" (click)="refresh()">{{ refreshing() ? 'Refreshing…' : 'Refresh' }}</button>
    </header>
    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }
    @if (importing()) {
      <dc-import-from-url-modal (closed)="importing.set(false)" />
    }
    <section class="panel">
      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th class="nowrap shrink">Number</th>
              <th>Name</th>
              <th class="shrink">System</th>
              <th class="shrink">Status</th>
              <th class="shrink">Automation</th>
              <th class="right shrink">Features</th>
              <th class="shrink">Created</th>
              <th class="right shrink"><span class="sr-only">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            @for (w of items(); track w.id) {
              <tr>
                <td class="nowrap shrink"><a class="accent" [routerLink]="['/work-items', w.id]">{{ w.titleId }}</a></td>
                <td><a [routerLink]="['/work-items', w.id]">{{ w.name }}</a></td>
                <td>{{ w.system }}</td>
                <td class="nowrap">
                  <span class="badge" [class.green]="w.status === 'Complete'" [class.warn]="w.status === 'Blocked'">{{ w.status }}</span>
                  @if (w.activeRunLabel) {
                    <span class="badge green running" data-running role="status">{{ w.activeRunLabel }}</span>
                  }
                </td>
                <td>{{ w.automationLevel }}</td>
                <td class="right">{{ w.featureCount }}</td>
                <td class="nowrap muted small">{{ w.dateCreated | date: 'mediumDate' }}</td>
                <td class="right"><dc-ai-assist-button targetType="WorkItem" [targetId]="w.id" [label]="w.titleId + ' ' + w.name" /></td>
              </tr>
            } @empty {
              <tr>
                <td colspan="8" class="muted">No work items yet.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    </section>
  `,
})
export class WorkItemsComponent {
  private readonly api = inject(ApiService);
  protected readonly items = signal<WorkItemSummary[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly refreshing = signal(false);
  protected readonly importing = signal(false);

  constructor() {
    void this.load();
    inject(EventsService)
      .messages.pipe(
        // Agents start and end inside an automation pass, which ends with a tick event (CL-006).
        filter((e) => e.kind === 'workitem' || e.kind === 'feature' || e.kind === 'run' || e.kind === 'tick'),
        debounceTime(300),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.load());
  }

  /** Reloads on request, so status changes show without waiting for a server event. */
  protected async refresh(): Promise<void> {
    this.refreshing.set(true);
    try {
      await this.load();
    } finally {
      this.refreshing.set(false);
    }
  }

  async load(): Promise<void> {
    try {
      this.items.set(await this.api.workItems());
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
