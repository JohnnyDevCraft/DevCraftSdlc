import { Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { ImageUploadModalComponent } from '../../shared/image-upload-modal.component';

/** Appends uploaded image markdown to an entry, separated by a blank line. */
export function appendMarkdown(text: string, markdown: string): string {
  const trimmed = text.replace(/\s+$/, '');
  return trimmed ? `${trimmed}\n\n${markdown}` : markdown;
}

@Component({
  selector: 'dc-log-entry-form',
  imports: [FormsModule, ImageUploadModalComponent],
  template: `
    <form class="log-form" (submit)="$event.preventDefault(); post()">
      <label class="field wide">
        <span class="label">New log entry</span>
        <textarea name="entry" rows="5" class="mono" placeholder="Markdown. Comments reach the agent on its next run." [(ngModel)]="text"></textarea>
      </label>
      @if (error()) {
        <p class="error-text" role="alert">{{ error() }}</p>
      }
      <div class="actions">
        <button type="button" class="btn ghost" (click)="showUpload.set(true)">Add Image</button>
        <span class="spacer"></span>
        <button type="submit" class="btn primary" [disabled]="!text().trim() || busy()">Post entry</button>
      </div>
    </form>
    @if (showUpload()) {
      <dc-image-upload-modal [featureId]="featureId()" (uploaded)="imageUploaded($event)" (cancelled)="showUpload.set(false)" />
    }
  `,
})
export class LogEntryFormComponent {
  private readonly api = inject(ApiService);

  readonly featureId = input.required<string>();
  readonly posted = output<void>();

  readonly text = signal('');
  protected readonly showUpload = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  imageUploaded(markdown: string): void {
    this.text.update((t) => appendMarkdown(t, markdown));
    this.showUpload.set(false);
  }

  async post(): Promise<void> {
    const comment = this.text().trim();
    if (!comment) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.addLog(this.featureId(), comment);
      this.text.set('');
      this.posted.emit();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
