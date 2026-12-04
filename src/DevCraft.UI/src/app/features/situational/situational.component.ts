import { Component, DestroyRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { LOG_CONTEXTS, SUMMARY_TYPES, SummaryType, scaleLevels } from '../../core/models';
import { ColumnDef, CrudPageComponent } from '../../shared/crud-page.component';
import { FieldDef, enumOptions } from '../../shared/field-form.component';
import { AiAssistButtonComponent } from '../../shared/ai-assist-button.component';

type Tab = 'people' | 'log' | 'summaries';

interface SourceRecord {
  id: string;
  logDate?: string;
  dateCreated?: string;
  summaryType?: string;
  contents: string;
}

function preview(text: unknown): string {
  const line = String(text ?? '').replace(/\s+/g, ' ').trim();
  return line.length > 140 ? `${line.slice(0, 140)}…` : line;
}

/** Yes when rolled up here, Legacy (v1) when summarized in Version 1, otherwise blank. */
function rolledUp(row: Record<string, unknown>): string {
  if (row['summaryId']) return 'Yes';
  return row['legacySummarized'] ? 'Legacy (v1)' : '';
}

function day(value: unknown): string {
  return typeof value === 'string' && value.length >= 10 ? value.slice(0, 10) : '';
}

@Component({
  selector: 'dc-situational',
  imports: [CrudPageComponent, DatePipe, AiAssistButtonComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Context</p>
        <h1>Situational Awareness</h1>
      </div>
      <span class="spacer"></span>
      <dc-ai-assist-button targetType="Situation" label="Situational Awareness" />
    </header>
    <ng-template #personActions let-row>
      <dc-ai-assist-button targetType="Person" [targetId]="row.id" [label]="(row.firstName + ' ' + (row.lastName ?? '')).trim()" />
    </ng-template>
    <ng-template #logActions let-row>
      <dc-ai-assist-button targetType="LogEntry" [targetId]="row.id" label="Log entry" />
    </ng-template>
    <nav class="tabs panel" role="tablist" aria-label="Situational awareness">
      <button type="button" role="tab" class="tab" [class.active]="tab() === 'people'" (click)="tab.set('people')">People</button>
      <button type="button" role="tab" class="tab" [class.active]="tab() === 'log'" (click)="tab.set('log')">Log entries</button>
      <button type="button" role="tab" class="tab" [class.active]="tab() === 'summaries'" (click)="tab.set('summaries')">Summaries</button>
    </nav>
    @switch (tab()) {
      @case ('people') {
        <dc-crud-page title="People" singular="person" endpoint="/api/people" [fields]="peopleFields" [columns]="peopleColumns" [defaults]="{ firstName: '', lastName: '', active: true }" [rowActions]="personActions" />
      }
      @case ('log') {
        <dc-crud-page title="Log entries" singular="log entry" endpoint="/api/sa-log" [fields]="logFields" [columns]="logColumns" [defaults]="logDefaults" [rowActions]="logActions" />
      }
      @case ('summaries') {
        <section class="panel pad" aria-label="Summarize">
          <h2 class="label">Summarize ({{ scale() === 'sprint' ? 'Sprint' : 'Weeks' }} scale)</h2>
          <p class="muted small">
            Each level rolls up everything not yet summarized at the level below: log entries for the first level, then summaries.
            The Summary Agent writes it; this page updates when it reports.
          </p>
          <div class="actions left">
            @for (level of levels(); track level) {
              <button type="button" class="btn ghost small" [attr.data-summarize]="level" (click)="summarize(level)" [disabled]="!!running()[level]">
                Summarize {{ level }}
              </button>
            }
          </div>
          @for (level of levels(); track level) {
            @if (running()[level]; as runId) {
              <p class="small" data-summary-status role="status">{{ level }} summary running (run <span class="mono">{{ runId.slice(0, 8) }}</span>)…</p>
            }
          }
          @if (summaryMessage()) {
            <p class="small" [class.error-text]="summaryFailed()" role="status">{{ summaryMessage() }}</p>
          }
        </section>
        <ng-template #summaryActions let-row>
          <dc-ai-assist-button targetType="Summary" [targetId]="row.id" [label]="row.summaryType + ' summary'" />
          <button type="button" class="btn ghost small" (click)="showSources(row)">Sources</button>
        </ng-template>
        <dc-crud-page title="Summaries" singular="summary" endpoint="/api/summaries" [fields]="summaryFields" [columns]="summaryColumns" [readOnly]="true" [rowActions]="summaryActions" />
        @if (sources(); as s) {
          <section class="panel pad" data-sources>
            <header class="panel-head flush">
              <h2 class="label">Sources of the {{ s.type }} summary</h2>
              <span class="spacer"></span>
              <button type="button" class="btn ghost small" (click)="sources.set(null)">Close</button>
            </header>
            <ul class="plain small">
              @for (r of s.records; track r.id) {
                <li>
                  <span class="mono">{{ (r.logDate ?? r.dateCreated) | date: 'mediumDate' }}</span>
                  @if (r.summaryType) {
                    · {{ r.summaryType }}
                  }
                  · {{ preview(r.contents) }}
                </li>
              } @empty {
                <li class="muted">No linked records.</li>
              }
            </ul>
          </section>
        }
      }
    }
  `,
})
export class SituationalComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  protected readonly tab = signal<Tab>('people');
  protected readonly scale = signal<string>('weeks');
  protected readonly levels = signal<SummaryType[]>(scaleLevels('weeks'));
  /** open Summary runs by level */
  protected readonly running = signal<Partial<Record<SummaryType, string>>>({});
  protected readonly summaryMessage = signal<string | null>(null);
  protected readonly summaryFailed = signal(false);
  protected readonly sources = signal<{ type: string; records: SourceRecord[] } | null>(null);
  protected readonly preview = preview;
  private readonly page = viewChild(CrudPageComponent);

  /** A new entry is dated now, in UTC (R4). */
  protected readonly logDefaults = () => ({ contents: '', contextType: 'General', logDate: new Date().toISOString() });

  constructor() {
    void this.loadScale();
    inject(EventsService)
      .messages.pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((e) => {
        if (e.kind === 'run' || e.kind === 'situation') void this.checkRuns();
      });
  }

  protected readonly peopleFields: FieldDef[] = [
    { key: 'firstName', label: 'First name', type: 'text', required: true },
    { key: 'lastName', label: 'Last name', type: 'text' },
    { key: 'emailAddress', label: 'Email', type: 'text' },
    { key: 'cellPhone', label: 'Cell phone', type: 'text' },
    { key: 'homePhone', label: 'Home phone', type: 'text' },
    { key: 'company', label: 'Company', type: 'text' },
    { key: 'division', label: 'Division', type: 'text' },
    { key: 'role', label: 'Role', type: 'text' },
    { key: 'relationship', label: 'Relationship', type: 'text' },
    { key: 'inactiveDate', label: 'Inactive date', type: 'date' },
    { key: 'active', label: 'Active', type: 'checkbox' },
  ];
  protected readonly peopleColumns: ColumnDef[] = [
    { key: 'name', label: 'Name', format: (r) => `${r['firstName'] ?? ''} ${r['lastName'] ?? ''}`.trim() },
    { key: 'role', label: 'Role' },
    { key: 'company', label: 'Company' },
    { key: 'relationship', label: 'Relationship' },
    { key: 'emailAddress', label: 'Email' },
    { key: 'active', label: 'Active', format: (r) => (r['active'] ? 'Yes' : 'No') },
  ];

  protected readonly logFields: FieldDef[] = [
    { key: 'logDate', label: 'Date', type: 'datetime', required: true },
    { key: 'contextType', label: 'Context', type: 'select', options: enumOptions(LOG_CONTEXTS) },
    { key: 'contents', label: 'Contents', type: 'markdown', rows: 6, required: true },
  ];
  protected readonly logColumns: ColumnDef[] = [
    { key: 'logDate', label: 'Date', date: true },
    { key: 'contextType', label: 'Context' },
    { key: 'contents', label: 'Contents', format: (r) => preview(r['contents']) },
    { key: 'summaryId', label: 'Summarized', format: rolledUp },
  ];

  protected readonly summaryFields: FieldDef[] = [
    { key: 'summaryType', label: 'Type', type: 'select', options: enumOptions(SUMMARY_TYPES) },
    { key: 'contents', label: 'Contents', type: 'markdown' },
  ];
  protected readonly summaryColumns: ColumnDef[] = [
    { key: 'dateCreated', label: 'Created', date: true },
    { key: 'summaryType', label: 'Type' },
    {
      key: 'covered',
      label: 'Covers',
      format: (r) => (r['coveredFrom'] ? `${day(r['coveredFrom'])} – ${day(r['coveredTo'])}` : ''),
    },
    { key: 'contents', label: 'Contents', format: (r) => preview(r['contents']) },
    { key: 'summaryId', label: 'Rolled up', format: rolledUp },
  ];

  private async loadScale(): Promise<void> {
    try {
      const config = await this.api.settings();
      this.scale.set(config.situation?.scale ?? 'weeks');
      this.levels.set(scaleLevels(config.situation?.scale));
    } catch {
      // the weeks scale stays
    }
  }

  protected async summarize(level: SummaryType): Promise<void> {
    this.summaryMessage.set(null);
    this.summaryFailed.set(false);
    try {
      const result = await this.api.summarize(level);
      if (result.nothing || !result.runId) {
        const source = levelsSource(this.levels(), level);
        this.dialogs.info(
          `Nothing to summarize: there are no unsummarized ${source ? `${source} summaries` : 'log entries'} for a ${level} summary. ` +
            'Records summarized in Version 1 are marked Legacy (v1) and are never summarized again.',
        );
        return;
      }
      this.running.update((r) => ({ ...r, [level]: result.runId! }));
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }

  /** Clears finished runs and reports their outcome. */
  private async checkRuns(): Promise<void> {
    for (const [level, runId] of Object.entries(this.running()) as [SummaryType, string][]) {
      try {
        const run = await this.api.get<{ endedAt?: string | null; reported?: boolean; outcome?: string | null }>(`/api/runs/${runId}`);
        if (!run.reported && !run.endedAt) continue;
        this.running.update((r) => {
          const next = { ...r };
          delete next[level];
          return next;
        });
        const ok = run.outcome === 'Completed';
        this.summaryFailed.set(!ok);
        this.summaryMessage.set(ok ? `${level} summary created.` : `${level} summary run ended: ${run.outcome ?? 'failed'}. Nothing was changed; see the service log.`);
        await this.page()?.load();
      } catch {
        // try again on the next event
      }
    }
  }

  protected async showSources(row: Record<string, unknown>): Promise<void> {
    const id = String(row['id']);
    const type = String(row['summaryType'] ?? '');
    try {
      const fromEntries = type === this.levels()[0];
      const records = await this.api.situationList<SourceRecord>(fromEntries ? 'sa-log' : 'summaries', { summaryId: id });
      this.sources.set({ type, records });
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}

function levelsSource(levels: SummaryType[], level: SummaryType): SummaryType | null {
  const index = levels.indexOf(level);
  return index > 0 ? levels[index - 1] : null;
}
