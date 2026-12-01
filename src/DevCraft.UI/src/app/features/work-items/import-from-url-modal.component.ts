import { Component, computed, inject, output, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ApiService, errorMessage } from '../../core/api.service';
import { AgentSystem, IMPORT_SYSTEMS, ImportSystem } from '../../core/models';
import { activeLevels, activeModels, activeSystems, isHttpUrl } from '../../shared/agent-choice';

/**
 * Two-step import of a Work Item from a tracker URL: first the tracker and URL, then the agent that runs the
 * import (preselected from the WorkItem Init agent in settings). On success it opens the new Work Item.
 */
@Component({
  selector: 'dc-import-from-url-modal',
  template: `
    <div class="modal-backdrop" (click)="close()">
      <form class="modal panel" novalidate role="dialog" aria-modal="true" aria-labelledby="import-url-title" (click)="$event.stopPropagation()" (submit)="$event.preventDefault(); step() === 1 ? next() : submit()">
        <h2 id="import-url-title" class="label">Import from URL{{ step() === 2 ? ' · agent' : '' }}</h2>
        <p class="muted small">Imported Work Items start with automation None. Change it on the Work Item when you are ready.</p>

        @if (step() === 1) {
          <div class="form-grid">
            <label class="field">
              <span class="label">System</span>
              <select name="system" (change)="chooseSystem(selectValue($event))">
                @for (s of systems; track s) {
                  <option [value]="s" [selected]="s === system()">{{ s }}</option>
                }
              </select>
            </label>
            <label class="field wide">
              <span class="label">URL *</span>
              <input name="url" type="url" required placeholder="https://" [value]="url()" (input)="url.set(inputValue($event))" />
            </label>
          </div>
        } @else {
          <p class="small"><span class="accent">{{ system() }}</span> · <span class="mono break">{{ url() }}</span></p>
          <div class="form-grid">
            <label class="field">
              <span class="label">Agent system</span>
              <select name="agentSystem" (change)="changeSystem(selectValue($event))">
                @for (s of agentSystems(); track s.id) {
                  <option [value]="s.id" [selected]="s.id === agentSystemId()">{{ s.name }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Model</span>
              <select name="model" (change)="modelId.set(selectValue($event))">
                @for (m of models(); track m.id) {
                  <option [value]="m.id" [selected]="m.id === modelId()">{{ m.name }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Thinking level</span>
              <select name="thinkingLevel" (change)="thinkingLevelId.set(selectValue($event) || null)">
                <option value="" [selected]="!thinkingLevelId()">(default)</option>
                @for (t of levels(); track t.id) {
                  <option [value]="t.id" [selected]="t.id === thinkingLevelId()">{{ t.name }}</option>
                }
              </select>
            </label>
          </div>
          @if (!agentSystems().length) {
            <p class="warn-text small">No active agent system. Activate one under Agents first.</p>
          }
        }

        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }

        <div class="actions">
          <button type="button" class="btn ghost" (click)="close()" [disabled]="busy()">Cancel</button>
          @if (step() === 1) {
            <button type="submit" class="btn primary">Next</button>
          } @else {
            <button type="button" class="btn ghost" (click)="back()" [disabled]="busy()">Back</button>
            <button type="submit" class="btn primary" [disabled]="busy() || !agentSystemId() || !modelId()">{{ busy() ? 'Importing…' : 'Import' }}</button>
          }
        </div>
      </form>
    </div>
  `,
})
export class ImportFromUrlModalComponent {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  readonly closed = output<void>();

  protected readonly systems = IMPORT_SYSTEMS;
  protected readonly step = signal<1 | 2>(1);
  protected readonly system = signal<ImportSystem>('ADO');
  protected readonly url = signal('');
  protected readonly agentSystemId = signal('');
  protected readonly modelId = signal('');
  protected readonly thinkingLevelId = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly allSystems = signal<AgentSystem[]>([]);
  private preferred: { system: string; model: string; thinkingLevel: string } | null = null;

  protected readonly agentSystems = computed(() => activeSystems(this.allSystems()));
  private readonly chosen = computed(() => this.agentSystems().find((s) => s.id === this.agentSystemId()) ?? null);
  protected readonly models = computed(() => activeModels(this.chosen()));
  protected readonly levels = computed(() => activeLevels(this.chosen()));

  constructor() {
    void this.loadChoices();
  }

  private async loadChoices(): Promise<void> {
    try {
      const [systems, settings] = await Promise.all([this.api.agentSystems(), this.api.settings().catch(() => null)]);
      this.preferred = settings?.builtInAgents ?? null;
      this.allSystems.set(systems);
      this.preselect();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  /** Picks the settings' WorkItem Init agent when it is active, else the first active system and model. */
  private preselect(): void {
    const systems = this.agentSystems();
    const system = systems.find((s) => s.name === this.preferred?.system) ?? systems[0];
    if (!system) return;
    this.agentSystemId.set(system.id);
    const models = activeModels(system);
    const preferredModel = system.name === this.preferred?.system ? models.find((m) => m.value === this.preferred?.model) : undefined;
    this.modelId.set((preferredModel ?? models[0])?.id ?? '');
    const level =
      system.name === this.preferred?.system ? activeLevels(system).find((t) => t.value === this.preferred?.thinkingLevel) : undefined;
    this.thinkingLevelId.set(level?.id ?? null);
  }

  protected chooseSystem(value: string): void {
    const system = this.systems.find((s) => s === value);
    if (system) this.system.set(system);
  }

  protected changeSystem(id: string): void {
    this.agentSystemId.set(id);
    this.modelId.set(this.models()[0]?.id ?? '');
    this.thinkingLevelId.set(null);
  }

  protected next(): void {
    if (!this.url().trim()) {
      this.error.set('Enter the URL of the item to import.');
      return;
    }
    if (!isHttpUrl(this.url())) {
      this.error.set('The URL must start with http:// or https://.');
      return;
    }
    this.error.set(null);
    this.step.set(2);
  }

  protected back(): void {
    this.error.set(null);
    this.step.set(1);
  }

  protected async submit(): Promise<void> {
    if (!this.agentSystemId() || !this.modelId()) {
      this.error.set('Choose an agent system and a model.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await this.api.importWorkItemFromUrl({
        system: this.system(),
        url: this.url().trim(),
        agentSystemId: this.agentSystemId(),
        modelId: this.modelId(),
        thinkingLevelId: this.thinkingLevelId(),
      });
      this.closed.emit();
      await this.router.navigate(['/work-items', result.workItemId]);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected close(): void {
    if (!this.busy()) this.closed.emit();
  }

  protected selectValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  protected inputValue(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }
}
