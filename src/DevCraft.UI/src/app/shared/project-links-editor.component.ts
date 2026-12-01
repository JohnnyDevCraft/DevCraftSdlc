import { Component, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { WorkItemProjectLink } from '../core/models';

export interface ProjectOption {
  id: string;
  name: string;
}

/**
 * A Work Item's Project list (CL-001, AFC-4, AFC-7b): each Project is Writes or Reference Only, with marks for links
 * the agent added or changed. Emits changes; the caller saves them (the detail page through the API, the form locally).
 */
@Component({
  selector: 'dc-project-links-editor',
  imports: [FormsModule],
  template: `
    <ul class="plain project-links" data-project-links>
      @for (link of links(); track link.projectId) {
        <li class="project-link" [attr.data-project]="link.projectId">
          <span class="name">{{ link.name }}</span>
          <span class="badge" [class.accent]="link.writes" data-link-kind>{{ link.writes ? 'Writes' : 'Reference Only' }}</span>
          @if (link.addedBy === 'Agent') {
            <span class="badge muted" data-added-by-agent>added by agent</span>
          }
          @if (link.changedByAgent) {
            <span class="badge muted" data-changed-by-agent>changed by agent</span>
          }
          @if (!locked()) {
            <span class="link-actions">
              <button type="button" class="btn ghost small" (click)="setWrites.emit({ projectId: link.projectId, writes: !link.writes })">
                {{ link.writes ? 'Make Reference Only' : 'Make Writes' }}
              </button>
              <button type="button" class="btn danger-ghost small" [attr.aria-label]="'Remove ' + link.name" (click)="remove.emit(link.projectId)">Remove</button>
            </span>
          }
        </li>
      } @empty {
        <li class="muted" data-project-links-empty>No Projects linked yet. Link at least one before marking the Work Item Ready.</li>
      }
    </ul>
    @if (locked()) {
      @if (lockReason()) {
        <p class="muted small" data-project-links-locked>{{ lockReason() }}</p>
      }
    } @else if (available().length) {
      <div class="project-link-add">
        <select name="addProject" aria-label="Project to link" [ngModel]="choice()" (ngModelChange)="choice.set($event)">
          <option [ngValue]="''">Link a Project…</option>
          @for (p of available(); track p.id) {
            <option [ngValue]="p.id">{{ p.name }}</option>
          }
        </select>
        <select name="addKind" aria-label="Link kind" [ngModel]="writes()" (ngModelChange)="writes.set($event)">
          <option [ngValue]="true">Writes</option>
          <option [ngValue]="false">Reference Only</option>
        </select>
        <button type="button" class="btn small" [disabled]="!choice()" (click)="addChoice()">Link</button>
      </div>
    }
  `,
})
export class ProjectLinksEditorComponent {
  readonly links = input.required<WorkItemProjectLink[]>();
  readonly projects = input<ProjectOption[]>([]);
  readonly locked = input(false);
  readonly lockReason = input<string | null>(null);

  readonly add = output<{ projectId: string; writes: boolean }>();
  readonly setWrites = output<{ projectId: string; writes: boolean }>();
  readonly remove = output<string>();

  protected readonly choice = signal('');
  protected readonly writes = signal(true);
  protected readonly available = computed(() => {
    const linked = new Set(this.links().map((l) => l.projectId));
    return this.projects().filter((p) => !linked.has(p.id));
  });

  protected addChoice(): void {
    const projectId = this.choice();
    if (!projectId) return;
    this.add.emit({ projectId, writes: this.writes() });
    this.choice.set('');
    this.writes.set(true);
  }
}
