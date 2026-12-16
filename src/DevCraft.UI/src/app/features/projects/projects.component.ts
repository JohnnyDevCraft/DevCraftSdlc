import { Component, inject, signal } from '@angular/core';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { LibraryItem, Project, ProjectImportResult, ProjectLinks } from '../../core/models';
import { FieldDef, FieldFormComponent } from '../../shared/field-form.component';
import { LinkPickerComponent } from '../../shared/link-picker.component';
import { AiAssistButtonComponent } from '../../shared/ai-assist-button.component';
import { AutoMergeSwitchComponent } from '../../shared/auto-merge-switch.component';

const FIELDS: FieldDef[] = [
  { key: 'name', label: 'Name', type: 'text', required: true },
  { key: 'remoteRepoUrl', label: 'Remote URL', type: 'url', placeholder: 'https://github.com/org/repo.git' },
  { key: 'description', label: 'Description', type: 'textarea', rows: 3 },
  { key: 'architecture', label: 'Architecture', type: 'markdown' },
  { key: 'discovery', label: 'Discovery', type: 'markdown' },
  { key: 'theme', label: 'Theme', type: 'markdown' },
  { key: 'design', label: 'Design', type: 'markdown' },
  { key: 'standards', label: 'Standards', type: 'markdown' },
  { key: 'model', label: 'Model', type: 'markdown' },
  { key: 'governance', label: 'Governance', type: 'markdown' },
];

/** Rows of the Version 1 import result panel, in display order. */
const IMPORT_COUNTS: { key: keyof ProjectImportResult; label: string }[] = [
  { key: 'projectsAdded', label: 'Projects added' },
  { key: 'groupsAdded', label: 'Repo Groups added' },
  { key: 'reposAdded', label: 'Repos added' },
  { key: 'featuresAdded', label: 'Features added' },
  { key: 'featuresSkipped', label: 'Features skipped (already imported)' },
  { key: 'workItemsAdded', label: 'Work Items added' },
  { key: 'documentsAdded', label: 'Documents added' },
  { key: 'attachmentsAdded', label: 'Attachments added' },
  { key: 'binaryFilesSkipped', label: 'Binary files skipped' },
];

const IMPORT_CONFIRM =
  'Copy every DevCraft 1.x project into DevCraft 2? Each project brings its repositories (grouped into Repo Groups by ' +
  'their containing folder) and its features. Each feature gets its own Work Item with automation None, and the files ' +
  'in its feature folder are attached to it. Anything already imported is skipped.';

const EMPTY_LINKS: ProjectLinks = { standardIds: [], architectureIds: [], governanceIds: [] };

@Component({
  selector: 'dc-projects',
  imports: [FieldFormComponent, LinkPickerComponent, AiAssistButtonComponent, AutoMergeSwitchComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Catalog</p>
        <h1>Projects</h1>
      </div>
      <span class="spacer"></span>
      @if (importing()) {
        <span class="muted small" role="status">Importing DevCraft 1.x projects…</span>
      }
      <button type="button" class="btn ghost small" (click)="importV1()" [disabled]="importing()">Import projects from DevCraft 1.x</button>
      <button type="button" class="btn primary small" (click)="startNew()">New Project</button>
    </header>
    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }
    @if (importError()) {
      <p class="error-text panel pad" role="alert">{{ importError() }}</p>
    }
    @if (importResult(); as r) {
      <section class="panel pad" data-panel="v1-project-import">
        <header class="panel-head flush">
          <h2 class="label">Imported from DevCraft 1.x</h2>
          <span class="spacer"></span>
          <button type="button" class="btn ghost small" (click)="importResult.set(null)">Dismiss</button>
        </header>
        <p class="small">From <span class="mono break">{{ r.profileFolder }}</span></p>
        <dl class="kv small">
          @for (c of importCounts; track c.key) {
            <dt class="muted">{{ c.label }}</dt>
            <dd [attr.data-count]="c.key">{{ r[c.key] }}</dd>
          }
        </dl>
        @if (r.notes.length) {
          <h3 class="label">Notes</h3>
          <ul class="plain small">
            @for (n of r.notes; track $index) {
              <li>{{ n }}</li>
            }
          </ul>
        }
        @if (r.errors.length) {
          <h3 class="label warn-text">Errors</h3>
          <ul class="plain error-text small">
            @for (e of r.errors; track $index) {
              <li>{{ e }}</li>
            }
          </ul>
        }
      </section>
    }
    <div class="split">
      <nav class="panel list-nav" aria-label="Projects">
        @for (p of projects(); track p.id) {
          <button type="button" class="list-item" [class.active]="model()?.['id'] === p.id" (click)="edit(p)">
            <span>{{ p.name }}</span>
            <span class="muted small break">{{ p.remoteRepoUrl }}</span>
          </button>
        } @empty {
          <p class="muted pad">No projects yet.</p>
        }
      </nav>
      @if (model(); as m) {
        <form class="panel pad" (submit)="$event.preventDefault(); save()">
          <h2 class="label accent">
            {{ m['id'] ? 'Edit project' : 'New project' }}
            @if (m['id']) {
              <dc-ai-assist-button targetType="Project" [targetId]="$any(m['id'])" [label]="$any(m['name'])" />
            }
          </h2>
          @if (m['id']) {
            <section data-project-auto-merge>
              <dc-auto-merge-switch
                name="projectAutoMerge"
                label="Merge finished Features of this project automatically"
                [enabled]="m['autoMerge'] === true"
                [save]="saveAutoMerge"
                (changed)="autoMergeChanged($event)"
              />
              <p class="muted small">Saved at once. The master switch in Settings must be on too.</p>
            </section>
            <section data-project-sync-without-remote>
              <dc-auto-merge-switch
                name="projectSyncWithoutRemote"
                label="Sync without a remote"
                [enabled]="m['syncWithoutRemote'] === true"
                [save]="saveSyncWithoutRemote"
                (changed)="syncWithoutRemoteChanged($event)"
              />
              <p class="muted small">Saved at once. On, this project is sent to DevCraft Manager even with no remote, when Manager accepts local-only projects. Off, it and everything under it stay on this computer.</p>
            </section>
          }
          <dc-field-form [fields]="fields" [model]="m" />
          <div class="links-grid">
            <dc-link-picker label="Standards" [items]="standards()" [(selected)]="standardIds" />
            <dc-link-picker label="Architectures" [items]="architectures()" [(selected)]="architectureIds" />
            <dc-link-picker label="Governance" [items]="governance()" [(selected)]="governanceIds" />
          </div>
          <div class="actions">
            @if (m['id']) {
              <button type="button" class="btn danger-ghost" (click)="remove()">Delete</button>
            }
            <span class="spacer"></span>
            <button type="button" class="btn ghost" (click)="model.set(null)">Close</button>
            <button type="submit" class="btn primary" [disabled]="busy()">Save</button>
          </div>
        </form>
      } @else {
        <div class="panel pad muted">Select a project or create a new one.</div>
      }
    </div>
  `,
})
export class ProjectsComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  protected readonly fields = FIELDS;
  protected readonly importCounts = IMPORT_COUNTS;
  protected readonly importing = signal(false);
  protected readonly importResult = signal<ProjectImportResult | null>(null);
  protected readonly importError = signal<string | null>(null);
  protected readonly projects = signal<Project[]>([]);
  protected readonly model = signal<Record<string, unknown> | null>(null);
  protected readonly standards = signal<LibraryItem[]>([]);
  protected readonly architectures = signal<LibraryItem[]>([]);
  protected readonly governance = signal<LibraryItem[]>([]);
  protected readonly standardIds = signal<string[]>([]);
  protected readonly architectureIds = signal<string[]>([]);
  protected readonly governanceIds = signal<string[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    try {
      const [projects, standards, architectures, governance] = await Promise.all([
        this.api.list<Project>('/api/projects'),
        this.api.list<LibraryItem>(this.api.libraryPath('standards')),
        this.api.list<LibraryItem>(this.api.libraryPath('architectures')),
        this.api.list<LibraryItem>(this.api.libraryPath('governance')),
      ]);
      this.projects.set(projects);
      this.standards.set(standards);
      this.architectures.set(architectures);
      this.governance.set(governance);
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected startNew(): void {
    this.model.set({ name: '', remoteRepoUrl: '', description: '', architecture: '' });
    this.setLinks(EMPTY_LINKS);
  }

  protected async edit(project: Project): Promise<void> {
    this.model.set(structuredClone(project) as unknown as Record<string, unknown>);
    try {
      this.setLinks(await this.api.projectLinks(project.id));
    } catch (e) {
      this.setLinks(EMPTY_LINKS);
      this.dialogs.error(errorMessage(e));
    }
  }

  protected readonly saveAutoMerge = (enabled: boolean) => this.api.setProjectAutoMerge(String(this.model()?.['id']), enabled);

  /** Keeps unsaved edits in the form: only the switch's value changes, here and in the list. */
  protected autoMergeChanged(enabled: boolean): void {
    const id = this.model()?.['id'];
    this.model.update((m) => (m ? { ...m, autoMerge: enabled } : m));
    this.projects.update((all) => all.map((p) => (p.id === id ? { ...p, autoMerge: enabled } : p)));
  }

  protected readonly saveSyncWithoutRemote = (enabled: boolean) =>
    this.api.setProjectSyncWithoutRemote(String(this.model()?.['id']), enabled);

  /** Like the merge switch: only this value changes, here and in the list (WI-151 TASK-077). */
  protected syncWithoutRemoteChanged(enabled: boolean): void {
    const id = this.model()?.['id'];
    this.model.update((m) => (m ? { ...m, syncWithoutRemote: enabled } : m));
    this.projects.update((all) => all.map((p) => (p.id === id ? { ...p, syncWithoutRemote: enabled } : p)));
  }

  protected async save(): Promise<void> {
    const m = this.model();
    if (!m) return;
    if (!String(m['name'] ?? '').trim()) {
      this.dialogs.error('A name is required.');
      return;
    }
    this.busy.set(true);
    try {
      const id = m['id'] as string | undefined;
      const saved = id ? await this.api.update<Project>('/api/projects', id, m) : await this.api.create<Project>('/api/projects', m);
      await this.api.saveProjectLinks(saved.id, {
        standardIds: this.standardIds(),
        architectureIds: this.architectureIds(),
        governanceIds: this.governanceIds(),
      });
      await this.load();
      this.model.set(structuredClone(saved) as unknown as Record<string, unknown>);
      this.dialogs.info('Project saved.');
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    const m = this.model();
    const id = m?.['id'] as string | undefined;
    if (!id) return;
    if (!(await this.dialogs.confirm(`Delete project ${m?.['name']}?`, { title: 'Delete', confirmLabel: 'Delete', danger: true }))) return;
    try {
      await this.api.remove('/api/projects', id);
      this.model.set(null);
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }

  protected async importV1(): Promise<void> {
    const ok = await this.dialogs.confirm(IMPORT_CONFIRM, { title: 'Import projects from DevCraft 1.x', confirmLabel: 'Import' });
    if (!ok) return;
    this.importing.set(true);
    this.importError.set(null);
    try {
      this.importResult.set(await this.api.importProjectsV1());
    } catch (e) {
      this.importResult.set(null);
      this.importError.set(errorMessage(e));
    } finally {
      this.importing.set(false);
    }
    await this.load();
  }

  private setLinks(links: ProjectLinks): void {
    this.standardIds.set([...(links.standardIds ?? [])]);
    this.architectureIds.set([...(links.architectureIds ?? [])]);
    this.governanceIds.set([...(links.governanceIds ?? [])]);
  }
}
