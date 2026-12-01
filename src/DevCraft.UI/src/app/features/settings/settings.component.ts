import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { ConnectionService } from '../../core/connection.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { AppConfig, ServiceResult, ServiceState, ServiceVerb } from '../../core/models';

@Component({
  selector: 'dc-settings',
  imports: [FormsModule],
  template: `
    <header class="page-head">
      <div>
        <p class="label">Configuration</p>
        <h1>Settings</h1>
      </div>
    </header>

    <div class="settings-grid">
      <section class="panel pad">
        <h2 class="label">Service</h2>
        @if (desktop) {
          <p>
            State:
            <strong [class.accent]="state() === 'Running'" [class.warn-text]="state() !== 'Running'">{{ stateLabel() }}</strong>
          </p>
          <div class="actions left">
            <button type="button" class="btn primary small" (click)="control('install')" [disabled]="busy() || state() !== 'NotInstalled'">Install</button>
            <button type="button" class="btn ghost small" (click)="control('start')" [disabled]="busy() || state() !== 'Stopped'">Start</button>
            <button type="button" class="btn ghost small" (click)="control('stop')" [disabled]="busy() || state() !== 'Running'">Stop</button>
            <button type="button" class="btn danger-ghost small" (click)="control('uninstall')" [disabled]="busy() || state() === 'NotInstalled'">Uninstall</button>
            <button type="button" class="btn ghost small" (click)="refreshState()" [disabled]="busy()">Refresh</button>
          </div>
          @if (serviceError()) {
            <p class="error-text" role="alert">{{ serviceError() }}</p>
          }
        } @else {
          <p class="muted">Service control is available in the desktop app. In the browser, start the service with <code>devcraft service start</code>.</p>
        }
        <p class="muted small">
          Connected to <span class="mono">{{ connection.current()?.baseUrl ?? '…' }}</span>
          @if (health()) {
            · service {{ health() }}
          }
        </p>
      </section>

      @if (!desktop) {
        <section class="panel pad">
          <h2 class="label">API token (browser only)</h2>
          <p class="muted small">Paste the contents of <span class="mono">&lt;data folder&gt;/api-token</span>. It is kept in this browser's local storage.</p>
          <form class="inline-form" (submit)="$event.preventDefault(); saveToken()">
            <input type="password" name="token" autocomplete="off" [(ngModel)]="token" placeholder="API token" />
            <button type="submit" class="btn primary small">Save token</button>
          </form>
        </section>
      }
    </div>

    @if (config(); as c) {
      <form class="panel pad" (submit)="$event.preventDefault(); save()">
        <header class="panel-head flush">
          <h2 class="label">AppConfig.json</h2>
          <span class="spacer"></span>
          <span class="muted small">Restart the service to apply changes.</span>
        </header>

        <fieldset class="form-grid">
          <legend class="label accent">General</legend>
          <label class="field wide"><span class="label">Data folder</span><input name="dataFolder" [(ngModel)]="c.dataFolder" placeholder="(default: ~/.DevCraft/data)" /></label>
          <label class="field"><span class="label">API port</span><input type="number" name="port" [(ngModel)]="c.api.port" /></label>
          <label class="field"><span class="label">Feature types (comma separated)</span><input name="featureTypes" [(ngModel)]="featureTypes" /></label>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Database</legend>
          <label class="field">
            <span class="label">Provider</span>
            <select name="provider" [(ngModel)]="c.database.provider">
              <option value="Sqlite">Sqlite</option>
              <option value="SqlServer">SqlServer</option>
              <option value="MySql">MySql</option>
            </select>
          </label>
          <label class="field wide"><span class="label">Connection string</span><input name="connectionString" [(ngModel)]="c.database.connectionString" placeholder="(empty: devcraft.db in the data folder)" /></label>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Automation</legend>
          <label class="field"><span class="label">Max concurrent agents</span><input type="number" min="1" name="maxConcurrentAgents" [(ngModel)]="c.automation.maxConcurrentAgents" /></label>
          <label class="field"><span class="label">Agent timeout (minutes)</span><input type="number" min="1" name="agentTimeoutMinutes" [(ngModel)]="c.automation.agentTimeoutMinutes" /></label>
          <label class="field"><span class="label">Loop interval (seconds)</span><input type="number" min="5" name="loopIntervalSeconds" [(ngModel)]="c.automation.loopIntervalSeconds" /></label>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Built-in agents (Work Init and import)</legend>
          <label class="field"><span class="label">System</span><input name="biSystem" [(ngModel)]="c.builtInAgents.system" /></label>
          <label class="field"><span class="label">Model</span><input name="biModel" [(ngModel)]="c.builtInAgents.model" /></label>
          <label class="field"><span class="label">Thinking level</span><input name="biLevel" [(ngModel)]="c.builtInAgents.thinkingLevel" /></label>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Git</legend>
          <label class="field wide"><span class="label">Branch template</span><input name="branchTemplate" class="mono" [(ngModel)]="c.git.branchTemplate" placeholder="{user}/{type}/{ticket}-{description}" /></label>
          <label class="field"><span class="label">Base branch</span><input name="baseBranch" [(ngModel)]="c.git.baseBranch" placeholder="(repository default)" /></label>
          <label class="field wide"><span class="label">Branch variables (one key=value per line)</span><textarea name="branchVariables" rows="3" class="mono" [(ngModel)]="branchVariables"></textarea></label>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Shell &amp; situation</legend>
          <label class="field"><span class="label">Shell executable</span><input name="shell" [(ngModel)]="c.shell.executable" placeholder="(default: $SHELL)" /></label>
          <label class="field"><span class="label">Situation scale</span><input name="scale" [(ngModel)]="c.situation.scale" /></label>
          <label class="field check"><input type="checkbox" name="situationEnabled" [(ngModel)]="c.situation.enabled" /><span class="label">Situational awareness enabled</span></label>
        </fieldset>

        <div class="actions">
          @if (saved()) {
            <span class="accent">Saved. Restart the service to apply.</span>
          }
          <span class="spacer"></span>
          <button type="button" class="btn ghost" (click)="load()">Reload</button>
          <button type="submit" class="btn primary" [disabled]="busy()">Save settings</button>
        </div>
      </form>
    } @else if (loadError()) {
      <p class="error-text panel pad" role="alert">{{ loadError() }}</p>
    }
  `,
})
export class SettingsComponent {
  private readonly api = inject(ApiService);
  private readonly dialogs = inject(DialogService);
  private readonly events = inject(EventsService);
  protected readonly connection = inject(ConnectionService);

  protected readonly desktop = this.connection.isDesktop;
  protected readonly config = signal<AppConfig | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly saved = signal(false);
  protected readonly state = signal<ServiceState | null>(null);
  protected readonly serviceError = signal<string | null>(null);
  protected readonly health = signal<string | null>(null);
  protected readonly token = signal(this.connection.storedToken());
  protected readonly featureTypes = signal('');
  protected readonly branchVariables = signal('');

  constructor() {
    void this.load();
    if (this.desktop) void this.refreshState();
  }

  protected stateLabel(): string {
    switch (this.state()) {
      case 'NotInstalled':
        return 'Not installed';
      case 'Stopped':
        return 'Stopped';
      case 'Running':
        return 'Running';
      default:
        return 'Unknown';
    }
  }

  async load(): Promise<void> {
    this.saved.set(false);
    try {
      const [config, health] = await Promise.all([this.api.settings(), this.api.health().catch(() => null)]);
      this.health.set(health ? `${health.status}${health.version ? ` v${health.version}` : ''}` : null);
      this.config.set(config);
      this.featureTypes.set((config.featureTypes ?? []).join(', '));
      this.branchVariables.set(
        Object.entries(config.git?.branchVariables ?? {})
          .map(([k, v]) => `${k}=${v}`)
          .join('\n'),
      );
      this.loadError.set(null);
    } catch (e) {
      this.loadError.set(errorMessage(e));
    }
  }

  protected async save(): Promise<void> {
    const config = this.config();
    if (!config) return;
    config.featureTypes = this.featureTypes()
      .split(',')
      .map((s) => s.trim())
      .filter(Boolean);
    const variables: Record<string, string> = {};
    for (const line of this.branchVariables().split('\n')) {
      const at = line.indexOf('=');
      if (at > 0) variables[line.slice(0, at).trim()] = line.slice(at + 1).trim();
    }
    config.git.branchVariables = variables;
    this.busy.set(true);
    try {
      await this.api.saveSettings(config);
      this.saved.set(true);
      this.dialogs.info('Settings saved. Restart the service to apply.');
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async refreshState(): Promise<void> {
    const result = await this.connection.serviceControl('status');
    this.apply(result);
  }

  protected async control(verb: ServiceVerb): Promise<void> {
    if (verb === 'uninstall' && !(await this.dialogs.confirm('Uninstall the DevCraft service?', { danger: true, confirmLabel: 'Uninstall' }))) {
      return;
    }
    this.busy.set(true);
    this.serviceError.set(null);
    try {
      const result = await this.connection.serviceControl(verb);
      this.apply(result);
      if (result.ok !== false) {
        await this.refreshState();
        if (verb === 'start' || verb === 'install') {
          this.events.restart();
          setTimeout(() => void this.load(), 1500);
        }
      }
    } catch (e) {
      this.serviceError.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected saveToken(): void {
    this.connection.saveToken(this.token());
    this.events.restart();
    this.dialogs.info('Token saved.');
    void this.load();
  }

  private apply(result: ServiceResult): void {
    if (result.state) this.state.set(result.state);
    if (result.ok === false || result.error) this.serviceError.set(result.error ?? 'The command failed.');
  }
}
