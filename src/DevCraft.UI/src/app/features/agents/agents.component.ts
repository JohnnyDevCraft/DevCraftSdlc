import { Component, inject, signal } from '@angular/core';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { AgentSystem, LibraryItem, Project } from '../../core/models';
import { AgentListComponent } from './agent-list.component';

@Component({
  selector: 'dc-agents',
  imports: [AgentListComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Agent Manager</p>
        <h1>Agents</h1>
      </div>
      <span class="spacer"></span>
      <button type="button" class="btn primary small" (click)="scan()" [disabled]="scanning()">
        {{ scanning() ? 'Scanning…' : 'Reinitialize agents' }}
      </button>
    </header>
    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }

    <section class="panel">
      <header class="panel-head">
        <h2 class="label">Agent systems</h2>
        <span class="count">{{ systems().length }}</span>
      </header>
      <div class="systems">
        @for (s of systems(); track s.id) {
          <article class="system">
            <header>
              <strong class="accent">{{ s.name }}</strong>
              <span class="muted small">{{ s.version }}</span>
              <span class="badge" [class.green]="s.active">{{ s.active ? 'Active' : 'Inactive' }}</span>
            </header>
            <p class="mono small break muted">{{ s.executable }} {{ s.arguments }}</p>
            <p class="mono small break muted" title="Used for None automation runs, which open in a console window">interactive: {{ s.executable }} {{ s.interactiveArguments || '(default)' }}</p>
            <div class="two-col">
              <div>
                <h3 class="label">Models</h3>
                <ul class="chips">
                  @for (m of s.models; track m.id) {
                    <li class="chip" [class.dim]="!m.active" [title]="m.value">{{ m.name }}</li>
                  }
                </ul>
                <button type="button" class="btn ghost small" (click)="addValue(s, 'model')">Add model</button>
              </div>
              <div>
                <h3 class="label">Thinking levels</h3>
                <ul class="chips">
                  @for (t of s.thinkingLevels; track t.id) {
                    <li class="chip" [class.dim]="!t.active" [title]="t.value">{{ t.name }}</li>
                  }
                </ul>
                <button type="button" class="btn ghost small" (click)="addValue(s, 'level')">Add level</button>
              </div>
            </div>
          </article>
        } @empty {
          <p class="muted pad">No agent systems found. Press Reinitialize agents to scan this machine.</p>
        }
      </div>
    </section>

    <dc-agent-list kind="agents" title="Step agents" [systems]="systems()" [projects]="projects()" [skills]="skills()" [governance]="governance()" />
    <dc-agent-list kind="review-agents" title="Review agents" [systems]="systems()" [projects]="projects()" [skills]="skills()" [governance]="governance()" />
  `,
})
export class AgentsComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  protected readonly systems = signal<AgentSystem[]>([]);
  protected readonly projects = signal<Project[]>([]);
  protected readonly skills = signal<LibraryItem[]>([]);
  protected readonly governance = signal<LibraryItem[]>([]);
  protected readonly scanning = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    try {
      const [systems, projects, skills, governance] = await Promise.all([
        this.api.agentSystems(),
        this.api.list<Project>('/api/projects'),
        this.api.list<LibraryItem>(this.api.libraryPath('skills')),
        this.api.list<LibraryItem>(this.api.libraryPath('governance')),
      ]);
      this.systems.set(systems);
      this.projects.set(projects);
      this.skills.set(skills);
      this.governance.set(governance);
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async scan(): Promise<void> {
    this.scanning.set(true);
    try {
      await this.api.scanAgentSystems();
      await this.load();
      this.dialogs.info('Agent systems rescanned.');
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.scanning.set(false);
    }
  }

  protected async addValue(system: AgentSystem, what: 'model' | 'level'): Promise<void> {
    const label = what === 'model' ? 'model' : 'thinking level';
    const value = await this.dialogs.prompt(`The ${label} value passed to ${system.name} (for example "opus" or "high").`, {
      title: `Add ${label}`,
      confirmLabel: 'Next',
      required: true,
    });
    if (!value?.trim()) return;
    const name = await this.dialogs.prompt(`A display name for "${value.trim()}" (optional).`, {
      title: `Add ${label}`,
      confirmLabel: 'Add',
      initial: value.trim(),
    });
    if (name === null) return;
    try {
      if (what === 'model') {
        await this.api.addModel(system.id, name.trim(), value.trim());
      } else {
        await this.api.addLevel(system.id, name.trim(), value.trim());
      }
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}
