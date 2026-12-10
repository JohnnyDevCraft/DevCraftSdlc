import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { ApiService, errorMessage } from '../../../core/api.service';
import { EventsService } from '../../../core/events.service';
import { AnnounceStatus } from '../../../core/models';

/** The service event kind for toggles and availability changes (AnnounceServices.EventKind). */
export const ANNOUNCE_EVENT_KIND = 'announce';

export const TEST_QUEUED = 'Test Announcement queued. It plays through the service on this computer.';

/** What each availability state means, verbatim with the CLI's AnnounceScreen. Verified never claims it was heard. */
export const AVAILABILITY_TEXT: Record<string, string> = {
  Unavailable: 'Unavailable: DevCraft cannot speak on this computer.',
  Detected: 'Detected: speech was found, but no playback has finished yet.',
  Verified: 'Verified: the last playback finished without error.',
};

/**
 * DevCraft Announce (WI-140 R9.3): the on/off toggle, Test Announcement and read-only status, nothing else (no voice,
 * rate, volume, pitch or language). The toggle saves only `announce.enabled` onto freshly read settings, so it never
 * overwrites other changes. Refreshes on `announce` service events.
 */
@Component({
  selector: 'dc-announce-panel',
  template: `
    <section class="panel pad" data-panel="announce">
      <header class="panel-head">
        <h2 class="label">DevCraft Announce</h2>
      </header>
      <p class="muted small">
        Speaks status changes aloud through this computer's own speech, at the system voice and volume. Off by default.
      </p>
      @if (loadError()) {
        <p class="error-text small" role="alert" data-load-error>{{ loadError() }}</p>
      }
      @if (status(); as s) {
        <label class="field check wide">
          <input type="checkbox" name="announceEnabled" [checked]="s.enabled" [disabled]="busy()" (change)="toggle($event)" />
          <span>Speak status changes</span>
        </label>
        <dl class="kv small" data-announce-status>
          <dt>Speech</dt>
          <dd data-backend>{{ s.backend }}</dd>
          <dt>Availability</dt>
          <dd [attr.data-availability]="s.availability">{{ availabilityText(s.availability) }}</dd>
          @if (s.reason) {
            <dt>Reason</dt>
            <dd data-reason>{{ s.reason }}</dd>
          }
          @if (s.guidance) {
            <dt>What to do</dt>
            <dd data-guidance>{{ s.guidance }}</dd>
          }
          @if (s.lastError) {
            <dt>Last error</dt>
            <dd class="warn-text" data-last-error>{{ s.lastError }}</dd>
          }
        </dl>
        <div class="actions left">
          <button type="button" class="btn ghost small" (click)="test()" [disabled]="testing() || s.availability === 'Unavailable'">
            {{ testing() ? 'Queuing…' : 'Test Announcement' }}
          </button>
        </div>
      }
      @if (notice()) {
        <p class="accent small" role="status" data-notice>{{ notice() }}</p>
      }
      @if (actionError()) {
        <p class="error-text small" role="alert" data-action-error>{{ actionError() }}</p>
      }
    </section>
  `,
})
export class AnnouncePanelComponent {
  private readonly api = inject(ApiService);
  private readonly events = inject(EventsService);
  protected readonly status = signal<AnnounceStatus | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly testing = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);

  constructor() {
    void this.load();
    this.events.messages
      .pipe(
        filter((e) => e.kind === ANNOUNCE_EVENT_KIND),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.load());
  }

  protected availabilityText(availability: string): string {
    return AVAILABILITY_TEXT[availability] ?? availability;
  }

  async load(): Promise<void> {
    try {
      this.status.set(await this.api.announceStatus());
      this.loadError.set(null);
    } catch (e) {
      this.loadError.set(errorMessage(e));
    }
  }

  /** Read-modify-write: fresh settings, only announce.enabled changed (TASK-081). */
  protected async toggle(event: Event): Promise<void> {
    const enabled = (event.target as HTMLInputElement).checked;
    this.busy.set(true);
    this.actionError.set(null);
    this.notice.set(null);
    try {
      const config = await this.api.settings();
      config.announce = { ...(config.announce ?? { enabled: false }), enabled };
      await this.api.saveSettings(config);
      await this.load();
    } catch (e) {
      this.actionError.set(errorMessage(e));
      await this.load();
    } finally {
      this.busy.set(false);
    }
  }

  protected async test(): Promise<void> {
    this.testing.set(true);
    this.actionError.set(null);
    this.notice.set(null);
    try {
      this.status.set(await this.api.testAnnouncement());
      this.notice.set(TEST_QUEUED);
    } catch (e) {
      this.actionError.set(errorMessage(e));
      await this.load();
    } finally {
      this.testing.set(false);
    }
  }
}
