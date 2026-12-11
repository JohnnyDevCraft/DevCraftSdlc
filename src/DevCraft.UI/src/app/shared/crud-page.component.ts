import { Component, TemplateRef, effect, inject, input, output, signal, untracked } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { ApiService, errorMessage } from '../core/api.service';
import { DialogService } from '../core/dialog.service';
import { FieldDef, FieldFormComponent } from './field-form.component';

export interface ColumnDef {
  key: string;
  label: string;
  /** turns the value into display text */
  format?: (row: Record<string, unknown>) => string;
  date?: boolean;
  /** a short badge shown after the value, or null for none */
  badge?: (row: Record<string, unknown>) => string | null;
}

type Row = Record<string, unknown> & { id: string };

/** What a row-actions template receives: the row, and the page's Edit and Delete flows. */
export interface RowActionsContext {
  $implicit: Row;
  edit: (row: Row) => void;
  remove: (row: Row) => Promise<void>;
}

/** A list with create / edit / delete for one of the service's generic CRUD routes. */
@Component({
  selector: 'dc-crud-page',
  imports: [FieldFormComponent, DatePipe, NgTemplateOutlet],
  template: `
    <section class="panel crud">
      <header class="panel-head">
        <h2 class="label">{{ title() }}</h2>
        <span class="count">{{ rows().length }}</span>
        <span class="spacer"></span>
        @if (!readOnly()) {
          <button type="button" class="btn primary small" (click)="startNew()">New</button>
        }
        <button type="button" class="btn ghost small" (click)="load()">Refresh</button>
      </header>

      @if (editing(); as model) {
        <form class="editor" (submit)="$event.preventDefault(); save()">
          <h3 class="label accent">{{ model['id'] ? 'Edit' : 'New' }} {{ singular() }}</h3>
          <dc-field-form [fields]="fields()" [model]="model" />
          <div class="actions">
            <button type="button" class="btn ghost" (click)="editing.set(null)">Cancel</button>
            <button type="submit" class="btn primary" [disabled]="busy()">Save</button>
          </div>
        </form>
      }

      @if (loadError()) {
        <p class="error-text" role="alert">{{ loadError() }}</p>
      }

      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              @for (c of columns(); track c.key) {
                <th>{{ c.label }}</th>
              }
              @if (!readOnly() || rowActions()) {
                <th class="right">Actions</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (row of rows(); track row.id) {
              <tr [class.selected]="editing()?.['id'] === row.id">
                @for (c of columns(); track c.key) {
                  <td>
                    @if (c.format) {
                      {{ c.format(row) }}
                    } @else if (c.date) {
                      {{ $any(row[c.key]) | date: 'medium' }}
                    } @else {
                      {{ row[c.key] }}
                    }
                    @if (c.badge?.(row); as badge) {
                      <span class="badge warn" [attr.data-missing]="badge === 'missing' ? '' : null">{{ badge }}</span>
                    }
                  </td>
                }
                @if (!readOnly() || rowActions()) {
                  <td class="right nowrap">
                    @if (rowActions(); as actions) {
                      <ng-container *ngTemplateOutlet="actions; context: { $implicit: row, edit: editRow, remove: removeRow }" />
                    }
                    @if (!readOnly() && !replaceRowButtons()) {
                      <button type="button" class="btn ghost small" (click)="edit(row)">Edit</button>
                      <button type="button" class="btn danger-ghost small" (click)="remove(row)">Delete</button>
                    }
                  </td>
                }
              </tr>
            } @empty {
              <tr>
                <td class="muted" [attr.colspan]="columns().length + 1">Nothing here yet.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    </section>
  `,
})
export class CrudPageComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);

  readonly title = input.required<string>();
  readonly singular = input<string>('item');
  readonly endpoint = input.required<string>();
  readonly fields = input.required<FieldDef[]>();
  readonly columns = input.required<ColumnDef[]>();
  /** the model for New; a function is called each time, for values such as "now" */
  readonly defaults = input<Record<string, unknown> | (() => Record<string, unknown>)>({});
  readonly readOnly = input(false);
  readonly changed = output<void>();
  /**
   * extra buttons for each row, before Edit and Delete; the row is the template's implicit context, and edit and remove
   * open the page's own Edit and Delete flows
   */
  readonly rowActions = input<TemplateRef<RowActionsContext> | null>(null);
  /** the rowActions template replaces the Edit and Delete buttons, for a row menu that holds them (WI-143 D3) */
  readonly replaceRowButtons = input(false);
  /** the service's response to a create */
  readonly created = output<unknown>();

  protected readonly rows = signal<Row[]>([]);
  protected readonly editing = signal<Record<string, unknown> | null>(null);
  protected readonly busy = signal(false);
  protected readonly loadError = signal<string | null>(null);

  constructor() {
    effect(() => {
      this.endpoint();
      untracked(() => {
        this.editing.set(null);
        void this.load();
      });
    });
  }

  async load(): Promise<void> {
    try {
      this.rows.set(await this.api.list<Row>(this.endpoint()));
      this.loadError.set(null);
    } catch (e) {
      this.loadError.set(errorMessage(e));
    }
  }

  protected startNew(): void {
    const defaults = this.defaults();
    this.editing.set(structuredClone(typeof defaults === 'function' ? defaults() : defaults));
  }

  protected readonly editRow = (row: Row): void => this.edit(row);
  protected readonly removeRow = (row: Row): Promise<void> => this.remove(row);

  protected edit(row: Row): void {
    this.editing.set(structuredClone(row));
  }

  protected async save(): Promise<void> {
    const model = this.editing();
    if (!model) return;
    const missing = this.fields().find((f) => f.required && !String(model[f.key] ?? '').trim());
    if (missing) {
      this.dialogs.error(`${missing.label} is required.`);
      return;
    }
    this.busy.set(true);
    try {
      const id = model['id'] as string | undefined;
      if (id) {
        await this.api.update(this.endpoint(), id, model);
      } else {
        this.created.emit(await this.api.create(this.endpoint(), model));
      }
      this.editing.set(null);
      await this.load();
      this.changed.emit();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(row: Row): Promise<void> {
    const label = String(row['name'] ?? row['folderName'] ?? row['firstName'] ?? `this ${this.singular()}`);
    if (!(await this.dialogs.confirm(`Delete ${label}?`, { title: 'Delete', confirmLabel: 'Delete', danger: true }))) {
      return;
    }
    try {
      await this.api.remove(this.endpoint(), row.id);
      if (this.editing()?.['id'] === row.id) this.editing.set(null);
      await this.load();
      this.changed.emit();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    }
  }
}
