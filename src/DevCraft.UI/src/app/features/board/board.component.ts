import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { EventsService } from '../../core/events.service';
import { BoardColumn, BoardResponse, CLOSED_COLUMNS, FeatureCard, FeatureStatus, OPEN_COLUMNS } from '../../core/models';
import { FeatureCardComponent } from './feature-card.component';
import { FeatureAction, FeatureActionsService } from './feature-actions.service';

/** Puts the service's columns in lifecycle order; missing columns appear empty. */
export function orderColumns(response: BoardResponse | null, includeClosed: boolean): BoardColumn[] {
  const order: FeatureStatus[] = includeClosed ? [...OPEN_COLUMNS, ...CLOSED_COLUMNS] : OPEN_COLUMNS;
  const byStatus = new Map((response?.columns ?? []).map((c) => [c.status, c.cards] as const));
  return order.map((status) => ({ status, cards: byStatus.get(status) ?? [] }));
}

@Component({
  selector: 'dc-board',
  imports: [FeatureCardComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Features</p>
        <h1>Feature Board</h1>
      </div>
      <span class="spacer"></span>
      <label class="toggle">
        <input type="checkbox" [checked]="includeClosed()" (change)="toggleClosed()" />
        <span class="label">Show Complete &amp; Canceled</span>
      </label>
      <button type="button" class="btn ghost small" data-refresh [disabled]="refreshing()" (click)="refresh()">{{ refreshing() ? 'Refreshing…' : 'Refresh' }}</button>
    </header>

    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }
    @if (errors().length) {
      <div class="panel pad warn-panel">
        <p class="label">Loop errors</p>
        <ul>
          @for (e of errors(); track $index) {
            <li>{{ e }}</li>
          }
        </ul>
      </div>
    }

    <div class="board" role="list">
      @for (column of columns(); track column.status) {
        <section class="column" role="listitem" [attr.data-column]="column.status" [class.blocked]="column.status === 'Blocked'">
          <header class="column-head">
            <h2 class="label">{{ column.status }}</h2>
            <span class="count">{{ column.cards.length }}</span>
          </header>
          <div class="column-body">
            @for (card of column.cards; track card.id) {
              <dc-feature-card [card]="card" (action)="act($event, card)" />
            } @empty {
              <p class="muted small empty">No features</p>
            }
          </div>
        </section>
      }
    </div>
  `,
})
export class BoardComponent {
  private readonly api = inject(ApiService);
  private readonly events = inject(EventsService);
  private readonly actions = inject(FeatureActionsService);

  protected readonly includeClosed = signal(false);
  private readonly response = signal<BoardResponse | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly refreshing = signal(false);

  protected readonly columns = computed(() => orderColumns(this.response(), this.includeClosed()));
  protected readonly errors = computed(() => {
    const raw = this.response()?.report?.errors;
    return Array.isArray(raw) ? raw.map(String) : [];
  });

  constructor() {
    void this.load();
    this.events.messages.pipe(debounceTime(250), takeUntilDestroyed(inject(DestroyRef))).subscribe(() => void this.load());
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
      this.response.set(await this.api.board(this.includeClosed()));
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected toggleClosed(): void {
    this.includeClosed.update((v) => !v);
    void this.load();
  }

  protected async act(action: FeatureAction, card: FeatureCard): Promise<void> {
    if (await this.actions.perform(action, card)) {
      await this.load();
    }
  }
}
