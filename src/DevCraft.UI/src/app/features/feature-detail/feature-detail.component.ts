import { Component, DestroyRef, computed, inject, input, signal, effect, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime, filter } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { unwrapRemoteInstruction } from '../../core/remote-instruction';
import {
  FILE_TYPES,
  FILE_TYPE_LABELS,
  FeatureDetail,
  FeatureDoc,
  FeatureLogEntry,
  FileType,
  LaunchAvailability,
  LaunchTarget,
  LaunchTargets,
  READ_ONLY_FILE_TYPES,
} from '../../core/models';
import { MarkdownComponent } from '../../shared/markdown';
import { AutoMergeStatusComponent } from '../../shared/auto-merge-status.component';
import { ValidationEvidenceComponent } from '../../shared/validation-evidence.component';
import { FeatureCardComponent } from '../board/feature-card.component';
import { FeatureAction, FeatureActionsService } from '../board/feature-actions.service';
import { LogEntryFormComponent } from './log-entry-form.component';
import { AiAssistButtonComponent } from '../../shared/ai-assist-button.component';

@Component({
  selector: 'dc-feature-detail',
  imports: [DatePipe, FormsModule, RouterLink, MarkdownComponent, FeatureCardComponent, LogEntryFormComponent, AiAssistButtonComponent, ValidationEvidenceComponent, AutoMergeStatusComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label"><a routerLink="/board">Board</a> / Feature</p>
        <h1>{{ detail()?.card?.name ?? 'Feature' }}</h1>
      </div>
      <span class="spacer"></span>
      @if (detail()?.card; as card) {
        <dc-ai-assist-button targetType="Feature" [targetId]="card.id" [label]="card.name" />
      }
      <button type="button" class="btn ghost small" (click)="exportMarkdown()">Export</button>
      <button type="button" class="btn ghost small" (click)="load()">Refresh</button>
    </header>

    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }

    @if (detail(); as d) {
      <div class="detail-grid">
        <aside class="detail-side">
          <dc-feature-card [card]="d.card" [showAssignment]="false" (action)="act($event)" />
          @if (d.card.autoMerge; as merge) {
            <section class="panel pad" data-panel="auto-merge">
              <h2 class="label">Automatic merge</h2>
              <dc-auto-merge-status [merge]="merge" [reasons]="d.autoMergeReasons ?? []" />
            </section>
          }
          @if (d.validation; as validation) {
            <section class="panel pad" data-panel="validation">
              <h2 class="label">Build &amp; Test</h2>
              <dc-validation-evidence [validation]="validation" />
            </section>
          }
          @if (d.card.localOnly && d.card.status === 'Approval') {
            <section class="panel pad" data-local-merge>
              <h2 class="label">Local merge</h2>
              @if (!d.card.canMergeLocally && d.card.mergeLocallyReason) {
                <p class="small muted" data-merge-reason>{{ d.card.mergeLocallyReason }}</p>
              }
              <button type="button" class="btn ghost small" (click)="recheckMerge()" [disabled]="busy()">Recheck merge</button>
            </section>
          }
          <section class="panel pad">
            <h2 class="label">Status</h2>
            <p class="accent">{{ d.card.status }}</p>
            <h2 class="label">Repo group</h2>
            @if (d.card.repoGroup) {
              <div class="launch-row">
                <span data-feature-assignment="repo-group">{{ d.card.repoGroup }}</span>
                <span class="launch-buttons">
                  @for (l of launchButtons(); track l.target) {
                    <button
                      type="button"
                      class="icon-btn"
                      [attr.data-launch]="l.target"
                      [title]="l.enabled ? l.label : l.reason"
                      [attr.aria-label]="l.enabled ? l.label : l.label + ': ' + l.reason"
                      [attr.aria-disabled]="l.enabled ? null : 'true'"
                      [class.is-disabled]="!l.enabled"
                      (click)="launch(l.target, l.enabled)"
                    >
                      @if (!l.enabled && l.reason) {
                        <span class="sr-only">({{ l.reason }})</span>
                      }
                      @if (l.target === 'vscode') {
                        <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M11 2 5 8l6 6M11 2l3 1.5v9L11 14M5 8 2.5 6M5 8l-2.5 2" /></svg>
                      } @else {
                        <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.5"><rect x="1.5" y="2.5" width="13" height="11" rx="1.5" /><path d="m4 6 2 2-2 2M8 10h4" /></svg>
                      }
                    </button>
                  }
                </span>
              </div>
            } @else if (d.waitingForRepoGroup) {
              <p data-feature-assignment="repo-group"><span class="badge warn">Waiting for repo group</span></p>
            } @else {
              <p class="muted" data-feature-assignment="repo-group">Not assigned</p>
            }
            <h2 class="label">Branch</h2>
            @if (d.card.branch) {
              <p class="mono small break" data-feature-assignment="branch">{{ d.card.branch }}</p>
            } @else {
              <p class="muted" data-feature-assignment="branch">Not assigned</p>
            }
            @if (d.card.pullRequestUrl) {
              <h2 class="label">Pull request</h2>
              <p><a [href]="d.card.pullRequestUrl" target="_blank" rel="noopener">{{ d.card.pullRequestUrl }}</a></p>
            }
            @if (d.card.workingCopy) {
              <h2 class="label">Working copy</h2>
              <p class="mono small break">{{ d.card.workingCopy }}</p>
            }
            @if (d.description) {
              <h2 class="label">Description</h2>
              <dc-markdown [text]="d.description" />
            }
          </section>
          <section class="panel pad">
            <h2 class="label">Runs</h2>
            @if (d.runs.length) {
              <ul class="runs">
                @for (r of d.runs; track r.id) {
                  <li>
                    <span class="accent">{{ r.kind }}</span>
                    @if (r.status) {
                      <span> · {{ r.status }}</span>
                    }
                    <span class="muted small"> · {{ r.startedAt | date: 'short' }}</span>
                    <span class="badge" [class.green]="r.outcome === 'Completed'" [class.warn]="r.outcome && r.outcome !== 'Completed'">
                      {{ r.outcome ?? (r.endedAt ? 'Ended' : 'Running') }}
                    </span>
                  </li>
                }
              </ul>
            } @else {
              <p class="muted small">No runs yet.</p>
            }
          </section>
        </aside>

        <div class="detail-main">
          <section class="panel">
            <nav class="tabs" role="tablist" aria-label="Documents">
              @for (t of fileTypes; track t) {
                <button type="button" role="tab" class="tab" [class.active]="isSelected(t)" [attr.aria-selected]="isSelected(t)" (click)="selectDoc(t)">
                  {{ label(t) }}
                  @if (hasDoc(t)) {
                    <span class="dot" aria-hidden="true"></span>
                  }
                </button>
              }
              @for (a of attachments(); track a.id) {
                <button
                  type="button"
                  role="tab"
                  class="tab mono"
                  [attr.data-attachment]="a.id"
                  [class.active]="attachmentId() === a.id"
                  [attr.aria-selected]="attachmentId() === a.id"
                  [title]="a.fileName ?? ''"
                  (click)="selectAttachment(a)"
                >
                  {{ a.fileName ?? 'Attachment' }}
                </button>
              }
            </nav>
            <div class="pad">
              @if (editingDoc()) {
                <textarea class="mono doc-editor" rows="20" name="doc" [(ngModel)]="docDraft"></textarea>
                <div class="actions">
                  <button type="button" class="btn ghost" (click)="editingDoc.set(false)">Cancel</button>
                  <button type="button" class="btn primary" (click)="saveDoc()" [disabled]="busy()">Save</button>
                </div>
              } @else {
                <div class="actions top">
                  @if (attachmentId()) {
                    <span class="muted small">Attached from the DevCraft 1.x feature folder. Read-only.</span>
                  } @else if (readOnly()) {
                    <span class="muted small">Copied from the Work Item. Read-only.</span>
                  }
                  <span class="spacer"></span>
                  @if (!readOnly()) {
                    <button type="button" class="btn ghost small" (click)="editDoc()">Edit</button>
                  }
                </div>
                @if (docContents()) {
                  <dc-markdown [text]="docContents()" />
                } @else {
                  <p class="muted">{{ attachmentId() ? 'This attachment is empty.' : 'No ' + label(docType()) + ' document yet.' }}</p>
                }
              }
            </div>
          </section>

          <section class="panel pad">
            <h2 class="label">Feature log</h2>
            <ol class="log">
              @for (l of d.logs; track l.id) {
                <li class="log-entry">
                  <header>
                    <strong
                      class="accent"
                      [class.remote]="l.origin === 'Manager'"
                      [attr.title]="l.origin === 'Manager' ? 'Queued on DevCraft Manager' : null"
                      >{{ l.author }}</strong
                    >
                    <span class="badge">{{ l.type }}</span>
                    <span class="badge">{{ l.status }}</span>
                    @if (l.iteration) {
                      <span class="badge">Iteration {{ l.iteration }}</span>
                    }
                    <span class="muted small">{{ l.logDate | date: 'medium' }}</span>
                    @if (l.resolvedAt) {
                      <span class="badge green" [attr.title]="l.resolvedAt | date: 'medium'">Resolved by {{ l.resolvedBy }}</span>
                      <button type="button" class="btn ghost small" (click)="reopenLog(l)" [disabled]="busy()">Reopen</button>
                    } @else if (l.type === 'Comment' || l.type === 'Block') {
                      <span class="badge warn">Unresolved</span>
                      <button type="button" class="btn ghost small" (click)="resolveLog(l)" [disabled]="busy()">Resolve</button>
                    }
                  </header>
                  <dc-markdown [text]="logText(l.content)" />
                  @if (l.resolvedAt && l.resolutionNote) {
                    <p class="muted small resolution-note">Resolution: {{ l.resolutionNote }}</p>
                  }
                </li>
              } @empty {
                <li class="muted">No log entries yet.</li>
              }
            </ol>
          </section>
          <!-- Outside the clipped panel so the upload modal (position: fixed) is not clipped. -->
          <section class="compose">
            <dc-log-entry-form [featureId]="d.card.id" (posted)="load()" />
          </section>
        </div>
      </div>
    }
  `,
})
export class FeatureDetailComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);
  private readonly actions = inject(FeatureActionsService);
  private readonly events = inject(EventsService);

  readonly id = input.required<string>();

  protected readonly fileTypes = FILE_TYPES;
  protected readonly detail = signal<FeatureDetail | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly docType = signal<FileType>('Spec');
  /** The selected attachment; attachments share one type, so they are told apart by id. */
  protected readonly attachmentId = signal<string | null>(null);
  protected readonly editingDoc = signal(false);
  protected readonly docDraft = signal('');
  protected readonly busy = signal(false);

  /** Copies and enabled flags from GET /api/features/{id}/launch-targets, the single source (WI-143 A3). */
  protected readonly launchTargets = signal<LaunchTargets | null>(null);
  protected readonly launchButtons = computed(() => {
    const t = this.launchTargets();
    const entry = (target: LaunchTarget, label: string, availability: LaunchAvailability | undefined) => ({
      target,
      label,
      enabled: !!availability?.enabled,
      reason: availability?.reason ?? 'Not available.',
    });
    return [entry('vscode', 'Open in VS Code', t?.vsCode), entry('terminal', 'Open in Terminal', t?.terminal)];
  });

  protected readonly attachments = computed(() => this.detail()?.docs.filter((d) => d.type === 'Attachment') ?? []);

  protected readonly readOnly = computed(() => this.attachmentId() !== null || READ_ONLY_FILE_TYPES.includes(this.docType()));

  protected readonly docContents = computed(() => {
    const id = this.attachmentId();
    const docs = this.detail()?.docs ?? [];
    const doc = id ? docs.find((d) => d.id === id) : docs.find((d) => d.type === this.docType());
    return doc?.contents ?? '';
  });

  constructor() {
    effect(() => {
      this.id();
      untracked(() => void this.load(true));
    });
    this.events.messages
      .pipe(
        filter((e) => e.id === null || e.id === this.id() || e.kind === 'run'),
        debounceTime(300),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => {
        if (!this.editingDoc()) void this.load();
      });
  }

  async load(first = false): Promise<void> {
    try {
      const detail = await this.api.feature(this.id());
      this.detail.set(detail);
      this.error.set(null);
      void this.loadLaunchTargets();
      const attachment = this.attachmentId();
      if (attachment && !detail.docs.some((d) => d.id === attachment)) {
        this.attachmentId.set(null);
      }
      if (first && detail.docs.length && !detail.docs.some((d) => d.type === this.docType())) {
        const document = detail.docs.find((d) => d.type !== 'Attachment');
        if (document) {
          this.selectDoc(document.type);
        } else {
          this.selectAttachment(detail.docs[0]);
        }
      }
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  private async loadLaunchTargets(): Promise<void> {
    try {
      this.launchTargets.set(await this.api.launchTargets(this.id()));
    } catch {
      this.launchTargets.set(null);
    }
  }

  /** Launches in flight, by target; a second click on the same button is ignored (PR #16 review nit). */
  private readonly launching = new Set<LaunchTarget>();

  /**
   * Unavailable buttons stay focusable with aria-disabled, so keyboard and screen-reader users reach the reason, and a
   * click does nothing (PR #16 review S8). The page's launch targets are reused, not fetched again.
   */
  protected async launch(target: LaunchTarget, enabled = true): Promise<void> {
    const card = this.detail()?.card;
    if (!card || !enabled || this.launching.has(target)) return;
    this.launching.add(target);
    try {
      await this.actions.launch(card, target, undefined, this.launchTargets()?.copies);
    } finally {
      this.launching.delete(target);
    }
  }

  /** Remote text arrives wrapped for agents; people read it plain (security review 2, finding 3). */
  protected logText(content: string | null): string | null {
    return unwrapRemoteInstruction(content);
  }

  protected label(type: FileType): string {
    return FILE_TYPE_LABELS[type] ?? type;
  }

  protected hasDoc(type: FileType): boolean {
    return !!this.detail()?.docs.some((d) => d.type === type && d.contents);
  }

  protected isSelected(type: FileType): boolean {
    return this.attachmentId() === null && this.docType() === type;
  }

  protected selectDoc(type: FileType): void {
    this.docType.set(type);
    this.attachmentId.set(null);
    this.editingDoc.set(false);
  }

  protected selectAttachment(doc: FeatureDoc): void {
    this.attachmentId.set(doc.id);
    this.editingDoc.set(false);
  }

  protected editDoc(): void {
    if (this.readOnly()) return;
    this.docDraft.set(this.docContents());
    this.editingDoc.set(true);
  }

  protected async saveDoc(): Promise<void> {
    if (this.readOnly()) return;
    this.busy.set(true);
    try {
      await this.api.saveDoc(this.id(), this.docType(), this.docDraft());
      this.editingDoc.set(false);
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** Resolving needs a note saying what handled the entry (WI-132 R3.8); cancelling the prompt changes nothing. */
  protected async resolveLog(entry: FeatureLogEntry): Promise<void> {
    const note = await this.dialogs.prompt('What handled this entry?', {
      title: 'Resolve log entry',
      confirmLabel: 'Resolve',
      required: true,
      placeholder: 'e.g. Fixed in Parser.cs',
    });
    if (!note?.trim()) return;
    await this.change(() => this.api.resolveLog(this.id(), entry.id, note.trim()));
  }

  protected async reopenLog(entry: FeatureLogEntry): Promise<void> {
    await this.change(() => this.api.reopenLog(this.id(), entry.id));
  }

  private async change(call: () => Promise<unknown>): Promise<void> {
    this.busy.set(true);
    try {
      await call();
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  /** Re-reads the repository: a branch merged by hand is recorded (WI-143 R10.7); otherwise says what still stands in the way. */
  protected async recheckMerge(): Promise<void> {
    this.busy.set(true);
    try {
      const result = await this.api.recheckLocalMerge(this.id());
      this.dialogs.info(result.message);
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async act(action: FeatureAction): Promise<void> {
    const card = this.detail()?.card;
    if (card && (await this.actions.perform(action, card))) {
      await this.load();
    }
  }

  protected async exportMarkdown(): Promise<void> {
    try {
      const text = await this.api.exportFeature(this.id());
      const blob = new Blob([text], { type: 'text/markdown' });
      const link = document.createElement('a');
      link.href = URL.createObjectURL(blob);
      link.download = `${(this.detail()?.card.name ?? 'feature').replace(/[^\w-]+/g, '-')}.md`;
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 1000);
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}
