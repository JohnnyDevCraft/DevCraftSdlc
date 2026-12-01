import { Component, DestroyRef, computed, inject, input, signal, effect, untracked } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime, filter } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { FILE_TYPES, FILE_TYPE_LABELS, FeatureDetail, FileType, READ_ONLY_FILE_TYPES } from '../../core/models';
import { MarkdownComponent } from '../../shared/markdown';
import { FeatureCardComponent } from '../board/feature-card.component';
import { FeatureAction, FeatureActionsService } from '../board/feature-actions.service';
import { LogEntryFormComponent } from './log-entry-form.component';

@Component({
  selector: 'dc-feature-detail',
  imports: [DatePipe, FormsModule, RouterLink, MarkdownComponent, FeatureCardComponent, LogEntryFormComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label"><a routerLink="/board">Board</a> / Feature</p>
        <h1>{{ detail()?.card?.name ?? 'Feature' }}</h1>
      </div>
      <span class="spacer"></span>
      <button type="button" class="btn ghost small" (click)="exportMarkdown()">Export</button>
      <button type="button" class="btn ghost small" (click)="load()">Refresh</button>
    </header>

    @if (error()) {
      <p class="error-text panel pad" role="alert">{{ error() }}</p>
    }

    @if (detail(); as d) {
      <div class="detail-grid">
        <aside class="detail-side">
          <dc-feature-card [card]="d.card" (action)="act($event)" />
          <section class="panel pad">
            <h2 class="label">Status</h2>
            <p class="accent">{{ d.card.status }}</p>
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
                <button type="button" role="tab" class="tab" [class.active]="docType() === t" [attr.aria-selected]="docType() === t" (click)="selectDoc(t)">
                  {{ label(t) }}
                  @if (hasDoc(t)) {
                    <span class="dot" aria-hidden="true"></span>
                  }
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
                  @if (readOnly()) {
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
                  <p class="muted">No {{ label(docType()) }} document yet.</p>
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
                    <strong class="accent">{{ l.author }}</strong>
                    <span class="badge">{{ l.type }}</span>
                    <span class="badge">{{ l.status }}</span>
                    <span class="muted small">{{ l.logDate | date: 'medium' }}</span>
                  </header>
                  <dc-markdown [text]="l.content" />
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
  protected readonly editingDoc = signal(false);
  protected readonly docDraft = signal('');
  protected readonly busy = signal(false);

  protected readonly readOnly = computed(() => READ_ONLY_FILE_TYPES.includes(this.docType()));

  protected readonly docContents = computed(() => this.detail()?.docs.find((d) => d.type === this.docType())?.contents ?? '');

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
      if (first && detail.docs.length && !detail.docs.some((d) => d.type === this.docType())) {
        this.docType.set(detail.docs[0].type);
      }
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected label(type: FileType): string {
    return FILE_TYPE_LABELS[type] ?? type;
  }

  protected hasDoc(type: FileType): boolean {
    return !!this.detail()?.docs.some((d) => d.type === type && d.contents);
  }

  protected selectDoc(type: FileType): void {
    this.docType.set(type);
    this.editingDoc.set(false);
  }

  protected editDoc(): void {
    if (this.readOnly()) return;
    this.docDraft.set(this.docContents());
    this.editingDoc.set(true);
  }

  protected async saveDoc(): Promise<void> {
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
