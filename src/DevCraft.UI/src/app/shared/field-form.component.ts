import { Component, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FolderInputComponent } from './folder-input.component';
import { MarkdownComponent } from './markdown';

export interface FieldOption {
  value: string | number | boolean | null;
  label: string;
}

export interface FieldDef {
  key: string;
  label: string;
  /** 'folder' is a filesystem folder path: a text input plus a native folder chooser in the desktop app. */
  type: 'text' | 'textarea' | 'markdown' | 'number' | 'checkbox' | 'select' | 'date' | 'datetime' | 'url' | 'folder';
  options?: FieldOption[];
  required?: boolean;
  placeholder?: string;
  rows?: number;
  /** full width in the form grid */
  wide?: boolean;
}

/**
 * Renders inputs for a plain object model. The model is mutated in place (ngModel), so callers keep a reference
 * to it and send it on save.
 */
@Component({
  selector: 'dc-field-form',
  imports: [FormsModule, MarkdownComponent, FolderInputComponent],
  template: `
    <div class="form-grid">
      @for (f of fields(); track f.key) {
        <label class="field" [class.wide]="f.wide || f.type === 'markdown' || f.type === 'textarea'" [class.check]="f.type === 'checkbox'">
          @if (f.type !== 'checkbox') {
            <span class="label">{{ f.label }}@if (f.required) {<span aria-hidden="true"> *</span>}</span>
          }
          @switch (f.type) {
            @case ('textarea') {
              <textarea [name]="f.key" [rows]="f.rows ?? 4" [placeholder]="f.placeholder ?? ''" [(ngModel)]="model()[f.key]"></textarea>
            }
            @case ('markdown') {
              <div class="md-field">
                <div class="md-toolbar">
                  <button type="button" class="tab" [class.active]="!preview()[f.key]" (click)="setPreview(f.key, false)">Write</button>
                  <button type="button" class="tab" [class.active]="preview()[f.key]" (click)="setPreview(f.key, true)">Preview</button>
                </div>
                @if (preview()[f.key]) {
                  <div class="md-preview"><dc-markdown [text]="$any(model()[f.key])" /></div>
                } @else {
                  <textarea class="mono" [name]="f.key" [rows]="f.rows ?? 8" [placeholder]="f.placeholder ?? 'Markdown'" [(ngModel)]="model()[f.key]"></textarea>
                }
              </div>
            }
            @case ('number') {
              <input type="number" [name]="f.key" [(ngModel)]="model()[f.key]" />
            }
            @case ('checkbox') {
              <input type="checkbox" [name]="f.key" [(ngModel)]="model()[f.key]" />
              <span class="label">{{ f.label }}</span>
            }
            @case ('select') {
              <select [name]="f.key" [(ngModel)]="model()[f.key]">
                @for (o of f.options ?? []; track o.value) {
                  <option [ngValue]="o.value">{{ o.label }}</option>
                }
              </select>
            }
            @case ('folder') {
              <dc-folder-input [name]="f.key" [placeholder]="f.placeholder ?? ''" [required]="!!f.required" [(ngModel)]="model()[f.key]" />
            }
            @case ('date') {
              <input type="date" [name]="f.key" [ngModel]="dateValue(f.key)" (ngModelChange)="setDate(f.key, $event)" />
            }
            @case ('datetime') {
              <input type="datetime-local" [name]="f.key" [ngModel]="dateTimeValue(f.key)" (ngModelChange)="setDateTime(f.key, $event)" />
            }
            @default {
              <input [type]="f.type === 'url' ? 'url' : 'text'" [name]="f.key" [placeholder]="f.placeholder ?? ''" [required]="!!f.required" [(ngModel)]="model()[f.key]" />
            }
          }
        </label>
      }
    </div>
  `,
})
export class FieldFormComponent {
  readonly fields = input.required<FieldDef[]>();
  readonly model = input.required<Record<string, unknown>>();

  protected readonly preview = signal<Record<string, boolean>>({});

  protected setPreview(key: string, on: boolean): void {
    this.preview.update((p) => ({ ...p, [key]: on }));
  }

  protected dateValue(key: string): string {
    const v = this.model()[key];
    return typeof v === 'string' && v.length >= 10 ? v.slice(0, 10) : '';
  }

  protected setDate(key: string, value: string): void {
    this.model()[key] = value ? value : null;
  }

  /** The model holds an ISO UTC string; the input shows and edits local time. */
  protected dateTimeValue(key: string): string {
    const v = this.model()[key];
    if (typeof v !== 'string' || !v) return '';
    const date = new Date(v);
    return Number.isNaN(date.getTime()) ? '' : toLocalInput(date);
  }

  protected setDateTime(key: string, value: string): void {
    const date = value ? new Date(value) : null;
    this.model()[key] = date && !Number.isNaN(date.getTime()) ? date.toISOString() : null;
  }
}

/** A date as the value of a datetime-local input, in local time to the minute. */
export function toLocalInput(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

/** Options for an enum-like list of strings. */
export function enumOptions(values: readonly string[]): FieldOption[] {
  return values.map((v) => ({ value: v, label: v }));
}
