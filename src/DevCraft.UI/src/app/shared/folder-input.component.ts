import { Component, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';

/**
 * A typeable folder path with a "Browse…" button that opens the native folder chooser (desktop app only; the
 * button is hidden in a plain browser). Works with ngModel like a plain input.
 */
@Component({
  selector: 'dc-folder-input',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => FolderInputComponent), multi: true }],
  host: { class: 'folder-input' },
  template: `
    <input
      type="text"
      [attr.name]="name() || null"
      [placeholder]="placeholder()"
      [required]="required()"
      [disabled]="disabled()"
      [value]="value()"
      (input)="typed($event)"
      (blur)="touched()"
    />
    @if (canBrowse) {
      <button type="button" class="btn ghost small" (click)="browse()" [disabled]="disabled() || choosing()">Browse…</button>
    }
  `,
})
export class FolderInputComponent implements ControlValueAccessor {
  readonly name = input('');
  readonly placeholder = input('');
  readonly required = input(false);

  protected readonly canBrowse = typeof window !== 'undefined' && typeof window.devcraft?.chooseFolder === 'function';
  protected readonly value = signal('');
  protected readonly disabled = signal(false);
  protected readonly choosing = signal(false);

  private onChange: (value: string) => void = () => undefined;
  private onTouched: () => void = () => undefined;

  writeValue(value: unknown): void {
    this.value.set(value == null ? '' : String(value));
  }

  registerOnChange(fn: (value: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    this.disabled.set(disabled);
  }

  protected typed(event: Event): void {
    this.set((event.target as HTMLInputElement).value);
  }

  protected touched(): void {
    this.onTouched();
  }

  protected async browse(): Promise<void> {
    const bridge = window.devcraft;
    if (!bridge?.chooseFolder) return;
    this.choosing.set(true);
    try {
      const chosen = await bridge.chooseFolder(this.value().trim() || undefined);
      if (chosen) {
        this.set(chosen);
        this.onTouched();
      }
    } finally {
      this.choosing.set(false);
    }
  }

  private set(value: string): void {
    this.value.set(value);
    this.onChange(value);
  }
}
