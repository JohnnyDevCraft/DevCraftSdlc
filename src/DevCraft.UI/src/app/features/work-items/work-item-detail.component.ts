import { Component, DestroyRef, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime } from 'rxjs';
import { ApiError, ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { Project, WorkItemDetail } from '../../core/models';
import { ActionableFeature, FeatureAction, FeatureActionsService, availableActions, featureActionLabels } from '../board/feature-actions.service';
import { ActionMenuComponent, ActionMenuItem } from '../../shared/action-menu.component';
import { MarkdownComponent } from '../../shared/markdown';
import { ProjectLinksEditorComponent, ProjectOption } from '../../shared/project-links-editor.component';
import { AiAssistButtonComponent } from '../../shared/ai-assist-button.component';

@Component({
  selector: 'dc-work-item-detail',
  imports: [RouterLink, DatePipe, MarkdownComponent, ProjectLinksEditorComponent, AiAssistButtonComponent, ActionMenuComponent],
  template: `
    @if (item(); as w) {
      <header class="page-head">
        <div>
          <p class="label"><a routerLink="/work-items">Work Items</a> / {{ w.displayNumber }}</p>
          <h1><span class="accent">{{ w.titleId }}</span> {{ w.name }}</h1>
        </div>
        <span class="spacer"></span>
        <dc-ai-assist-button targetType="WorkItem" [targetId]="w.id" [label]="w.titleId + ' ' + w.name" />
        @if (w.status === 'Unapproved') {
          <button
            type="button"
            class="btn primary small"
            data-mark-ready
            [disabled]="!w.projects.length"
            [attr.title]="w.projects.length ? null : noProjects"
            (click)="markReady()"
          >
            Mark Ready
          </button>
        }
        @if (canImport()) {
          <button type="button" class="btn ghost small" (click)="importFromTracker()">Import from tracker</button>
        }
        <a class="btn ghost small" [routerLink]="['/work-items', w.id, 'edit']">Edit</a>
        <button type="button" class="btn ghost small" data-refresh [disabled]="refreshing()" (click)="refresh()">{{ refreshing() ? 'Refreshing…' : 'Refresh' }}</button>
        @if (w.status !== 'Complete' && w.status !== 'Canceled') {
          <button type="button" class="btn danger-ghost small" (click)="cancel()">Cancel</button>
        }
      </header>

      @if (w.waitingForRepoGroup) {
        <div class="panel pad warn-panel" role="status" data-repo-group-wait>
          <p>
            <span class="badge warn">Waiting for Repo Group</span>
            <span class="warn-text">
              Waiting for an available Repo Group: every repository it needs must be on the base branch with a clean working tree.
            </span>
          </p>
          @if (w.waitReasons?.length) {
            <ul class="plain wait-reasons" data-wait-reasons>
              @for (r of w.waitReasons; track $index) {
                <li [attr.data-reason]="r.reason">
                  {{ r.message }}
                  @if (r.reason === 'NoCopyInGroup' || r.reason === 'PathNotRooted') {
                    <a routerLink="/repo-groups">Repo Groups</a>
                  }
                </li>
              }
            </ul>
          }
          <p class="actions">
            <button type="button" class="btn ghost small" data-rerun-init (click)="rerunInit()">Rerun Init</button>
          </p>
        </div>
      }

      @if (w.lastError && !w.lastErrorDismissed) {
        <div class="panel pad last-error" role="alert" data-last-error>
          <p class="error-text"><span class="label">Last error</span><br />{{ w.lastError }}</p>
          <p class="actions">
            <button
              type="button"
              class="btn ghost small"
              data-dismiss-error
              aria-label="Dismiss last error"
              [disabled]="dismissing()"
              (click)="dismissError()"
            >
              {{ dismissing() ? 'Dismissing…' : 'Dismiss' }}
            </button>
            @if (dismissFailure()) {
              <span class="error-text small" data-dismiss-error-message>{{ dismissFailure() }}</span>
            }
          </p>
        </div>
      }

      @if (w.initFailure && !w.initRunning) {
        <div class="panel pad" data-init-failure>
          <p>
            @if (w.initFailure.authRequired) {
              WorkItem Init stopped because the tracker needs you to sign in, which an unattended run cannot do.
            } @else {
              WorkItem Init failed.
            }
            Run it in your default terminal with the same prompt, and answer the agent there.
          </p>
          <p class="actions">
            <button type="button" class="btn primary small" data-init-interactive (click)="initInteractive()">
              Run Init interactively
            </button>
          </p>
        </div>
      }

      <div class="detail-grid">
        <aside class="detail-side">
          <section class="panel pad">
            <dl class="kv">
              <dt class="label">Status</dt>
              <dd class="accent">
                {{ w.status }}
                @if (w.activeRunLabel) {
                  <span class="badge green running" data-running role="status">{{ w.activeRunLabel }}</span>
                }
              </dd>
              <dt class="label">System</dt>
              <dd>{{ w.system }}</dd>
              <dt class="label">Automation</dt>
              <dd>{{ w.automationLevel }}</dd>
              <div class="kv-pair" data-repo-group-summary>
                <dt class="label">{{ repoGroupSummary().label }}</dt>
                <dd>
                  @if (repoGroupSummary().value === 'Waiting') {
                    <span class="badge warn">Waiting</span>
                  } @else {
                    {{ repoGroupSummary().value }}
                  }
                </dd>
              </div>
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
          <section class="panel pad" data-projects-panel>
            <h2 class="label">Projects</h2>
            <dc-project-links-editor
              [links]="w.projects"
              [projects]="projectOptions()"
              [locked]="linksLocked()"
              [lockReason]="lockReason()"
              (add)="addLink($event.projectId, $event.writes)"
              (setWrites)="setWrites($event.projectId, $event.writes)"
              (remove)="removeLink($event)"
            />
            @if (w.status === 'Unapproved' && !w.projects.length) {
              <p class="muted small" data-no-projects>{{ noProjects }}</p>
            }
          </section>
        </aside>
        <div class="detail-main">
          <section class="panel pad">
            <h2 class="label">Features</h2>
            @if (mergeRollUp(); as rollUp) {
              <p class="small muted" data-merge-rollup>{{ rollUp }}</p>
            }
            <div class="table-wrap">
              <table class="table">
                <thead>
                  <tr><th>Name</th><th>Project</th><th>Status</th><th>Repo group</th><th>Branch</th><th>PR</th><th></th></tr>
                </thead>
                <tbody>
                  @for (f of w.features; track f.id) {
                    <tr>
                      <td><a [routerLink]="['/features', f.id]">{{ f.name }}</a></td>
                      <td>{{ f.project }}</td>
                      <td>
                        <span class="badge">{{ f.status }}</span>
                        @if (f.running) {
                          <span class="badge green" data-feature-running>Running</span>
                        }
                      </td>
                      <td data-feature-repo-group [class.muted]="!f.repoGroup">
                        @if (f.repoGroup) {
                          {{ f.repoGroup }}
                        } @else if (w.waitingForRepoGroup) {
                          <span class="badge warn">Waiting</span>
                        } @else {
                          {{ notAssigned }}
                        }
                      </td>
                      <td class="small break" data-feature-branch [class.mono]="!!f.branch" [class.muted]="!f.branch">{{ f.branch ?? notAssigned }}</td>
                      <td>
                        @if (f.pullRequestUrl) {
                          <span class="badge" data-feature-path>PR</span>
                          <a [href]="f.pullRequestUrl" target="_blank" rel="noopener">Open</a>
                        } @else if (f.localOnly) {
                          <span class="badge" data-feature-path>{{ localOnlyLabel }}</span>
                        }
                        @if (f.localMergeStatus === 'Merged' || f.localMergeStatus === 'MergedManually') {
                          <span class="badge green" data-feature-merged>{{ f.localMergeStatus === 'Merged' ? 'Merged' : 'Merged manually' }}</span>
                        }
                      </td>
                      <td class="cell-actions" data-feature-menu>
                        @if (rowMenus().get(f.id); as items) {
                          <dc-action-menu [items]="items" [label]="'Actions for ' + f.name" [up]="$last && !$first" (picked)="act($any($event), f)" />
                        }
                      </td>
                    </tr>
                  } @empty {
                    <tr><td colspan="7" class="muted">No features yet. They are created when the Work Item is marked Ready.</td></tr>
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
  private readonly featureActions = inject(FeatureActionsService);
  protected readonly noProjects = 'Link at least one Project before marking this Work Item Ready.';
  protected readonly notAssigned = 'Not assigned';
  protected readonly dismissing = signal(false);
  protected readonly dismissFailure = signal<string | null>(null);

  /**
   * Where the Work Item's Features live (WI-4 R4.4): the one group every Feature with a repo shares, "multiple", or
   * Waiting / Not assigned. Only the Features' own assignments count; nothing is inferred from the Project.
   */
  protected readonly repoGroupSummary = computed(() => {
    const w = this.item();
    const groups = [...new Set((w?.features ?? []).map((f) => f.repoGroup).filter((g): g is string => !!g))];
    if (groups.length > 1) return { label: 'Repo groups', value: 'multiple' };
    if (groups.length === 1) return { label: 'Repo group', value: groups[0] };
    return { label: 'Repo group', value: w?.waitingForRepoGroup ? 'Waiting' : this.notAssigned };
  });
  protected readonly projectOptions = signal<ProjectOption[]>([]);
  protected readonly linksLocked = computed(() => {
    const w = this.item();
    return !w || w.status === 'Complete' || w.status === 'Canceled' || !!w.initRunning;
  });
  protected readonly lockReason = computed(() =>
    this.item()?.initRunning ? 'WorkItem Init is running; wait for it to finish.' : null,
  );

  readonly id = input.required<string>();
  protected readonly item = signal<WorkItemDetail | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly refreshing = signal(false);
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

  /** Reloads on request, so status changes show without waiting for a server event. */
  protected async refresh(): Promise<void> {
    this.refreshing.set(true);
    try {
      await this.load();
    } finally {
      this.refreshing.set(false);
    }
  }

  async load(): Promise<void> {
    try {
      this.item.set(await this.api.workItem(this.id()));
      if (!this.projectOptions().length) {
        const projects = await this.api.list<Project>('/api/projects').catch(() => [] as Project[]);
        this.projectOptions.set((projects ?? []).map((p) => ({ id: p.id, name: p.name })).sort((a, b) => a.name.localeCompare(b.name)));
      }
      this.error.set(null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  /**
   * Dismisses the error shown, by its lastErrorAt (WI-4 R2.5–R2.7). Visibility comes only from the server: after a
   * success or a 409 (a newer error) the item reloads; other failures leave the alert with an inline message.
   */
  protected async dismissError(): Promise<void> {
    const w = this.item();
    if (!w) return;
    this.dismissing.set(true);
    this.dismissFailure.set(null);
    try {
      await this.api.dismissWorkItemError(w.id, w.lastErrorAt ?? null);
      await this.load();
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        await this.load();
      } else {
        this.dismissFailure.set(`Could not dismiss: ${errorMessage(e)}`);
      }
    } finally {
      this.dismissing.set(false);
    }
  }

  protected async rerunInit(): Promise<void> {
    await this.run(() => this.api.rerunInit(this.id()));
  }

  protected async initInteractive(): Promise<void> {
    await this.run(() => this.api.initInteractive(this.id()));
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

  /**
   * The row's Feature as the shared action list reads it (WI-143 D13). Running by either flag counts as active, the same
   * rule as the CLI's ActionableFeature; older services send only running (PR #16 review nit).
   */
  private actionable(f: WorkItemDetail['features'][number]): ActionableFeature {
    return {
      id: f.id,
      name: f.name,
      status: f.status,
      branch: f.branch,
      workingCopy: f.workingCopy,
      isActive: !!f.isActive || !!f.running,
      waitingForOperator: f.waitingForOperator ?? false,
      canMergeLocally: f.canMergeLocally ?? false,
    };
  }

  protected readonly localOnlyLabel = 'Local-only — no PR';

  /**
   * Per-Feature merge progress for a Work Item with local-only Features (WI-143 R9.2): informational only; each Feature
   * merges and completes on its own, so nothing here suggests the Work Item merges as one.
   */
  protected readonly mergeRollUp = computed(() => {
    const features = (this.item()?.features ?? []).filter((f) => f.status !== 'Canceled');
    if (!features.some((f) => f.localOnly)) {
      return null;
    }

    const merged = features.filter((f) => f.localMergeStatus === 'Merged' || f.localMergeStatus === 'MergedManually' || f.status === 'Complete').length;
    return `${merged} of ${features.length} merged`;
  });

  /** Each row's menu: the same actions as the card and the details view, from the one list (R3.2). Empty rows get none. */
  protected readonly rowMenus = computed(() => {
    const menus = new Map<string, ActionMenuItem[]>();
    for (const f of this.item()?.features ?? []) {
      const items = availableActions(this.actionable(f)).map((a) => ({ id: a, label: featureActionLabels[a], danger: a === 'cancel' }));
      if (items.length) menus.set(f.id, items);
    }
    return menus;
  });

  /** Runs a row action; any state change reloads the Work Item (R3.3). Release keeps its confirm and Make safe flow in perform. */
  protected async act(action: FeatureAction, f: WorkItemDetail['features'][number]): Promise<void> {
    const changed = await this.featureActions.perform(action, this.actionable(f));
    if (changed) await this.load();
  }

  protected addLink(projectId: string, writes: boolean): Promise<void> {
    const id = this.id();
    return this.changeLinks((confirm) => this.api.addWorkItemProject(id, projectId, writes, confirm));
  }

  protected setWrites(projectId: string, writes: boolean): Promise<void> {
    const id = this.id();
    return this.changeLinks((confirm) => this.api.setWorkItemProjectWrites(id, projectId, writes, confirm));
  }

  protected removeLink(projectId: string): Promise<void> {
    const id = this.id();
    return this.changeLinks((confirm) => this.api.removeWorkItemProject(id, projectId, confirm));
  }

  /**
   * Saves a Project list change. A change that would create or cancel Features comes back as a warning; the operator
   * confirms, and it is sent again with confirm (CL-009).
   */
  private async changeLinks(send: (confirm: boolean) => Promise<unknown>): Promise<void> {
    try {
      await send(false);
      await this.load();
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.warning) {
        const ok = await this.dialogs.confirm(e.warning, { title: 'Change the Project list', confirmLabel: 'Change it', danger: true });
        if (ok) await this.run(() => send(true));
        return;
      }
      this.dialogs.error(errorMessage(e));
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
