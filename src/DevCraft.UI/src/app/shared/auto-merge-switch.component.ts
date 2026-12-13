import { Component, input, output, signal } from '@angular/core';
import { errorMessage } from '../core/api.service';

/**
 * One automatic merge switch (WI-145 R1, R2). It saves as soon as it is changed, through its own call, and goes back to
 * the stored value with the reason when that call fails. Used for the master switch and for a Project's switch.
 */
@Component({
  selector: 'dc-auto-merge-switch',
  template: `
    <label class="field check wide">
      <input type="checkbox" [name]="name()" [checked]="enabled()" [disabled]="busy()" (change)="toggle($event)" />
      <span>{{ label() }}</span>
    </label>
    @if (error()) {
      <p class="error-text small" role="alert" data-switch-error>{{ error() }}</p>
    }
  `,
})
export class AutoMergeSwitchComponent {
  readonly name = input.required<string>();
  readonly label = input.required<string>();
  readonly enabled = input.required<boolean>();
  readonly save = input.required<(enabled: boolean) => Promise<unknown>>();
  readonly changed = output<boolean>();

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async toggle(event: Event): Promise<void> {
    const box = event.target as HTMLInputElement;
    const enabled = box.checked;
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.save()(enabled);
      this.changed.emit(enabled);
    } catch (e) {
      box.checked = this.enabled();
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
