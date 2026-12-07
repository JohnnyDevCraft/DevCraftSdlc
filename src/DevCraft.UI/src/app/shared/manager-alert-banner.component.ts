import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { ApiService } from '../core/api.service';
import { EventsService } from '../core/events.service';

/** The Manager events that can change what this banner shows. */
const MANAGER_EVENT_KINDS = new Set(['manager', 'manager-custom-origin', 'manager-directives-enabled']);

/** Same sentence as the CLI header (CliManagerAlert.DirectivesOn). */
export const DIRECTIVES_ON_ALERT =
  'Remote directives are on: DevCraft Manager can move, run, return and comment on Features on this machine. If you did not turn this on, turn it off in Settings > DevCraft Manager.';

/** Same sentence as the CLI header (CliManagerAlert.CustomOrigin). */
export function customOriginAlert(origin: string): string {
  return `Manager sync goes to ${origin}, not the default DevCraft Manager. If you did not set this, change it in Settings > DevCraft Manager.`;
}

/**
 * A persistent banner on every page while sync goes to a custom Manager origin or remote directives are on (PR #8 review 2:
 * code review item 3, security finding 1). Every agent run holds the local API token and can make either change, so the
 * operator must not have to open the Manager panel to notice. A service without the Manager API shows nothing.
 */
@Component({
  selector: 'dc-manager-alert',
  imports: [RouterLink],
  template: `
    @if (alerts().length > 0) {
      <div class="manager-alert" role="alert">
        <div class="message">
          @for (alert of alerts(); track alert) {
            <p><strong>Warning:</strong> {{ alert }}</p>
          }
        </div>
        <a routerLink="/settings">Settings</a>
      </div>
    }
  `,
  styles: `
    .manager-alert {
      display: flex;
      align-items: center;
      gap: 16px;
      flex-wrap: wrap;
      margin: 0 0 20px;
      padding: 12px 18px;
      background: #3a1414;
      border: 1px solid #ff8f8f;
      clip-path: polygon(0 0, calc(100% - 14px) 0, 100% 14px, 100% 100%, 14px 100%, 0 calc(100% - 14px));
      color: var(--text, #e2eef1);
    }
    .message { flex: 1 1 320px; }
    p { margin: 0; }
    p + p { margin-top: 6px; }
    a { color: #ff8f8f; }
  `,
})
export class ManagerAlertBannerComponent {
  private readonly api = inject(ApiService);

  protected readonly alerts = signal<string[]>([]);

  constructor() {
    void this.refresh();
    inject(EventsService)
      .messages.pipe(
        filter((e) => MANAGER_EVENT_KINDS.has(e.kind)),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.refresh());
  }

  /** Numbers each refresh, so a response that started before a newer one is ignored (PR #8 review 3, nit N2). */
  private latest = 0;

  /** Reads the status again. A failed read keeps the last alerts: a transient error must not hide a warning. */
  async refresh(): Promise<void> {
    const request = ++this.latest;
    try {
      const status = await this.api.managerStatus();
      if (request !== this.latest) {
        return;
      }
      const alerts: string[] = [];
      if (status.isCustomOrigin) {
        alerts.push(customOriginAlert(status.effectiveOrigin));
      }
      if (status.directivesEnabled) {
        alerts.push(DIRECTIVES_ON_ALERT);
      }
      this.alerts.set(alerts);
    } catch {
      // Keep what is shown until a read succeeds.
    }
  }
}
