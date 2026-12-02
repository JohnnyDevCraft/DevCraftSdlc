import { Component, DestroyRef, computed, inject, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ApiService, errorMessage } from '../../core/api.service';
import { ServiceLogEntry, ServiceLogLevel, ServiceLogQuery } from '../../core/models';

type SortKey = 'start' | 'end' | 'level';

const LEVELS: ServiceLogLevel[] = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical'];
const PAGE_SIZE = 50;

/**
 * The service log viewer (R6.6, CL-011): one log date at a time (newest by default), a debounced contains search, a
 * level filter, sortable Start, End and Level columns, and a detail row with the exception and agent block.
 */
@Component({
  selector: 'dc-service-log-modal',
  imports: [DatePipe],
  template: `
    <div class="modal-backdrop" (click)="closed.emit()">
      <section class="modal panel wide" role="dialog" aria-modal="true" aria-labelledby="service-log-title" (click)="$event.stopPropagation()">
        <header class="panel-head flush">
          <h2 id="service-log-title" class="label">Service log</h2>
          <span class="spacer"></span>
          <button type="button" class="btn ghost small" (click)="load()" [disabled]="loading()">Refresh</button>
          <button type="button" class="btn ghost small" (click)="closed.emit()">Close</button>
        </header>

        <div class="form-grid">
          <label class="field">
            <span class="label">Date</span>
            <select name="date" (change)="setDate(selectValue($event))">
              @for (d of dates(); track d) {
                <option [value]="d" [selected]="d === date()">{{ d }}</option>
              } @empty {
                <option value="" selected>(no log files)</option>
              }
            </select>
          </label>
          <label class="field">
            <span class="label">Level</span>
            <select name="level" (change)="setLevel(selectValue($event))">
              <option value="" [selected]="!level()">(all)</option>
              @for (l of levels; track l) {
                <option [value]="l" [selected]="l === level()">{{ l }}</option>
              }
            </select>
          </label>
          <label class="field wide">
            <span class="label">Contains</span>
            <input name="contains" type="search" placeholder="Search message, command, output…" [value]="contains()" (input)="search(inputValue($event))" />
          </label>
        </div>

        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }

        <div class="table-wrap">
          <table class="table">
            <thead>
              <tr>
                <th><button type="button" class="sort-head" data-sort="start" (click)="sortBy('start')">Start{{ arrow('start') }}</button></th>
                <th><button type="button" class="sort-head" data-sort="end" (click)="sortBy('end')">End{{ arrow('end') }}</button></th>
                <th><button type="button" class="sort-head" data-sort="level" (click)="sortBy('level')">Level{{ arrow('level') }}</button></th>
                <th>Category</th>
                <th>Message</th>
              </tr>
            </thead>
            <tbody>
              @for (e of items(); track e.id) {
                <tr class="clickable" [attr.data-entry]="e.id" (click)="toggle(e.id)">
                  <td class="nowrap small">{{ e.start | date: 'HH:mm:ss' }}</td>
                  <td class="nowrap small muted">{{ e.end ? (e.end | date: 'HH:mm:ss') : '—' }}</td>
                  <td class="nowrap" [class.error-text]="isError(e)" [class.warn-text]="e.level === 'Warning'">{{ e.level }}</td>
                  <td class="nowrap small">{{ e.category }} · {{ e.action }}</td>
                  <td class="small">{{ e.message }}</td>
                </tr>
                @if (expanded() === e.id) {
                  <tr [attr.data-detail]="e.id">
                    <td colspan="5">
                      <p class="small">
                        <span class="muted">Start</span> {{ e.start | date: 'medium' }}
                        @if (e.end) {
                          · <span class="muted">End</span> {{ e.end | date: 'medium' }}
                        }
                      </p>
                      <pre class="log-output">{{ e.message }}</pre>
                      @if (relatedText(e); as related) {
                        <p class="small mono break">{{ related }}</p>
                      }
                      @if (e.agent; as a) {
                        <dl class="small">
                          <dt class="label">Exit code</dt>
                          <dd>{{ a.exitCode ?? '(none)' }}{{ a.timedOut ? ' (timed out)' : '' }}</dd>
                          <dt class="label">Shell</dt>
                          <dd class="mono break">{{ a.shell }}</dd>
                          <dt class="label">Command</dt>
                          <dd class="mono break">{{ a.command }}</dd>
                          @if (a.resolvedPath) {
                            <dt class="label">Resolved path</dt>
                            <dd class="mono break">{{ a.resolvedPath }}</dd>
                          }
                          <dt class="label">Working directory</dt>
                          <dd class="mono break">{{ a.workingDirectory }}</dd>
                          <dt class="label">Agent PATH</dt>
                          <dd class="mono break">{{ a.childPath || '(not captured)' }}</dd>
                          @if (a.runLog) {
                            <dt class="label">Run log</dt>
                            <dd class="mono break">{{ a.runLog }}</dd>
                          }
                        </dl>
                        <h3 class="label">Output</h3>
                        <pre class="log-output">{{ a.output || '(no output)' }}</pre>
                      }
                      @if (e.exception) {
                        <h3 class="label error-text">Exception</h3>
                        <pre class="log-output">{{ e.exception }}</pre>
                      }
                    </td>
                  </tr>
                }
              } @empty {
                <tr><td colspan="5" class="muted">{{ loading() ? 'Loading…' : 'No entries.' }}</td></tr>
              }
            </tbody>
          </table>
        </div>

        <div class="actions">
          <span class="muted small">{{ total() }} {{ total() === 1 ? 'entry' : 'entries' }}</span>
          <span class="spacer"></span>
          <button type="button" class="btn ghost small" (click)="goTo(page() - 1)" [disabled]="page() <= 1 || loading()">Previous</button>
          <span class="small">Page {{ page() }} of {{ pages() }}</span>
          <button type="button" class="btn ghost small" (click)="goTo(page() + 1)" [disabled]="page() >= pages() || loading()">Next</button>
        </div>
      </section>
    </div>
  `,
})
export class ServiceLogModalComponent {
  private readonly api = inject(ApiService);
  readonly closed = output<void>();

  protected readonly levels = LEVELS;
  protected readonly dates = signal<string[]>([]);
  protected readonly date = signal('');
  protected readonly level = signal<ServiceLogLevel | ''>('');
  protected readonly contains = signal('');
  protected readonly sort = signal<SortKey>('start');
  protected readonly desc = signal(true);
  protected readonly page = signal(1);
  protected readonly items = signal<ServiceLogEntry[]>([]);
  protected readonly total = signal(0);
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / PAGE_SIZE)));
  protected readonly expanded = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      if (this.searchTimer) clearTimeout(this.searchTimer);
    });
    void this.init();
  }

  private async init(): Promise<void> {
    try {
      const dates = await this.api.serviceLogDates();
      this.dates.set(dates);
      this.date.set(dates[0] ?? '');
    } catch (e) {
      this.error.set(errorMessage(e));
    }
    await this.load();
  }

  async load(): Promise<void> {
    const query: ServiceLogQuery = {
      date: this.date() || undefined,
      level: this.level() || undefined,
      contains: this.contains().trim() || undefined,
      sort: this.sort(),
      desc: this.desc(),
      page: this.page(),
      pageSize: PAGE_SIZE,
    };
    this.loading.set(true);
    try {
      const result = await this.api.serviceLog(query);
      this.items.set(result.items);
      this.total.set(result.total);
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.loading.set(false);
    }
  }

  protected setDate(value: string): void {
    this.date.set(value);
    this.restart();
  }

  protected setLevel(value: string): void {
    this.level.set(value as ServiceLogLevel | '');
    this.restart();
  }

  /** Debounced so typing does not send a request per key. */
  protected search(value: string): void {
    this.contains.set(value);
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => {
      this.searchTimer = null;
      this.restart();
    }, 300);
  }

  protected sortBy(key: SortKey): void {
    if (this.sort() === key) {
      this.desc.update((d) => !d);
    } else {
      this.sort.set(key);
      this.desc.set(true);
    }
    this.restart();
  }

  protected arrow(key: SortKey): string {
    return this.sort() === key ? (this.desc() ? ' ▼' : ' ▲') : '';
  }

  protected goTo(page: number): void {
    this.page.set(Math.min(Math.max(1, page), this.pages()));
    void this.load();
  }

  protected toggle(id: string): void {
    this.expanded.update((current) => (current === id ? null : id));
  }

  protected isError(entry: ServiceLogEntry): boolean {
    return entry.level === 'Error' || entry.level === 'Critical';
  }

  protected relatedText(entry: ServiceLogEntry): string {
    return Object.entries(entry.relatedIds ?? {})
      .map(([k, v]) => `${k}: ${v}`)
      .join(' · ');
  }

  protected selectValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  protected inputValue(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  private restart(): void {
    this.page.set(1);
    this.expanded.set(null);
    void this.load();
  }
}
