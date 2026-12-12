import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { AGENT_STATUSES, AgentListEntry, AgentRequest, AgentSystem, LibraryItem, Project } from '../../core/models';
import { LinkPickerComponent } from '../../shared/link-picker.component';

interface AgentForm extends AgentRequest {
  id: string | null;
}

/** Step agents or review agents: list plus an editor. */
@Component({
  selector: 'dc-agent-list',
  imports: [FormsModule, LinkPickerComponent],
  template: `
    <section class="panel">
      <header class="panel-head">
        <h2 class="label">{{ title() }}</h2>
        <span class="count">{{ entries().length }}</span>
        <span class="spacer"></span>
        <button type="button" class="btn primary small" (click)="startNew()" [disabled]="!systems().length">New</button>
      </header>

      @if (form(); as f) {
        <form class="editor" (submit)="$event.preventDefault(); save()">
          <h3 class="label accent">{{ f.id ? 'Edit' : 'New' }} {{ review() ? 'review agent' : 'step agent' }}</h3>
          <div class="form-grid">
            <label class="field">
              <span class="label">Name *</span>
              <input name="name" [(ngModel)]="f.name" required />
            </label>
            <label class="field">
              <span class="label">System</span>
              <select name="systemId" [ngModel]="f.systemId" (ngModelChange)="changeSystem($event)">
                @for (s of systems(); track s.id) {
                  <option [ngValue]="s.id">{{ s.name }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Model</span>
              <select name="modelId" [(ngModel)]="f.modelId">
                @for (m of system()?.models ?? []; track m.id) {
                  <option [ngValue]="m.id">{{ m.name }}{{ m.active ? '' : ' (inactive)' }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Thinking level</span>
              <select name="thinkingLevelId" [(ngModel)]="f.thinkingLevelId">
                <option [ngValue]="null">(default)</option>
                @for (t of system()?.thinkingLevels ?? []; track t.id) {
                  <option [ngValue]="t.id">{{ t.name }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Project</span>
              <select name="projectId" [(ngModel)]="f.projectId">
                <option [ngValue]="null">(all projects)</option>
                @for (p of projects(); track p.id) {
                  <option [ngValue]="p.id">{{ p.name }}</option>
                }
              </select>
            </label>
            @if (review()) {
              <label class="field check">
                <input type="checkbox" name="active" [(ngModel)]="f.active" />
                <span class="label">Active</span>
              </label>
            } @else {
              <label class="field">
                <span class="label">Role</span>
                <select name="role" [(ngModel)]="f.role">
                  <option ngValue="Step">Step</option>
                  <option ngValue="BuildTest">Build & Test (local-only repositories, after the reviews)</option>
                </select>
              </label>
              @if (f.role !== 'BuildTest') {
                <label class="field">
                  <span class="label">Status</span>
                  <select name="status" [(ngModel)]="f.status">
                    @for (s of statuses; track s) {
                      <option [ngValue]="s">{{ s }}</option>
                    }
                  </select>
                </label>
                <label class="field check">
                  <input type="checkbox" name="gated" [(ngModel)]="f.gated" />
                  <span class="label">Gated (waits for Run under Gated automation)</span>
                </label>
              }
            }
            <label class="field wide">
              <span class="label">Prompt</span>
              <textarea
                name="personaPrompt"
                rows="18"
                class="mono agent-prompt"
                placeholder="The instructions this agent receives: its role, how it works and what it must produce."
                [(ngModel)]="f.personaPrompt"
              ></textarea>
            </label>
          </div>
          <div class="links-grid">
            <dc-link-picker label="Skills" [items]="skills()" [(selected)]="f.skillIds" />
            <dc-link-picker label="Governance" [items]="governance()" [(selected)]="f.governanceIds" />
          </div>
          <div class="actions">
            <button type="button" class="btn ghost" (click)="form.set(null)">Cancel</button>
            <button type="submit" class="btn primary" [disabled]="busy()">Save</button>
          </div>
        </form>
      }

      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th>Name</th>
              @if (!review()) {
                <th>Status</th>
              }
              <th>System</th>
              <th>Model</th>
              <th>Thinking</th>
              <th>Project</th>
              <th>{{ review() ? 'Active' : 'Gated' }}</th>
              <th class="right">Actions</th>
            </tr>
          </thead>
          <tbody>
            @for (e of entries(); track e.agent.id) {
              <tr>
                <td>{{ e.agent.name }}</td>
                @if (!review()) {
                  <td><span class="badge">{{ e.agent.role === 'BuildTest' ? 'Build & Test' : e.agent.status }}</span></td>
                }
                <td>{{ e.agent.system }}</td>
                <td>{{ e.agent.model }}</td>
                <td>{{ e.agent.thinkingLevel ?? '—' }}</td>
                <td>{{ e.agent.project ?? 'All' }}</td>
                <td>{{ (review() ? e.agent.active : e.agent.gated) ? 'Yes' : 'No' }}</td>
                <td class="right nowrap">
                  <button type="button" class="btn ghost small" (click)="edit(e)">Edit</button>
                  <button type="button" class="btn danger-ghost small" (click)="remove(e)">Delete</button>
                </td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="muted">No {{ title().toLowerCase() }} yet.</td></tr>
            }
          </tbody>
        </table>
      </div>
    </section>
  `,
})
export class AgentListComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  readonly kind = input.required<'agents' | 'review-agents'>();
  readonly title = input.required<string>();
  readonly systems = input.required<AgentSystem[]>();
  readonly projects = input.required<Project[]>();
  readonly skills = input.required<LibraryItem[]>();
  readonly governance = input.required<LibraryItem[]>();

  protected readonly statuses = AGENT_STATUSES;
  protected readonly entries = signal<AgentListEntry[]>([]);
  protected readonly form = signal<AgentForm | null>(null);
  protected readonly busy = signal(false);
  protected readonly review = computed(() => this.kind() === 'review-agents');
  private readonly systemId = signal<string | null>(null);
  protected readonly system = computed(() => this.systems().find((s) => s.id === this.systemId()) ?? null);

  constructor() {
    queueMicrotask(() => void this.load());
  }

  async load(): Promise<void> {
    try {
      this.entries.set(await this.api.agents(this.kind()));
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }

  protected startNew(): void {
    const system = this.systems().find((s) => s.active) ?? this.systems()[0];
    this.systemId.set(system?.id ?? null);
    this.form.set({
      id: null,
      name: '',
      systemId: system?.id ?? '',
      modelId: system?.models.find((m) => m.active)?.id ?? system?.models[0]?.id ?? '',
      thinkingLevelId: null,
      personaPrompt: '',
      projectId: null,
      status: 'Discovery',
      gated: false,
      active: true,
      role: 'Step',
      skillIds: [],
      governanceIds: [],
    });
  }

  protected edit(entry: AgentListEntry): void {
    const a = entry.agent;
    this.systemId.set(a.systemId);
    this.form.set({
      id: a.id,
      name: a.name,
      systemId: a.systemId,
      modelId: a.modelId,
      thinkingLevelId: a.thinkingLevelId,
      personaPrompt: a.personaPrompt,
      projectId: a.projectId,
      status: a.status ?? 'Discovery',
      gated: a.gated ?? false,
      active: a.active ?? true,
      role: a.role ?? 'Step',
      skillIds: [...entry.links.skillIds],
      governanceIds: [...entry.links.governanceIds],
    });
  }

  /** Models and thinking levels belong to a system, so switching system resets them. */
  protected changeSystem(systemId: string): void {
    const f = this.form();
    if (!f) return;
    this.systemId.set(systemId);
    const system = this.systems().find((s) => s.id === systemId);
    f.systemId = systemId;
    f.modelId = system?.models.find((m) => m.active)?.id ?? system?.models[0]?.id ?? '';
    f.thinkingLevelId = null;
  }

  protected async save(): Promise<void> {
    const f = this.form();
    if (!f) return;
    if (!f.name.trim()) {
      this.dialogs.error('A name is required.');
      return;
    }
    if (!f.modelId) {
      this.dialogs.error('Choose a model. Add one to the system first if the list is empty.');
      return;
    }
    const { id, ...body } = f;
    if (this.review()) {
      body.status = null;
      body.gated = false;
      delete body.role;
    } else {
      body.active = null;
      if (body.role === 'BuildTest') {
        // It works on no step, so it has no gate.
        body.status = 'Approval';
        body.gated = false;
      }
    }
    this.busy.set(true);
    try {
      await this.api.saveAgent(this.kind(), id, body);
      this.form.set(null);
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(entry: AgentListEntry): Promise<void> {
    if (!(await this.dialogs.confirm(`Delete ${entry.agent.name}?`, { title: 'Delete agent', confirmLabel: 'Delete', danger: true }))) return;
    try {
      await this.api.deleteAgent(this.kind(), entry.agent.id);
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}
