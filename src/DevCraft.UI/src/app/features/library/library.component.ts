import { Component, computed, signal, viewChild } from '@angular/core';
import { LIBRARY_KINDS, LibraryKind } from '../../core/models';
import { ColumnDef, CrudPageComponent } from '../../shared/crud-page.component';
import { FieldDef } from '../../shared/field-form.component';
import { LibraryImportModalComponent } from './library-import-modal.component';

const TITLES: Record<LibraryKind, [string, string]> = {
  skills: ['Skills', 'skill'],
  standards: ['Standards', 'standard'],
  architectures: ['Architectures', 'architecture'],
  governance: ['Governance', 'governance item'],
  templates: ['Templates', 'template'],
};

@Component({
  selector: 'dc-library',
  imports: [CrudPageComponent, LibraryImportModalComponent],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Shared knowledge</p>
        <h1>Library</h1>
      </div>
      <button type="button" class="btn ghost" (click)="importOpen.set(true)">Import from GitHub</button>
    </header>
    <nav class="tabs panel" role="tablist" aria-label="Library">
      @for (k of kinds; track k) {
        <button type="button" role="tab" class="tab" [class.active]="kind() === k" [attr.aria-selected]="kind() === k" (click)="kind.set(k)">
          {{ titles[k][0] }}
        </button>
      }
    </nav>
    <dc-crud-page
      [title]="titles[kind()][0]"
      [singular]="titles[kind()][1]"
      [endpoint]="endpoint()"
      [fields]="fields"
      [columns]="columns"
      [defaults]="{ name: '', content: '' }"
    />
    @if (importOpen()) {
      <dc-library-import-modal (closed)="importOpen.set(false)" (imported)="page()?.load()" />
    }
  `,
})
export class LibraryComponent {
  protected readonly kinds = LIBRARY_KINDS;
  protected readonly titles = TITLES;
  protected readonly kind = signal<LibraryKind>('skills');
  protected readonly endpoint = computed(() => `/api/library/${this.kind()}`);
  protected readonly importOpen = signal(false);
  protected readonly page = viewChild(CrudPageComponent);

  protected readonly fields: FieldDef[] = [
    { key: 'name', label: 'Name', type: 'text', required: true, wide: true },
    { key: 'content', label: 'Content', type: 'markdown', rows: 16 },
  ];

  protected readonly columns: ColumnDef[] = [
    { key: 'name', label: 'Name' },
    { key: 'content', label: 'Content', format: (r) => preview(String(r['content'] ?? '')) },
  ];
}

function preview(text: string): string {
  const line = text.replace(/[#*_`>]/g, '').replace(/\s+/g, ' ').trim();
  return line.length > 100 ? `${line.slice(0, 100)}…` : line;
}
