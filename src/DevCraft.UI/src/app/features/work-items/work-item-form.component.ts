import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { AUTOMATION_LEVELS, WORK_ITEM_SYSTEMS, WorkItemRequest } from '../../core/models';
import { FieldDef, FieldFormComponent, enumOptions } from '../../shared/field-form.component';

const FIELDS: FieldDef[] = [
  { key: 'name', label: 'Name', type: 'text', required: true, wide: true },
  { key: 'system', label: 'System', type: 'select', options: enumOptions(WORK_ITEM_SYSTEMS) },
  { key: 'automationLevel', label: 'Automation', type: 'select', options: enumOptions(AUTOMATION_LEVELS) },
  { key: 'externalId', label: 'External ID', type: 'text', placeholder: 'e.g. ABC-123' },
  { key: 'externalUrl', label: 'External URL', type: 'url', placeholder: 'https://' },
  { key: 'description', label: 'Description', type: 'markdown', rows: 6 },
  { key: 'repoSteps', label: 'Repro steps', type: 'markdown', rows: 5 },
  { key: 'acceptanceCriteria', label: 'Acceptance criteria', type: 'markdown', rows: 5 },
];

@Component({
  selector: 'dc-work-item-form',
  imports: [FieldFormComponent, RouterLink],
  template: `
    <header class="page-head">
      <div>
        <p class="label"><a routerLink="/work-items">Work Items</a> / {{ id() ? 'Edit' : 'New' }}</p>
        <h1>{{ id() ? 'Edit Work Item' : 'New Work Item' }}</h1>
      </div>
    </header>
    @if (model(); as m) {
      <form class="panel pad" (submit)="$event.preventDefault(); save()">
        <dc-field-form [fields]="fields" [model]="m" />
        <div class="actions">
          <a class="btn ghost" [routerLink]="id() ? ['/work-items', id()] : ['/work-items']">Cancel</a>
          <button type="submit" class="btn primary" [disabled]="busy()">Save</button>
        </div>
      </form>
    }
  `,
})
export class WorkItemFormComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);
  private readonly router = inject(Router);

  readonly id = input<string>();

  protected readonly fields = FIELDS;
  protected readonly model = signal<Record<string, unknown> | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
  }

  private async load(id: string | undefined): Promise<void> {
    if (!id) {
      this.model.set({ name: '', system: 'AdHoc', automationLevel: 'None', description: '', repoSteps: '', acceptanceCriteria: '', externalId: '', externalUrl: '' });
      return;
    }
    try {
      const w = await this.api.workItem(id);
      this.model.set({
        name: w.name,
        system: w.system,
        automationLevel: w.automationLevel,
        description: w.description ?? '',
        repoSteps: w.repoSteps ?? '',
        acceptanceCriteria: w.acceptanceCriteria ?? '',
        externalId: w.externalId ?? '',
        externalUrl: w.externalUrl ?? '',
      });
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }

  protected async save(): Promise<void> {
    const m = this.model() as unknown as WorkItemRequest | null;
    if (!m) return;
    if (!m.name?.trim()) {
      this.dialogs.error('A name is required.');
      return;
    }
    this.busy.set(true);
    try {
      const id = this.id();
      const saved = id ? await this.api.updateWorkItem(id, m) : await this.api.createWorkItem(m);
      await this.router.navigate(['/work-items', saved.id ?? id]);
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
