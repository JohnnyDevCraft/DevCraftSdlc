import { Component, signal } from '@angular/core';
import { LOG_CONTEXTS, SUMMARY_TYPES } from '../../core/models';
import { ColumnDef, CrudPageComponent } from '../../shared/crud-page.component';
import { FieldDef, enumOptions } from '../../shared/field-form.component';

type Tab = 'people' | 'log' | 'summaries';

function preview(text: unknown): string {
  const line = String(text ?? '').replace(/\s+/g, ' ').trim();
  return line.length > 140 ? `${line.slice(0, 140)}…` : line;
}

@Component({
  selector: 'dc-situational',
  imports: [CrudPageComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Context</p>
        <h1>Situational Awareness</h1>
      </div>
    </header>
    <nav class="tabs panel" role="tablist" aria-label="Situational awareness">
      <button type="button" role="tab" class="tab" [class.active]="tab() === 'people'" (click)="tab.set('people')">People</button>
      <button type="button" role="tab" class="tab" [class.active]="tab() === 'log'" (click)="tab.set('log')">Log entries</button>
      <button type="button" role="tab" class="tab" [class.active]="tab() === 'summaries'" (click)="tab.set('summaries')">Summaries</button>
    </nav>
    @switch (tab()) {
      @case ('people') {
        <dc-crud-page title="People" singular="person" endpoint="/api/people" [fields]="peopleFields" [columns]="peopleColumns" [defaults]="{ firstName: '', lastName: '', active: true }" />
      }
      @case ('log') {
        <dc-crud-page title="Log entries" singular="log entry" endpoint="/api/sa-log" [fields]="logFields" [columns]="logColumns" [defaults]="{ contents: '', contextType: 'General' }" />
      }
      @case ('summaries') {
        <dc-crud-page title="Summaries" singular="summary" endpoint="/api/summaries" [fields]="summaryFields" [columns]="summaryColumns" [readOnly]="true" />
      }
    }
  `,
})
export class SituationalComponent {
  protected readonly tab = signal<Tab>('people');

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
    { key: 'contextType', label: 'Context', type: 'select', options: enumOptions(LOG_CONTEXTS) },
    { key: 'contents', label: 'Contents', type: 'markdown', rows: 6, required: true },
  ];
  protected readonly logColumns: ColumnDef[] = [
    { key: 'logDate', label: 'Date', date: true },
    { key: 'contextType', label: 'Context' },
    { key: 'contents', label: 'Contents', format: (r) => preview(r['contents']) },
  ];

  protected readonly summaryFields: FieldDef[] = [
    { key: 'summaryType', label: 'Type', type: 'select', options: enumOptions(SUMMARY_TYPES) },
    { key: 'contents', label: 'Contents', type: 'markdown' },
  ];
  protected readonly summaryColumns: ColumnDef[] = [
    { key: 'dateCreated', label: 'Created', date: true },
    { key: 'summaryType', label: 'Type' },
    { key: 'contents', label: 'Contents', format: (r) => preview(r['contents']) },
  ];
}
