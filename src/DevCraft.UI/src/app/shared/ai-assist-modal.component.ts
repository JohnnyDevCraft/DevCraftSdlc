import { Component, computed, inject, input, output, signal } from '@angular/core';
import { ApiService, errorMessage } from '../core/api.service';
import { AgentSystem, AssistTargetType } from '../core/models';
import { activeLevels, activeModels, activeSystems } from './agent-choice';

/**
 * The AI Assistance wizard (R11.2): step 1 picks the agent (last choice, else the built-in agents), step 2 takes the
 * question. Launch opens an interactive agent in the operator's terminal.
 */
@Component({
  selector: 'dc-ai-assist-modal',
  template: `
    <div class="modal-backdrop" (click)="closed.emit()">
      <form class="modal panel" novalidate role="dialog" aria-modal="true" aria-labelledby="assist-title" (click)="$event.stopPropagation()" (submit)="$event.preventDefault(); step() === 1 ? next() : launch()">
        <h2 id="assist-title" class="label">AI Assistance · {{ label() || targetType() }}</h2>
        @if (step() === 1) {
          <p class="muted small">The agent opens in your terminal with DevCraft's instructions and links to this {{ noun() }}. You talk to it there.</p>
          <div class="form-grid">
            <label class="field">
              <span class="label">Agent system</span>
              <select name="assistSystem" (change)="changeSystem(selectValue($event))">
                @if (!system()) {
                  <option value="" selected>(choose)</option>
                }
                @for (s of systems(); track s.id) {
                  <option [value]="s.name" [selected]="s.name === system()">{{ s.name }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Model</span>
              <select name="assistModel" (change)="model.set(selectValue($event))" [disabled]="!system()">
                @if (!model()) {
                  <option value="" selected>(default)</option>
                }
                @for (m of models(); track m.id) {
                  <option [value]="m.value" [selected]="m.value === model()">{{ m.name }}</option>
                }
              </select>
            </label>
            <label class="field">
              <span class="label">Thinking level</span>
              <select name="assistLevel" (change)="level.set(selectValue($event))" [disabled]="!system()">
                <option value="" [selected]="!level()">(default)</option>
                @for (t of levels(); track t.id) {
                  <option [value]="t.value" [selected]="t.value === level()">{{ t.name }}</option>
                }
              </select>
            </label>
          </div>
        } @else {
          <p class="small"><span class="accent">{{ system() }}</span>{{ model() ? ' · ' + model() : '' }}{{ level() ? ' · ' + level() : '' }}</p>
          <label class="field wide">
            <span class="label">Question *</span>
            <textarea name="question" rows="6" placeholder="What do you want to ask?" [value]="question()" (input)="question.set(inputValue($event))" [disabled]="busy()"></textarea>
          </label>
        }
        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }
        <div class="actions">
          <button type="button" class="btn ghost" (click)="closed.emit()" [disabled]="busy()">Cancel</button>
          @if (step() === 1) {
            <button type="submit" class="btn primary" [disabled]="!system()">Next</button>
          } @else {
            <button type="button" class="btn ghost" (click)="step.set(1)" [disabled]="busy()">Back</button>
            <button type="submit" class="btn primary" [disabled]="busy() || !question().trim()">{{ busy() ? 'Launching…' : 'Launch' }}</button>
          }
        </div>
      </form>
    </div>
  `,
})
export class AiAssistModalComponent {
  private readonly api = inject(ApiService);

  readonly targetType = input.required<AssistTargetType>();
  readonly targetId = input<string | null>(null);
  readonly label = input<string>('');
  readonly closed = output<void>();

  protected readonly step = signal<1 | 2>(1);
  protected readonly all = signal<AgentSystem[]>([]);
  protected readonly systems = computed(() => activeSystems(this.all()));
  protected readonly system = signal('');
  protected readonly model = signal('');
  protected readonly level = signal('');
  protected readonly question = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly entry = computed(() => this.systems().find((s) => s.name === this.system()) ?? null);
  protected readonly models = computed(() => activeModels(this.entry()));
  protected readonly levels = computed(() => activeLevels(this.entry()));
  protected readonly noun = computed(() =>
    ({ WorkItem: 'Work Item', LogEntry: 'log entry', Summary: 'summary', Person: 'person', Situation: 'area' })[this.targetType() as string] ??
    this.targetType().toLowerCase(),
  );

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      const [systems, config] = await Promise.all([this.api.agentSystems(), this.api.settings()]);
      this.all.set(systems);
      const last = config.assist?.lastAgent;
      const preset = last?.system ? last : config.builtInAgents;
      const found = this.systems().find((s) => s.name === preset?.system) ?? this.systems()[0];
      if (!found) return;
      this.system.set(found.name);
      const models = activeModels(found);
      this.model.set(found.name === preset?.system && models.some((m) => m.value === preset?.model) ? preset!.model : (models[0]?.value ?? ''));
      this.level.set(found.name === preset?.system && activeLevels(found).some((t) => t.value === preset?.thinkingLevel) ? preset!.thinkingLevel : '');
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected changeSystem(name: string): void {
    this.system.set(name);
    this.model.set(this.models()[0]?.value ?? '');
    this.level.set('');
  }

  protected next(): void {
    if (this.system()) {
      this.error.set(null);
      this.step.set(2);
    }
  }

  protected async launch(): Promise<void> {
    if (!this.question().trim() || this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.assistLaunch({
        targetType: this.targetType(),
        targetId: this.targetId(),
        agentSystem: this.system(),
        model: this.model(),
        thinkingLevel: this.level(),
        question: this.question().trim(),
      });
      this.closed.emit();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected selectValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  protected inputValue(event: Event): string {
    return (event.target as HTMLTextAreaElement).value;
  }
}
