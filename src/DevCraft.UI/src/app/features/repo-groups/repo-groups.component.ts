import { Component, computed, inject, signal, viewChildren } from '@angular/core';
import { Router } from '@angular/router';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { Project, RepoGroup, RepoScanReport } from '../../core/models';
import { ColumnDef, CrudPageComponent } from '../../shared/crud-page.component';
import { FieldDef } from '../../shared/field-form.component';
import { AiAssistButtonComponent } from '../../shared/ai-assist-button.component';
import { ActionMenuComponent, ActionMenuItem } from '../../shared/action-menu.component';

@Component({
  selector: 'dc-repo-groups',
  imports: [CrudPageComponent, AiAssistButtonComponent, ActionMenuComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Working copies</p>
        <h1>Repo Groups &amp; Repos</h1>
      </div>
    </header>
    <div class="stack">
      @if (report(); as r) {
        <section class="panel pad" data-scan-report role="status">
          <header class="panel-head flush">
            <h2 class="label">Scan of <span class="mono break">{{ r.path }}</span></h2>
            <span class="spacer"></span>
            <button type="button" class="btn ghost small" (click)="report.set(null)">Dismiss</button>
          </header>
          <p class="small">
            <span class="accent">{{ r.added }} added</span> ({{ r.linked }} linked, {{ r.projectsCreated }} new projects,
            {{ r.localOnly }} local only), {{ r.existing }} existing, {{ r.missing.length }} missing, {{ r.skipped.length }} skipped.
          </p>
          <ul class="plain small">
            @if (r.addedRepos.length) {
              <li>Added: {{ r.addedRepos.join(', ') }}</li>
            }
            @if (r.createdProjects.length) {
              <li>New projects: {{ r.createdProjects.join(', ') }}</li>
            }
            @if (r.localOnlyRepos.length) {
              <li>Local only (no origin): {{ r.localOnlyRepos.join(', ') }}</li>
            }
            @if (r.missing.length) {
              <li class="warn-text">Missing: {{ r.missing.join(', ') }}. The records are kept; remove them from Repos if they are gone for good.</li>
            }
            @if (r.skipped.length) {
              <li class="muted">Not git folders: {{ r.skipped.join(', ') }}</li>
            }
            @for (u of r.remoteUpdates ?? []; track $index) {
              <li data-remote-update>Remote updated: {{ u.note }}</li>
            }
            @for (c of r.remoteConflicts ?? []; track $index) {
              <li class="warn-text" data-remote-conflict>Remote conflict: {{ c.note }}</li>
            }
            @for (n of r.notes; track $index) {
              <li class="warn-text">{{ n }}</li>
            }
          </ul>
        </section>
      }
      <ng-template #groupActions let-row let-edit="edit" let-remove="remove">
        <dc-action-menu [items]="groupMenu(row)" [label]="'Actions for ' + row.name" (picked)="groupAction($event, row, edit, remove)" />
      </ng-template>
      <dc-crud-page
        title="Repo Groups"
        singular="repo group"
        endpoint="/api/repo-groups"
        [fields]="groupFields"
        [columns]="groupColumns"
        [defaults]="{ name: '', path: '', forPrs: false, sortOrder: groups().length }"
        [rowActions]="groupActions"
        [replaceRowButtons]="true"
        (created)="groupCreated($event)"
        (changed)="loadLookups()"
      />
      <ng-template #repoActions let-row>
        <dc-ai-assist-button targetType="Repo" [targetId]="row.id" [label]="row.folderName" />
      </ng-template>
      <dc-crud-page
        title="Repos"
        [rowActions]="repoActions"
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
  private readonly router = inject(Router);
  private readonly pages = viewChildren(CrudPageComponent);

  protected readonly groups = signal<RepoGroup[]>([]);
  protected readonly projects = signal<Project[]>([]);
  protected readonly report = signal<RepoScanReport | null>(null);
  protected readonly scanning = signal<string | null>(null);

  protected readonly groupFields: FieldDef[] = [
    { key: 'name', label: 'Name', type: 'text', required: true },
    { key: 'path', label: 'Path', type: 'folder', required: true, placeholder: '~/Source/repos' },
    { key: 'sortOrder', label: 'Sort order', type: 'number' },
    { key: 'forPrs', label: 'For pull requests', type: 'checkbox' },
  ];

  protected readonly groupColumns: ColumnDef[] = [
    { key: 'sortOrder', label: 'Order' },
    // Locked is a manual hold, shown apart from copy availability (WI-143 R4.4); the note is on group details.
    { key: 'name', label: 'Name', badge: (r) => (r['isLocked'] ? 'Locked' : null) },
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
      { key: 'folderName', label: 'Folder', badge: (r) => (r['missing'] ? 'missing' : null) },
      { key: 'projectId', label: 'Project', format: (r) => projects.get(r['projectId'] as string) ?? '' },
      { key: 'repoGroupId', label: 'Group', format: (r) => groups.get(r['repoGroupId'] as string) ?? '(none)' },
    ];
  });

  /** Menus by row state, so each check returns the same array for an unchanged row. */
  private readonly menus = new Map<string, ActionMenuItem[]>();

  constructor() {
    void this.loadLookups();
  }

  /** Details, Rescan Repos, Edit, Delete and Lock / Unlock (WI-143 D3, R4.1). */
  protected groupMenu(row: Record<string, unknown>): ActionMenuItem[] {
    const locked = !!row['isLocked'];
    const scanning = this.scanning() === row['id'];
    const key = `${locked}:${scanning}`;
    let items = this.menus.get(key);
    if (!items) {
      items = [
        { id: 'details', label: 'Details' },
        { id: 'rescan', label: scanning ? 'Scanning…' : 'Rescan Repos', disabled: scanning, reason: 'A scan is running.' },
        { id: 'edit', label: 'Edit' },
        { id: 'delete', label: 'Delete', danger: true },
        locked ? { id: 'unlock', label: 'Unlock Repo Group' } : { id: 'lock', label: 'Lock Repo Group' },
      ];
      this.menus.set(key, items);
    }
    return items;
  }

  protected async groupAction(
    action: string,
    row: Record<string, unknown> & { id: string },
    edit: (row: Record<string, unknown> & { id: string }) => void,
    remove: (row: Record<string, unknown> & { id: string }) => Promise<void>,
  ): Promise<void> {
    switch (action) {
      case 'details':
        return this.details(row.id);
      case 'rescan':
        return this.rescan(row.id);
      case 'edit':
        return edit(row);
      case 'delete':
        return remove(row);
      case 'lock':
        return this.lock(row.id, String(row['name'] ?? ''));
      case 'unlock':
        return this.unlock(row.id, String(row['name'] ?? ''));
    }
  }

  /** Lock asks for an optional note; it stops new assignments only, existing holders keep their copies (R4.2, R4.8). */
  private async lock(id: string, name: string): Promise<void> {
    const note = await this.dialogs.prompt(
      `Lock Repo Group "${name}"? DevCraft assigns no new work to it until it is unlocked. Work already in it keeps its copies. Add an optional note.`,
      { title: 'Lock Repo Group', confirmLabel: 'Lock', placeholder: 'Why it is locked (optional)' },
    );
    if (note === null) return;
    await this.lockChange(() => this.api.lockRepoGroup(id, note.trim() || null));
  }

  private async unlock(id: string, name: string): Promise<void> {
    const ok = await this.dialogs.confirm(`Unlock Repo Group "${name}"? It becomes eligible for new work on the next automation pass.`, {
      title: 'Unlock Repo Group',
      confirmLabel: 'Unlock',
    });
    if (!ok) return;
    await this.lockChange(() => this.api.unlockRepoGroup(id));
  }

  private async lockChange(send: () => Promise<unknown>): Promise<void> {
    try {
      await send();
      await this.refresh();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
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

  /** Creating a group scans its folder; show what was found and refresh the repo list. */
  protected groupCreated(response: unknown): void {
    const scan = (response as { scan?: RepoScanReport } | null)?.scan;
    if (scan) this.report.set(scan);
    void this.refresh();
  }

  /** Opens the group's detail view: its copies, live branches and holders (WI-6 Req 27). */
  protected details(id: string): void {
    void this.router.navigate(['/repo-groups', id]);
  }

  protected async rescan(id: string): Promise<void> {
    this.scanning.set(id);
    try {
      this.report.set(await this.api.rescanRepoGroup(id));
      await this.refresh();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.scanning.set(null);
    }
  }

  private async refresh(): Promise<void> {
    await Promise.all([this.loadLookups(), ...this.pages().map((p) => p.load())]);
  }
}
