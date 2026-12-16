import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { ApiError, ApiService, errorMessage } from '../../../core/api.service';
import { DialogService } from '../../../core/dialog.service';
import { EventsService } from '../../../core/events.service';
import { ManagerSettings, ManagerSettingsRequest, ManagerStatus } from '../../../core/models';
import { ManagerStatusComponent } from './manager-status.component';
import { ManagerDiagnosticsComponent } from './manager-diagnostics.component';

/** The service event kind the Manager sync publishes (ManagerEndpoints.EventKind). */
export const MANAGER_EVENT_KIND = 'manager';
export const SAFE_FULL_SYNC_CAPABILITY = 'safe-full-sync';
export const NOT_SUPPORTED = 'This service does not support Manager.';

/** The opt-in warning, verbatim with the CLI's ManagerScreen.DirectivesWarning (A18, D11). */
export const DIRECTIVES_WARNING =
  'Remote directives let instructions sent from DevCraft Manager reach the agents on this machine, and a remote Run on a gated step opens a terminal on this machine. Turn this on only if you trust everyone who can send directives from your Manager. Manager\'s own directives setting must also be on.';

/** The reason for a disabled Reconcile, verbatim with the CLI's ManagerScreen.ReconcileUnavailable. */
export const RECONCILE_UNAVAILABLE =
  'Reconcile is unavailable until this Manager publishes the safe-full-sync capability (WI-129).';

export const DISCONNECT_WARNING =
  'Disconnect from DevCraft Manager? The sign-in on this machine is removed and syncing stops. Local work data and settings stay.';

export const URL_CHANGE_WARNING =
  'Changing the Manager URL disconnects the current Manager and nothing is carried over. You will need to Connect again.';

export const ORIGIN_CHANGED_NOTICE =
  'The Manager URL changed and the connection was reset. Connect again to sign in to the new Manager.';

export const SIGN_IN_NOTICE =
  'Finish signing in to DevCraft Manager in your browser. This panel updates when the sign-in completes.';

export const SYNC_REQUESTED = 'Sync requested; it runs in the background.';

const MIN_INTERVAL = 15;
const MAX_INTERVAL = 86400;

type Action = 'save' | 'directives' | 'connect' | 'disconnect' | 'sync' | 'reconcile';

/**
 * DevCraft Manager settings and actions (WI-128, R2, R5 to R7, R9): server, client ID override, interval, installation
 * name and the remote directives opt-in, the R6 status block, and Connect, Disconnect, Sync Now and Reconcile. Each
 * action has its own busy flag. Refreshes the status on `manager` service events.
 */
@Component({
  selector: 'dc-manager-panel',
  imports: [ManagerStatusComponent, ManagerDiagnosticsComponent],
  template: `
    <section class="panel pad" data-panel="manager">
      <header class="panel-head">
        <h2 class="label">DevCraft Manager</h2>
      </header>
      @if (notSupported()) {
        <p class="muted" role="status">{{ notSupportedText }}</p>
      } @else if (loadError()) {
        <p class="error-text" role="alert">{{ loadError() }}</p>
      } @else if (settings(); as s) {
        <p class="muted small">
          Sync Projects, Features and Work Items with DevCraft Manager, and optionally take directives from it. Only this
          service talks to Manager; the sign-in never leaves this machine.
        </p>

        @if (status(); as st) {
          <dc-manager-status [status]="st" />
        }

        <div class="actions left">
          <button type="button" class="btn primary small" (click)="connect()" [disabled]="isBusy('connect')">{{ isBusy('connect') ? 'Connecting…' : 'Connect' }}</button>
          <button type="button" class="btn danger-ghost small" (click)="disconnect()" [disabled]="isBusy('disconnect')">{{ isBusy('disconnect') ? 'Disconnecting…' : 'Disconnect' }}</button>
          <button type="button" class="btn ghost small" (click)="sync()" [disabled]="isBusy('sync')">{{ isBusy('sync') ? 'Syncing…' : 'Sync Now' }}</button>
          <button type="button" class="btn ghost small" (click)="reconcile()" [disabled]="!canReconcile() || isBusy('reconcile')">{{ isBusy('reconcile') ? 'Reconciling…' : 'Reconcile' }}</button>
        </div>
        @if (!canReconcile()) {
          <p class="muted small" data-reconcile-reason>{{ reconcileUnavailable }}</p>
        }
        @if (notice()) {
          <p class="accent small" role="status" data-action-notice>{{ notice() }}</p>
        }

        @if (status()?.status === 'Connected' || (status()?.heldRecordCount ?? 0) > 0) {
          <dc-manager-diagnostics />
        }
        @if (warning()) {
          <p class="warn-text small" role="status" data-action-warning>{{ warning() }}</p>
        }
        @if (actionError()) {
          <p class="error-text small" role="alert" data-action-error>{{ actionError() }}</p>
        }

        <fieldset class="form-grid">
          <legend class="label accent">Server</legend>
          <label class="field check wide">
            <input type="checkbox" name="useDefaultOrigin" [checked]="useDefault()" (change)="useDefault.set(checked($event))" />
            <span>Use the default DevCraft Manager</span>
          </label>
          @if (useDefault()) {
            <p class="field wide mono break muted" data-default-origin>{{ s.defaultOrigin }}</p>
          } @else {
            <label class="field wide">
              <span class="label">Manager URL</span>
              <input name="customOrigin" class="mono" placeholder="https://..." [value]="customOrigin()" (input)="customOrigin.set(text($event))" />
            </label>
          }
          <label class="field">
            <span class="label">Client ID override</span>
            <input name="clientIdOverride" class="mono" placeholder="(the one Manager publishes)" [value]="clientIdOverride()" (input)="clientIdOverride.set(text($event))" />
          </label>
          <label class="field">
            <span class="label">Sync interval (seconds, 15 to 86400)</span>
            <input name="intervalSeconds" type="number" min="15" max="86400" [value]="intervalSeconds()" (input)="intervalSeconds.set(text($event))" />
          </label>
          <label class="field">
            <span class="label">Installation name</span>
            <input name="installationName" [value]="installationName()" (input)="installationName.set(text($event))" />
          </label>
          <div class="field wide actions left">
            <button type="button" class="btn primary small" (click)="save()" [disabled]="isBusy('save')">{{ isBusy('save') ? 'Saving…' : 'Save' }}</button>
          </div>
          @if (saveError()) {
            <p class="field wide error-text small" role="alert" data-save-error>{{ saveError() }}</p>
          }
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Remote directives</legend>
          <label class="field check wide">
            <input
              type="checkbox"
              name="directivesEnabled"
              [checked]="s.directivesEnabled"
              [disabled]="isBusy('directives')"
              (change)="toggleDirectives($event)"
            />
            <span>Accept directives from DevCraft Manager (opt-in)</span>
          </label>
          <p class="field wide warn-text small" data-directives-warning>{{ directivesWarning }}</p>
        </fieldset>
      }
    </section>
  `,
})
export class ManagerPanelComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);
  private readonly events = inject(EventsService);

  protected readonly notSupportedText = NOT_SUPPORTED;
  protected readonly directivesWarning = DIRECTIVES_WARNING;
  protected readonly reconcileUnavailable = RECONCILE_UNAVAILABLE;

  protected readonly settings = signal<ManagerSettings | null>(null);
  protected readonly status = signal<ManagerStatus | null>(null);
  protected readonly notSupported = signal(false);
  protected readonly loadError = signal<string | null>(null);

  // form values, as entered
  protected readonly useDefault = signal(true);
  protected readonly customOrigin = signal('');
  protected readonly clientIdOverride = signal('');
  protected readonly intervalSeconds = signal('');
  protected readonly installationName = signal('');
  protected readonly saveError = signal<string | null>(null);

  private readonly busy = signal<ReadonlySet<Action>>(new Set());
  protected readonly notice = signal<string | null>(null);
  protected readonly warning = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);

  protected readonly canReconcile = computed(() => this.status()?.capabilities.includes(SAFE_FULL_SYNC_CAPABILITY) ?? false);

  constructor() {
    void this.load();
    this.events.messages
      .pipe(
        filter((e) => e.kind === MANAGER_EVENT_KIND),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.loadStatus());
  }

  protected isBusy(action: Action): boolean {
    return this.busy().has(action);
  }

  protected checked(event: Event): boolean {
    return (event.target as HTMLInputElement).checked;
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  /** The first load; only its failure replaces the panel with the error (or the not-supported note). */
  private async load(): Promise<void> {
    try {
      const [settings, status] = await Promise.all([this.api.managerSettings(), this.api.managerStatus()]);
      this.applySettings(settings);
      this.status.set(status);
      this.loadError.set(null);
    } catch (e) {
      this.failLoad(e);
    }
  }

  /**
   * Refreshes the status after an action or a `manager` event. A failure keeps the panel and the last good status and is
   * reported as an action error (review S6); until the first load has succeeded, a refresh retries the whole load.
   */
  private async loadStatus(): Promise<void> {
    if (this.notSupported()) return;
    if (!this.settings()) {
      await this.load();
      return;
    }
    try {
      this.status.set(await this.api.managerStatus());
      this.loadError.set(null);
    } catch (e) {
      // An action's own refusal stays; it explains more than the failed refresh after it.
      if (!this.actionError()) this.actionError.set(errorMessage(e));
    }
  }

  private failLoad(e: unknown): void {
    if (e instanceof ApiError && e.status === 404) {
      this.notSupported.set(true);
    } else {
      this.loadError.set(errorMessage(e));
    }
  }

  private applySettings(s: ManagerSettings): void {
    this.settings.set(s);
    this.useDefault.set(s.useDefaultOrigin);
    this.customOrigin.set(s.customOrigin ?? '');
    this.clientIdOverride.set(s.clientIdOverride ?? '');
    this.intervalSeconds.set(String(s.intervalSeconds));
    this.installationName.set(s.installationName);
  }

  /** Sends only the changed fields; an emptied text field is sent as '' so the service clears it. */
  private changes(current: ManagerSettings): ManagerSettingsRequest | string {
    const interval = Number(this.intervalSeconds().trim());
    if (!Number.isInteger(interval) || interval < MIN_INTERVAL || interval > MAX_INTERVAL) {
      return 'The interval must be between 15 and 86400 seconds.';
    }
    const name = this.installationName().trim();
    if (!name) {
      return 'The installation name is required.';
    }
    const request: ManagerSettingsRequest = {};
    if (this.useDefault() !== current.useDefaultOrigin) request.useDefaultOrigin = this.useDefault();
    const changedText = (value: string, saved: string | null) => (value.trim() === (saved ?? '') ? undefined : value.trim());
    const origin = changedText(this.customOrigin(), current.customOrigin);
    if (origin !== undefined) request.customOrigin = origin;
    const clientId = changedText(this.clientIdOverride(), current.clientIdOverride);
    if (clientId !== undefined) request.clientIdOverride = clientId;
    if (interval !== current.intervalSeconds) request.intervalSeconds = interval;
    if (name !== current.installationName) request.installationName = name;
    return request;
  }

  private originWouldChange(current: ManagerSettings, request: ManagerSettingsRequest): boolean {
    const useDefault = request.useDefaultOrigin ?? current.useDefaultOrigin;
    const next = useDefault ? current.defaultOrigin : (request.customOrigin ?? current.customOrigin ?? '');
    return next !== current.effectiveOrigin;
  }

  protected async save(): Promise<void> {
    const current = this.settings();
    if (!current) return;
    this.saveError.set(null);
    this.notice.set(null);
    const request = this.changes(current);
    if (typeof request === 'string') {
      this.saveError.set(request);
      return;
    }
    if (Object.keys(request).length === 0) {
      this.notice.set('Nothing to save.');
      return;
    }
    if (this.originWouldChange(current, request)) {
      const ok = await this.dialogs.confirm(URL_CHANGE_WARNING, { title: 'Change the Manager URL', confirmLabel: 'Change URL', danger: true });
      if (!ok) return;
    }
    await this.run('save', async () => {
      try {
        const result = await this.api.saveManagerSettings(request);
        this.applySettings(result.settings);
        this.notice.set(result.originChanged ? ORIGIN_CHANGED_NOTICE : 'Manager settings saved.');
        await this.loadStatus();
      } catch (e) {
        this.saveError.set(errorMessage(e));
      }
    });
  }

  protected async toggleDirectives(event: Event): Promise<void> {
    const box = event.target as HTMLInputElement;
    const enable = box.checked;
    const current = this.settings();
    if (!current) return;
    if (enable) {
      const ok = await this.dialogs.confirm(DIRECTIVES_WARNING, { title: 'Turn on remote directives', confirmLabel: 'Turn on', danger: true });
      if (!ok) {
        box.checked = false;
        return;
      }
    }
    await this.run('directives', async () => {
      try {
        const result = await this.api.saveManagerSettings({ directivesEnabled: enable });
        this.settings.set({ ...current, directivesEnabled: result.settings.directivesEnabled });
        box.checked = result.settings.directivesEnabled;
        await this.loadStatus();
      } catch (e) {
        box.checked = current.directivesEnabled;
        this.actionError.set(errorMessage(e));
      }
    });
  }

  protected async connect(): Promise<void> {
    await this.action('connect', async () => {
      const { authorizeUrl } = await this.api.connectManager();
      // No window.opener for the Manager page, so it cannot navigate this tab (security review 2, finding 4).
      window.open(authorizeUrl, '_blank', 'noopener,noreferrer');
      this.notice.set(SIGN_IN_NOTICE);
    });
  }

  protected async disconnect(): Promise<void> {
    const ok = await this.dialogs.confirm(DISCONNECT_WARNING, { title: 'Disconnect from DevCraft Manager', confirmLabel: 'Disconnect', danger: true });
    if (!ok) return;
    await this.action('disconnect', async () => {
      const result = await this.api.disconnectManager();
      this.notice.set('Disconnected from DevCraft Manager.');
      // Manager not being told is a note, not a failure: the local sign-in is gone either way (R14).
      this.warning.set(result.warning);
    });
  }

  protected async sync(): Promise<void> {
    await this.action('sync', async () => {
      await this.api.syncManager();
      this.notice.set(SYNC_REQUESTED);
    });
  }

  protected async reconcile(): Promise<void> {
    if (!this.canReconcile()) return;
    await this.action('reconcile', async () => {
      await this.api.reconcileManager();
      this.notice.set('Reconcile requested.');
    });
  }

  /** Clears the previous outcome, runs the call under its busy flag, shows a refusal and refreshes the status. */
  private async action(name: Action, call: () => Promise<void>): Promise<void> {
    this.notice.set(null);
    this.warning.set(null);
    this.actionError.set(null);
    await this.run(name, async () => {
      try {
        await call();
      } catch (e) {
        this.actionError.set(errorMessage(e));
      }
      await this.loadStatus();
    });
  }

  private async run(name: Action, work: () => Promise<void>): Promise<void> {
    if (this.isBusy(name)) return;
    this.busy.update((s) => new Set(s).add(name));
    try {
      await work();
    } finally {
      this.busy.update((s) => {
        const next = new Set(s);
        next.delete(name);
        return next;
      });
    }
  }
}
