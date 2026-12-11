import { Component, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DialogService } from '../core/dialog.service';

/** Shows the DialogService's current dialog and its notices. */
@Component({
  selector: 'dc-dialog-host',
  imports: [FormsModule],
  template: `
    @if (dialogs.current(); as d) {
      <div class="modal-backdrop" (click)="cancel()">
        <form class="modal panel" role="dialog" aria-modal="true" aria-labelledby="dialog-title" (click)="$event.stopPropagation()" (ngSubmit)="ok()">
          <h2 id="dialog-title" class="label">{{ d.title }}</h2>
          <p class="dialog-message">{{ d.message }}</p>
          @if (d.kind === 'prompt') {
            <textarea name="value" rows="4" [placeholder]="d.placeholder" [(ngModel)]="value" autofocus></textarea>
            @if (d.required) {
              <p class="muted small">Required.</p>
            }
          }
          @if (d.kind === 'choose') {
            <div class="choices" role="radiogroup" [attr.aria-label]="d.title">
              @for (o of d.options ?? []; track o.value) {
                <label class="choice">
                  <input type="radio" name="choice" [value]="o.value" [checked]="o.value === value()" (change)="value.set(o.value)" />
                  <span>{{ o.label }}</span>
                  @if (o.detail) {
                    <span class="muted small mono">{{ o.detail }}</span>
                  }
                </label>
              }
            </div>
          }
          <div class="actions">
            @if (d.kind !== 'alert') {
              <button type="button" class="btn ghost" (click)="cancel()">Cancel</button>
            }
            <button type="submit" class="btn" [class.primary]="!d.danger" [class.danger]="d.danger" [disabled]="d.kind === 'prompt' && d.required && !value().trim()">
              {{ d.confirmLabel }}
            </button>
          </div>
        </form>
      </div>
    }
    <div class="notices" aria-live="polite">
      @for (n of dialogs.notices(); track n.id) {
        <div class="notice panel" [class.error]="n.kind === 'error'">
          <span>{{ n.text }}</span>
          <button type="button" class="btn ghost small" (click)="dialogs.dismiss(n.id)" aria-label="Dismiss">×</button>
        </div>
      }
    </div>
  `,
})
export class DialogHostComponent {
  protected readonly dialogs = inject(DialogService);
  protected readonly value = signal('');

  constructor() {
    effect(() => {
      const d = this.dialogs.current();
      this.value.set(d?.initial ?? '');
    });
  }

  protected ok(): void {
    const d = this.dialogs.current();
    if (!d) return;
    if (d.kind === 'prompt' || d.kind === 'choose') {
      if (d.required && !this.value().trim()) return;
      this.dialogs.close(this.value());
    } else {
      this.dialogs.close(true);
    }
  }

  protected cancel(): void {
    const d = this.dialogs.current();
    if (!d) return;
    this.dialogs.close(d.kind === 'prompt' || d.kind === 'choose' ? null : false);
  }
}
