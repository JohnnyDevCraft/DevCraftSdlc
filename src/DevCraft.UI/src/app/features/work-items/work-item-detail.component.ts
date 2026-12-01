import { Component, DestroyRef, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { WorkItemDetail } from '../../core/models';
import { MarkdownComponent } from '../../shared/markdown';

@Component({
  selector: 'dc-work-item-detail',
  imports: [RouterLink, DatePipe, MarkdownComponent],
  template: `
    @if (item(); as w) {
      <header class="page-head">
        <div>
          <p class="label"><a routerLink="/work-items">Work Items</a> / {{ w.displayNumber }}</p>
          <h1><span class="accent">{{ w.titleId }}</span> {{ w.name }}</h1>
        </div>
        <span class="spacer"></span>
        @if (w.status === 'Unapproved') {
          <button type="button" class="btn primary small" (click)="markReady()">Mark Ready</button>
        }
        @if (canImport()) {
          <button type="button" class="btn ghost small" (click)="importFromTracker()">Import from tracker</button>
        }
        <a class="btn ghost small" [routerLink]="['/work-items', w.id, 'edit']">Edit</a>
        @if (w.status !== 'Complete' && w.status !== 'Canceled') {
          <button type="button" class="btn danger-ghost small" (click)="cancel()">Cancel</button>
        }
      </header>

      @if (w.waitingForRepoGroup) {
        <p class="panel pad warn-panel" role="status" data-repo-group-wait>
          <span class="badge warn">Waiting for Repo Group</span>
          <span class="warn-text">
            Waiting for an available Repo Group: every repository it needs must be on the base branch with a clean working tree.
          </span>
        </p>
      }

      @if (w.lastError) {
        <p class="error-text panel pad" role="alert"><span class="label">Last error</span><br />{{ w.lastError }}</p>
      }

      <div class="detail-grid">
        <aside class="detail-side">
          <section class="panel pad">
            <dl class="kv">
              <dt class="label">Status</dt>
              <dd class="accent">{{ w.status }}</dd>
              <dt class="label">System</dt>
              <dd>{{ w.system }}</dd>
              <dt class="label">Automation</dt>
              <dd>{{ w.automationLevel }}</dd>
              @if (w.waitingForRepoGroup) {
                <dt class="label">Repo Group</dt>
                <dd><span class="badge warn">Waiting</span></dd>
              }
              @if (w.externalId) {
                <dt class="label">External ID</dt>
                <dd>{{ w.externalId }}</dd>
              }
              @if (w.externalUrl) {
                <dt class="label">External URL</dt>
                <dd class="break"><a [href]="w.externalUrl" target="_blank" rel="noopener">{{ w.externalUrl }}</a></dd>
              }
              <dt class="label">Created</dt>
              <dd>{{ w.dateCreated | date: 'medium' }}</dd>
              @if (w.dateCompleted) {
                <dt class="label">Completed</dt>
                <dd>{{ w.dateCompleted | date: 'medium' }}</dd>
              }
            </dl>
          </section>
          @if (w.projects.length) {
            <section class="panel pad">
              <h2 class="label">Projects</h2>
              <ul class="plain">
                @for (p of w.projects; track p.projectId) {
                  <li>{{ p.name }} <span class="badge">{{ p.writes ? 'writes' : 'reads' }}</span></li>
                }
              </ul>
            </section>
          }
        </aside>
        <div class="detail-main">
          <section class="panel pad">
            <h2 class="label">Features</h2>
            <div class="table-wrap">
              <table class="table">
                <thead>
                  <tr><th>Name</th><th>Project</th><th>Status</th><th>Branch</th><th>PR</th></tr>
                </thead>
                <tbody>
                  @for (f of w.features; track f.id) {
                    <tr>
                      <td><a [routerLink]="['/features', f.id]">{{ f.name }}</a></td>
                      <td>{{ f.project }}</td>
                      <td><span class="badge">{{ f.status }}</span></td>
                      <td class="mono small break">{{ f.branch }}</td>
                      <td>
                        @if (f.pullRequestUrl) {
                          <a [href]="f.pullRequestUrl" target="_blank" rel="noopener">Open</a>
                        }
                      </td>
                    </tr>
                  } @empty {
                    <tr><td colspan="5" class="muted">No features yet. They are created when the Work Item is marked Ready.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </section>
          @if (w.description) {
            <section class="panel pad"><h2 class="label">Description</h2><dc-markdown [text]="w.description" /></section>
          }
          @if (w.repoSteps) {
            <section class="panel pad"><h2 class="label">Repro steps</h2><dc-markdown [text]="w.repoSteps" /></section>
          }
          @if (w.acceptanceCriteria) {
            <section class="panel pad"><h2 class="label">Acceptance criteria</h2><dc-markdown [text]="w.acceptanceCriteria" /></section>
          }
          @if (w.dossier) {
            <details class="panel pad collapsible" open>
              <summary class="label">Dossier</summary>
              <dc-markdown [text]="w.dossier" />
            </details>
          }
        </div>
      </div>
    } @else if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }
  `,
})
export class WorkItemDetailComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  readonly id = input.required<string>();
  protected readonly item = signal<WorkItemDetail | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly canImport = computed(() => ['ADO', 'Jira', 'Trello'].includes(this.item()?.system ?? ''));

  constructor() {
    effect(() => {
      this.id();
      untracked(() => void this.load());
    });
    inject(EventsService)
      .messages.pipe(debounceTime(300), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => void this.load());
  }

  async load(): Promise<void> {
    try {
      this.item.set(await this.api.workItem(this.id()));
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async markReady(): Promise<void> {
    await this.run(() => this.api.markReady(this.id()));
  }

  protected async cancel(): Promise<void> {
    const ok = await this.dialogs.confirm('Cancel this Work Item and all of its Features? Running agents are stopped.', {
      title: 'Cancel Work Item',
      confirmLabel: 'Cancel Work Item',
      danger: true,
    });
    if (ok) await this.run(() => this.api.cancelWorkItem(this.id()));
  }

  protected async importFromTracker(): Promise<void> {
    const system = this.item()?.system ?? 'tracker';
    const reference = await this.dialogs.prompt(`Paste the ${system} item's URL or ID.`, {
      title: 'Import from tracker',
      confirmLabel: 'Import',
      required: true,
      initial: this.item()?.externalUrl ?? this.item()?.externalId ?? '',
    });
    if (reference && reference.trim()) {
      await this.run(() => this.api.importWorkItem(this.id(), reference.trim()));
      this.dialogs.info('Import started. The Work Item updates when the import agent finishes.');
    }
  }

  private async run(action: () => Promise<unknown>): Promise<void> {
    try {
      await action();
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}
