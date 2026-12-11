import { Component, DestroyRef, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { debounceTime, filter } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { RepoDetailRow, RepoGroupDetails } from '../../core/models';
import { RepoDetailDialogComponent } from './repo-detail-dialog.component';

/**
 * One Repo Group's working copies with their live Git branch next to the branch DevCraft assigned, availability as the
 * allocator sees it, and who holds each copy (WI-6 Req 27). Selecting a copy opens its dialog with Reset and Retry.
 */
@Component({
  selector: 'dc-repo-group-detail',
  imports: [RouterLink, RepoDetailDialogComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label"><a routerLink="/repo-groups">Repo Groups</a> / Details</p>
        <h1>
          {{ details()?.name ?? 'Repo Group' }}
          @if (details()?.forPrs) {
            <span class="badge">PR only</span>
          }
        </h1>
        @if (details(); as d) {
          <p class="mono small break">{{ d.path }}</p>
          @if (d.locked) {
            <!-- A manual hold, separate from each copy's availability below (WI-143 R4.4). -->
            <p class="small" data-lock>
              <span class="badge warn">{{ d.lockLabel ?? 'Locked' }}</span>
              No new work is assigned to this group until it is unlocked.
              @if (d.lockNote) {
                <span class="muted">Note: {{ d.lockNote }}</span>
              }
            </p>
          }
        }
      </div>
      <span class="spacer"></span>
      <button type="button" class="btn ghost" (click)="rescan()" [disabled]="scanning()">{{ scanning() ? 'Scanning…' : 'Rescan Repos' }}</button>
      <a class="btn ghost" routerLink="/repo-groups">Back</a>
    </header>

    @if (error(); as e) {
      <section class="panel pad" role="alert" data-load-error>
        <p class="error-text">Could not load this Repo Group: {{ e }}</p>
        <button type="button" class="btn small" (click)="load()">Retry</button>
      </section>
    } @else if (details(); as d) {
      @if (!d.repos.length) {
        <section class="panel pad" data-empty>
          <p class="muted">No repos in this group; Rescan Repos to find the folders in {{ d.path }}.</p>
          <button type="button" class="btn small" (click)="rescan()" [disabled]="scanning()">Rescan Repos</button>
        </section>
      } @else {
        <section class="panel">
          <div class="table-wrap">
            <table class="table">
              <thead>
                <tr>
                  <th>Copy</th>
                  <th>Live branch</th>
                  <th>Assigned branch</th>
                  <th>Base</th>
                  <th title="Measured against the upstream as of the last fetch">Ahead / behind (as of last fetch)</th>
                  <th>State</th>
                  <th>Held by</th>
                </tr>
              </thead>
              <tbody>
                @for (r of d.repos; track r.repoId) {
                  <tr [attr.data-repo-row]="r.folderName">
                    <td>
                      <button type="button" class="btn ghost small" data-open-repo (click)="selected.set(r)">{{ r.folderName }}</button>
                      <div class="small muted">{{ r.projectName }}</div>
                    </td>
                    <td class="mono small" data-live-branch>{{ r.detached ? 'detached HEAD' : (r.branch ?? '—') }}</td>
                    <td class="mono small" data-assigned-branch>{{ assigned(r) }}</td>
                    <td class="mono small">{{ r.baseBranch ?? '—' }}</td>
                    <td class="small">{{ r.upstream ? r.ahead + ' / ' + r.behind : 'no upstream' }}</td>
                    <td>
                      <div class="badges">
                        <span class="badge" data-availability [class.green]="r.availability === 'Available'"
                          [class.warn]="r.availability === 'Blocked'" [class.reserved]="r.availability === 'Reserved'">
                          {{ availabilityLabel(r) }}
                        </span>
                        @if (r.dirty) {
                          <span class="badge warn">Dirty</span>
                        }
                        @if (r.missing) {
                          <span class="badge warn">Missing</span>
                        }
                        @if (r.detached) {
                          <span class="badge warn">Detached</span>
                        }
                        @if (r.cleanupStatus === 'Failed') {
                          <span class="badge warn">Cleanup failed</span>
                        }
                        @if (r.cleanupStatus === 'Pending') {
                          <span class="badge">Cleanup pending</span>
                        }
                      </div>
                      @if (r.cleanupStatus === 'Failed' && r.cleanupError) {
                        <p class="small warn-text">{{ r.cleanupError }}</p>
                      } @else if (r.blockedReason) {
                        <p class="small muted">{{ r.blockedReason }}</p>
                      }
                      @if (r.error) {
                        <p class="small error-text" data-row-error>{{ r.error }}</p>
                      }
                    </td>
                    <td class="small">
                      @for (h of r.holders; track $index) {
                        <div data-holder>
                          <a [routerLink]="['/work-items', h.workItemId]">WI-{{ h.number }}</a>{{ ' ' }}
                          @if (h.featureId) {
                            <a [routerLink]="['/features', h.featureId]">{{ h.featureName }}</a>{{ ' ' }}
                          } @else {
                            {{ h.title }}{{ ' ' }}
                          }
                          <span class="muted">({{ h.kind === 'ReadOnly' ? 'reference only' : h.kind === 'Review' ? 'review' : h.status }})</span>
                        </div>
                      } @empty {
                        <span class="muted">—</span>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </section>
      }
    } @else {
      <p class="muted">Loading…</p>
    }

    @if (selected(); as s) {
      <dc-repo-detail-dialog [row]="s" (changed)="load()" (closed)="dialogClosed($event)" />
    }
  `,
})
export class RepoGroupDetailComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);
  private readonly events = inject(EventsService);

  /** The route parameter, bound by the router. */
  readonly id = input.required<string>();

  protected readonly details = signal<RepoGroupDetails | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly scanning = signal(false);
  protected readonly selected = signal<RepoDetailRow | null>(null);

  constructor() {
    queueMicrotask(() => void this.load());
    this.events.messages
      .pipe(
        filter((m) => m.kind === 'repo' || m.kind === 'feature'),
        debounceTime(250),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.load());
  }

  async load(): Promise<void> {
    try {
      const details = await this.api.repoGroupDetails(this.id());
      this.details.set(details);
      this.error.set(null);
      // Keep an open dialog on the fresh row, so it shows the state after a Reset, Retry or tick.
      const open = this.selected();
      if (open) this.selected.set(details.repos.find((r) => r.repoId === open.repoId) ?? open);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected assigned(r: RepoDetailRow): string {
    const branches = r.holders.filter((h) => h.kind === 'Writes' && h.branch).map((h) => h.branch as string);
    return branches.length ? [...new Set(branches)].join(', ') : '—';
  }

  protected availabilityLabel(r: RepoDetailRow): string {
    return r.availability === 'Reserved' ? 'Reserved (reference only)' : r.availability;
  }

  protected async rescan(): Promise<void> {
    this.scanning.set(true);
    try {
      await this.api.rescanRepoGroup(this.id());
      await this.load();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.scanning.set(false);
    }
  }

  protected dialogClosed(changed: boolean): void {
    this.selected.set(null);
    if (changed) void this.load();
  }
}
