import { Component, inject, input, output, signal } from '@angular/core';
import { ApiService, errorMessage } from '../core/api.service';

/** Uploads one image for a Feature and emits the markdown the service returns. */
@Component({
  selector: 'dc-image-upload-modal',
  template: `
    <div class="modal-backdrop" (click)="cancelled.emit()">
      <div class="modal panel" role="dialog" aria-modal="true" aria-labelledby="upload-title" (click)="$event.stopPropagation()">
        <h2 id="upload-title" class="label">Add Image</h2>
        <p class="muted">PNG, JPEG, GIF or WebP, up to 10 MB. The image is inserted into the entry as markdown.</p>
        <input
          type="file"
          accept=".png,.jpg,.jpeg,.gif,.webp,image/png,image/jpeg,image/gif,image/webp"
          (change)="choose($event)"
          [disabled]="busy()"
        />
        @if (error()) {
          <p class="error-text" role="alert">{{ error() }}</p>
        }
        <div class="actions">
          <button type="button" class="btn ghost" (click)="cancelled.emit()" [disabled]="busy()">Cancel</button>
          <button type="button" class="btn primary" (click)="uploadChosen()" [disabled]="!file() || busy()">
            {{ busy() ? 'Uploading…' : 'Upload' }}
          </button>
        </div>
      </div>
    </div>
  `,
})
export class ImageUploadModalComponent {
  private readonly api = inject(ApiService);

  readonly featureId = input.required<string>();
  readonly uploaded = output<string>();
  readonly cancelled = output<void>();

  protected readonly file = signal<File | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected choose(event: Event): void {
    const files = (event.target as HTMLInputElement).files;
    this.file.set(files && files.length ? files[0] : null);
    this.error.set(null);
  }

  protected uploadChosen(): void {
    const file = this.file();
    if (file) {
      void this.upload(file);
    }
  }

  async upload(file: File): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await this.api.uploadImage(this.featureId(), file);
      this.uploaded.emit(result.markdown);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
