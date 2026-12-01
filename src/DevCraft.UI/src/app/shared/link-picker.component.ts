import { Component, input, model } from '@angular/core';

/** A checkbox list for choosing linked library items by id. */
@Component({
  selector: 'dc-link-picker',
  template: `
    <fieldset class="picker">
      <legend class="label">{{ label() }}</legend>
      @for (item of items(); track item.id) {
        <label class="check">
          <input type="checkbox" [checked]="selected().includes(item.id)" (change)="toggle(item.id)" />
          <span>{{ item.name }}</span>
        </label>
      } @empty {
        <p class="muted small">None in the library yet.</p>
      }
    </fieldset>
  `,
})
export class LinkPickerComponent {
  readonly label = input.required<string>();
  readonly items = input.required<{ id: string; name: string }[]>();
  readonly selected = model<string[]>([]);

  protected toggle(id: string): void {
    const current = this.selected();
    this.selected.set(current.includes(id) ? current.filter((x) => x !== id) : [...current, id]);
  }
}
