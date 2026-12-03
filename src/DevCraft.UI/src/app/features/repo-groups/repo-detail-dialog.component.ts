import { Component, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiError, ApiService, errorMessage } from '../../core/api.service';
import { CopyHolder, RepoDetailRow, RepoResetPreview } from '../../core/models';

/**
 * One working copy: live state, holders and cleanup state, with Reset Repository and Retry cleanup (WI-6 Req 28).
 * Reset always loads the preview first and shows what would happen; with blockers it cannot be confirmed. The confirm
 * sends the holders the preview listed, so if a tick changed them meanwhile the service asks again with the new effects.
 */
@Component({
  selector: 'dc-repo-detail-dialog',
  imports: [RouterLink],
  template: `
    @let r = row();
    <div class="modal-backdrop" (click)="close()">
      <div class="modal panel wide" role="dialog" aria-modal="true" aria-labelledby="repo-dialog-title" (click)="$event.stopPropagation()">
        <h2 id="repo-dialog-title" class="label">{{ r.projectName }} · {{ r.folderName }}</h2>
        <p class="mono small break">{{ r.path }}</p>
        <dl class="card-meta">
          <dt class="label">Branch</dt>
          <dd class="mono small">{{ r.detached ? 'detached HEAD' : (r.branch ?? '—') }}</dd>
          <dt class="label">Base branch</dt>
          <dd class="mono small">{{ r.baseBranch ?? '—' }}</dd>
          <dt class="label">Upstream</dt>
          <dd class="small">
            {{ r.upstream ?? 'none' }}
            @if (r.upstream) {
              <span class="muted">({{ r.ahead }} ahead, {{ r.behind }} behind, as of last fetch)</span>
            }
          </dd>
          <dt class="label">Changes</dt>
          <dd class="small">{{ r.dirtyCount }} uncommitted, {{ r.unpushed }} unpushed</dd>
          <dt class="label">Cleanup</dt>
          <dd class="small">
            {{ r.cleanupStatus }}
            @if (r.cleanupError) {
              <span class="warn-text">{{ r.cleanupError }}</span>
            }
          </dd>
        </dl>
        <h3 class="label">Holders</h3>
        @if (r.holders.length) {
          <ul class="plain small">
            @for (h of r.holders; track $index) {
              <li>
                <span class="badge" [class.reserved]="h.kind === 'ReadOnly'">{{ kindLabel(h) }}</span>
                <a [routerLink]="['/work-items', h.workItemId]">WI-{{ h.number }} {{ h.title }}</a>
                @if (h.featureId) {
                  · <a [routerLink]="['/features', h.featureId]">{{ h.featureName }}</a> ({{ h.status }})
                }
                @if (h.isActive) {
                  <span class="badge green">Running</span>
                }
              </li>
            }
          </ul>
        } @else {
          <p class="muted small">No Work Item holds this copy.</p>
        }

        @if (preview(); as p) {
          <section class="panel pad" data-reset-confirm>
            <h3 class="label">Reset {{ p.path }} to {{ p.baseBranch }}</h3>
            <p class="small">
              @if (p.dirtyCount === 0 && p.unpushedCount === 0) {
                No uncommitted changes or unpushed commits.
              } @else {
                {{ p.dirtyCount }} uncommitted change(s), {{ p.unpushedCount }} unpushed commit(s).
              }
            </p>
            @if (p.effects.length) {
              <p class="small">Affected Features:</p>
              <ul class="plain small">
                @for (e of p.effects; track $index) {
                  <li>{{ e }}</li>
                }
              </ul>
            } @else {
              <p class="small muted">No Feature holds this copy.</p>
            }
            @if (p.blockers.length) {
              <div data-blockers>
                <p class="small warn-text">Reset is not possible yet:</p>
                <ul class="plain small">
                  @for (b of p.blockers; track $index) {
                    <li class="warn-text">{{ b }}</li>
                  }
                </ul>
              </div>
            }
            <div class="actions">
              <button type="button" class="btn ghost" data-cancel-reset (click)="preview.set(null)" [disabled]="busy()">Cancel</button>
              <button type="button" class="btn danger" data-confirm-reset (click)="confirmReset()" [disabled]="busy() || p.blockers.length > 0">
                {{ busy() ? 'Resetting…' : 'Reset Repository' }}
              </button>
            </div>
          </section>
        }

        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }
        @if (result()) {
          <p class="small accent" role="status" data-result>{{ result() }}</p>
        }
        @if (retryBlocked(); as reason) {
          <p class="small muted" data-retry-reason>{{ reason }}</p>
        }
        <div class="actions">
          <button type="button" class="btn ghost" (click)="close()" [disabled]="busy()">Close</button>
          @if (r.cleanupStatus === 'Failed') {
            <button type="button" class="btn" data-retry (click)="retry()" [disabled]="busy() || !!retryBlocked()">Retry cleanup</button>
          }
          @if (!preview()) {
            <button type="button" class="btn primary" data-reset (click)="loadPreview()" [disabled]="busy()">Reset Repository</button>
          }
        </div>
      </div>
    </div>
  `,
})
export class RepoDetailDialogComponent {
  private readonly api = inject(ApiService);

  readonly row = input.required<RepoDetailRow>();
  /** Emits true when something changed, so the group view reloads. */
  readonly closed = output<boolean>();
  /** Emits after each Reset or Retry, so the group view reloads and passes this dialog the fresh row. */
  readonly changed = output<void>();

  protected readonly preview = signal<RepoResetPreview | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly result = signal<string | null>(null);
  private touched = false;

  /** Retry has no confirmation, so it never touches held work (D20); the service refuses it the same way. */
  protected readonly retryBlocked = computed(() => {
    const r = this.row();
    if (r.cleanupStatus !== 'Failed' || !r.holders.length) return null;
    return `Held by ${r.holders.map((h) => this.describe(h)).join(', ')}; use Reset Repository, which shows the affected work.`;
  });

  protected kindLabel(h: CopyHolder): string {
    return h.kind === 'Writes' ? 'Writes' : h.kind === 'ReadOnly' ? 'Reference only' : 'Reviewing';
  }

  protected async loadPreview(): Promise<void> {
    await this.run(async () => this.preview.set(await this.api.repoResetPreview(this.row().repoId)));
  }

  protected async confirmReset(): Promise<void> {
    const p = this.preview();
    const expected = (p?.holders ?? []).filter((h) => h.kind === 'Writes' && h.featureId).map((h) => h.featureId as string);
    await this.run(async () => {
      try {
        await this.api.resetRepo(this.row().repoId, true, expected);
        this.result.set(`${p?.path ?? this.row().path} is back on ${p?.baseBranch ?? 'its base branch'} and up to date.`);
        this.preview.set(null);
      } catch (e) {
        if (e instanceof ApiError && e.status === 409 && e.warning) {
          // The holders changed since the preview; nothing was done. Show the current effects and ask again.
          this.preview.set(await this.api.repoResetPreview(this.row().repoId));
        } else {
          // A failed reset can still have blocked Features and quarantined the copy.
          this.preview.set(null);
          this.markChanged();
        }
        throw e;
      }
      this.markChanged();
    });
  }

  protected async retry(): Promise<void> {
    await this.run(async () => {
      try {
        await this.api.retryRepoCleanup(this.row().repoId);
        this.result.set(`${this.row().path} is back on its base branch and available again.`);
      } finally {
        this.markChanged();
      }
    });
  }

  protected close(): void {
    if (!this.busy()) this.closed.emit(this.touched);
  }

  private markChanged(): void {
    this.touched = true;
    this.changed.emit();
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.result.set(null);
    try {
      await action();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  private describe(h: CopyHolder): string {
    if (h.kind === 'Writes') return `WI-${h.number} ${h.featureName} (${h.status})`;
    if (h.kind === 'Review') return `the review of WI-${h.number} ${h.featureName}`;
    return `WI-${h.number} ${h.title} (reads it)`;
  }
}
