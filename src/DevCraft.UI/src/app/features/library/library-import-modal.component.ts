import { Component, computed, inject, output, signal } from '@angular/core';
import { ApiService, errorMessage } from '../../core/api.service';
import { LibraryRepoImportReport } from '../../core/models';

const URL_PATTERN = /^(https:\/\/github\.com\/|(ssh:\/\/)?git@github\.com[:/])[^/\s]+\/[^/\s]+?(\.git)?\/?$/;

/** Imports library items from a GitHub repository and shows what happened to each kind and item (R3, TASK-027). */
@Component({
  selector: 'dc-library-import-modal',
  template: `
    <div class="modal-backdrop" (click)="closed.emit()">
      <form class="modal panel" novalidate role="dialog" aria-modal="true" aria-labelledby="library-import-title" (click)="$event.stopPropagation()" (submit)="$event.preventDefault(); submit()">
        <h2 id="library-import-title" class="label">Import from GitHub</h2>
        <p class="muted small">
          DevCraft clones the repository with your git credentials, reads its <span class="mono">catalog.json</span> (or its library
          folders) and imports the Markdown. Nothing in the repository is run. Items you edited in DevCraft are not overwritten.
        </p>
        <label class="field wide">
          <span class="label">Repository URL *</span>
          <input name="url" type="url" required placeholder="https://github.com/owner/repo.git" [value]="url()" (input)="url.set(inputValue($event))" [disabled]="busy()" />
        </label>

        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }

        @if (report(); as r) {
          <p class="small">
            From <span class="mono break">{{ r.source }}</span>{{ r.fromCatalog ? '' : ' (folder scan)' }}:
            <span class="accent">{{ r.added }} added</span>, {{ r.updated }} updated, {{ r.unchanged }} unchanged,
            {{ r.locallyModified }} locally modified, {{ r.failed }} failed.
          </p>
          <div class="table-wrap">
            <table class="table">
              <thead>
                <tr>
                  <th>Kind</th>
                  <th class="right">Added</th>
                  <th class="right">Updated</th>
                  <th class="right">Unchanged</th>
                  <th class="right">Locally modified</th>
                  <th class="right">Failed</th>
                </tr>
              </thead>
              <tbody>
                @for (k of r.kinds; track k.kind) {
                  <tr [attr.data-import-kind]="k.kind">
                    <td>{{ k.kind }}</td>
                    <td class="right">{{ k.added }}</td>
                    <td class="right">{{ k.updated }}</td>
                    <td class="right">{{ k.unchanged }}</td>
                    <td class="right">{{ k.locallyModified }}</td>
                    <td class="right">{{ k.failed }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (notable().length) {
            <ul class="plain small">
              @for (i of notable(); track $index) {
                <li [class.error-text]="i.outcome === 'Failed'" [class.warn-text]="i.outcome === 'LocallyModified'">
                  {{ i.kind }} · {{ i.name }}: {{ i.reason }}
                </li>
              }
            </ul>
          }
        }

        <div class="actions">
          <button type="button" class="btn ghost" (click)="closed.emit()" [disabled]="busy()">{{ report() ? 'Close' : 'Cancel' }}</button>
          <button type="submit" class="btn primary" [disabled]="busy()">{{ busy() ? 'Importing…' : 'Import' }}</button>
        </div>
      </form>
    </div>
  `,
})
export class LibraryImportModalComponent {
  private readonly api = inject(ApiService);
  readonly closed = output<void>();
  readonly imported = output<LibraryRepoImportReport>();

  protected readonly url = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly report = signal<LibraryRepoImportReport | null>(null);
  protected readonly notable = computed(() => (this.report()?.items ?? []).filter((i) => i.outcome === 'Failed' || i.outcome === 'LocallyModified'));

  protected async submit(): Promise<void> {
    const url = this.url().trim();
    if (!URL_PATTERN.test(url)) {
      this.error.set('Enter a GitHub repository URL such as https://github.com/owner/repo.git.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      const report = await this.api.importLibraryRepo(url);
      this.report.set(report);
      this.imported.emit(report);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected inputValue(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }
}
