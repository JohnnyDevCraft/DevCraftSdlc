import { Component, inject, signal } from '@angular/core';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { LibraryItem, Project, ProjectLinks } from '../../core/models';
import { FieldDef, FieldFormComponent } from '../../shared/field-form.component';
import { LinkPickerComponent } from '../../shared/link-picker.component';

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

const EMPTY_LINKS: ProjectLinks = { standardIds: [], architectureIds: [], governanceIds: [] };

@Component({
  selector: 'dc-projects',
  imports: [FieldFormComponent, LinkPickerComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Catalog</p>
        <h1>Projects</h1>
      </div>
      <span class="spacer"></span>
      <button type="button" class="btn primary small" (click)="startNew()">New Project</button>
    </header>
    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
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
          <h2 class="label accent">{{ m['id'] ? 'Edit project' : 'New project' }}</h2>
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

  private setLinks(links: ProjectLinks): void {
    this.standardIds.set([...(links.standardIds ?? [])]);
    this.architectureIds.set([...(links.architectureIds ?? [])]);
    this.governanceIds.set([...(links.governanceIds ?? [])]);
  }
}
