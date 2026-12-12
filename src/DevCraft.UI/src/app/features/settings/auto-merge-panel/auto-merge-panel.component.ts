import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { ApiService, errorMessage } from '../../../core/api.service';
import { EventsService } from '../../../core/events.service';
import { AutoMergeSwitchComponent } from '../../../shared/auto-merge-switch.component';

/** The service event kind of a master switch change (AutoMergeEndpoints). */
export const SETTINGS_EVENT_KIND = 'settings';

/** The automatic merge master switch (WI-145 R2): its own panel, because the settings form never saves it. */
@Component({
  selector: 'dc-auto-merge-panel',
  imports: [AutoMergeSwitchComponent],
  template: `
    <section class="panel pad" data-panel="auto-merge">
      <header class="panel-head">
        <h2 class="label">Automatic merge</h2>
      </header>
      <p class="muted small">
        The master switch. When it is on, DevCraft merges a finished Feature by itself if its Project's own switch is on too, every reviewer
        approved the commit, and its checks passed. Off by default. It applies at once.
      </p>
      @if (loadError()) {
        <p class="error-text small" role="alert" data-load-error>{{ loadError() }}</p>
      }
      @if (enabled() !== null) {
        <dc-auto-merge-switch name="autoMergeEnabled" label="Merge finished Features automatically" [enabled]="enabled()!" [save]="save" (changed)="enabled.set($event)" />
      }
    </section>
  `,
})
export class AutoMergePanelComponent {
  private readonly api = inject(ApiService);
  protected readonly enabled = signal<boolean | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly save = (enabled: boolean) => this.api.setAutoMerge(enabled);

  constructor() {
    void this.load();
    inject(EventsService)
      .messages.pipe(
        filter((e) => e.kind === SETTINGS_EVENT_KIND),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.load());
  }

  async load(): Promise<void> {
    try {
      this.enabled.set((await this.api.settings()).automation.autoMergeEnabled === true);
      this.loadError.set(null);
    } catch (e) {
      this.loadError.set(errorMessage(e));
    }
  }
}
