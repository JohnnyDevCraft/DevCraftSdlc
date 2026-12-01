import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ApiError, ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { AUTOMATION_LEVELS, Project, WORK_ITEM_SYSTEMS, WorkItemProjectLink, WorkItemRequest } from '../../core/models';
import { FieldDef, FieldFormComponent, enumOptions } from '../../shared/field-form.component';
import { ProjectLinksEditorComponent, ProjectOption } from '../../shared/project-links-editor.component';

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
  imports: [FieldFormComponent, RouterLink, ProjectLinksEditorComponent],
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
        <section class="form-projects" data-form-projects>
          <h2 class="label">Projects</h2>
          <dc-project-links-editor
            [links]="links()"
            [projects]="projectOptions()"
            (add)="addLink($event.projectId, $event.writes)"
            (setWrites)="setWrites($event.projectId, $event.writes)"
            (remove)="removeLink($event)"
          />
        </section>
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
  protected readonly links = signal<WorkItemProjectLink[]>([]);
  protected readonly projectOptions = signal<ProjectOption[]>([]);

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
  }

  private async load(id: string | undefined): Promise<void> {
    const projects = await this.api.list<Project>('/api/projects').catch(() => [] as Project[]);
    this.projectOptions.set((projects ?? []).map((p) => ({ id: p.id, name: p.name })).sort((a, b) => a.name.localeCompare(b.name)));
    if (!id) {
      this.links.set([]);
      this.model.set({ name: '', system: 'AdHoc', automationLevel: 'None', description: '', repoSteps: '', acceptanceCriteria: '', externalId: '', externalUrl: '' });
      return;
    }
    try {
      const w = await this.api.workItem(id);
      this.links.set(w.projects);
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
    const body: WorkItemRequest = { ...m, projects: this.links().map((l) => ({ projectId: l.projectId, writes: l.writes })) };
    try {
      const id = this.id();
      let saved;
      try {
        saved = id ? await this.api.updateWorkItem(id, body) : await this.api.createWorkItem(body);
      } catch (e) {
        if (!(id && e instanceof ApiError && e.status === 409 && e.warning)) throw e;
        const ok = await this.dialogs.confirm(e.warning, { title: 'Change the Project list', confirmLabel: 'Save anyway', danger: true });
        if (!ok) return;
        saved = await this.api.updateWorkItem(id, { ...body, confirmProjects: true });
      }
      await this.router.navigate(['/work-items', saved.id ?? id]);
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected addLink(projectId: string, writes: boolean): void {
    const name = this.projectOptions().find((p) => p.id === projectId)?.name ?? projectId;
    this.links.update((l) => [...l, { projectId, name, writes, addedBy: 'Operator' }]);
  }

  protected setWrites(projectId: string, writes: boolean): void {
    this.links.update((l) => l.map((x) => (x.projectId === projectId ? { ...x, writes, changedByAgent: false } : x)));
  }

  protected removeLink(projectId: string): void {
    this.links.update((l) => l.filter((x) => x.projectId !== projectId));
  }
}
