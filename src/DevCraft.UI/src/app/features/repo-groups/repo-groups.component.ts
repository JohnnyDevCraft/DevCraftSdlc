import { Component, computed, inject, signal } from '@angular/core';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { Project, RepoGroup } from '../../core/models';
import { ColumnDef, CrudPageComponent } from '../../shared/crud-page.component';
import { FieldDef } from '../../shared/field-form.component';

@Component({
  selector: 'dc-repo-groups',
  imports: [CrudPageComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Working copies</p>
        <h1>Repo Groups &amp; Repos</h1>
      </div>
    </header>
    <div class="stack">
      <dc-crud-page
        title="Repo Groups"
        singular="repo group"
        endpoint="/api/repo-groups"
        [fields]="groupFields"
        [columns]="groupColumns"
        [defaults]="{ name: '', path: '', forPrs: false, sortOrder: groups().length }"
        (changed)="loadLookups()"
      />
      <dc-crud-page
        title="Repos"
        singular="repo"
        endpoint="/api/repos"
        [fields]="repoFields()"
        [columns]="repoColumns()"
        [defaults]="{ folderName: '', projectId: projects()[0]?.id ?? null, repoGroupId: groups()[0]?.id ?? null }"
      />
    </div>
  `,
})
export class RepoGroupsComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  protected readonly groups = signal<RepoGroup[]>([]);
  protected readonly projects = signal<Project[]>([]);

  protected readonly groupFields: FieldDef[] = [
    { key: 'name', label: 'Name', type: 'text', required: true },
    { key: 'path', label: 'Path', type: 'folder', required: true, placeholder: '~/Source/repos' },
    { key: 'sortOrder', label: 'Sort order', type: 'number' },
    { key: 'forPrs', label: 'For pull requests', type: 'checkbox' },
  ];

  protected readonly groupColumns: ColumnDef[] = [
    { key: 'sortOrder', label: 'Order' },
    { key: 'name', label: 'Name' },
    { key: 'path', label: 'Path' },
    { key: 'forPrs', label: 'For PRs', format: (r) => (r['forPrs'] ? 'Yes' : 'No') },
  ];

  protected readonly repoFields = computed<FieldDef[]>(() => [
    { key: 'folderName', label: 'Folder name', type: 'text', required: true },
    { key: 'projectId', label: 'Project', type: 'select', options: this.projects().map((p) => ({ value: p.id, label: p.name })) },
    {
      key: 'repoGroupId',
      label: 'Group',
      type: 'select',
      options: [{ value: null, label: '(none)' }, ...this.groups().map((g) => ({ value: g.id, label: g.name }))],
    },
  ]);

  protected readonly repoColumns = computed<ColumnDef[]>(() => {
    const projects = new Map(this.projects().map((p) => [p.id, p.name]));
    const groups = new Map(this.groups().map((g) => [g.id, g.name]));
    return [
      { key: 'folderName', label: 'Folder' },
      { key: 'projectId', label: 'Project', format: (r) => projects.get(r['projectId'] as string) ?? '' },
      { key: 'repoGroupId', label: 'Group', format: (r) => groups.get(r['repoGroupId'] as string) ?? '(none)' },
    ];
  });

  constructor() {
    void this.loadLookups();
  }

  async loadLookups(): Promise<void> {
    try {
      const [groups, projects] = await Promise.all([
        this.api.list<RepoGroup>('/api/repo-groups'),
        this.api.list<Project>('/api/projects'),
      ]);
      this.groups.set(groups);
      this.projects.set(projects);
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}
