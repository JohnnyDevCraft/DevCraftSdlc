import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { ConnectionService } from '../../core/connection.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import {
  AgentSystem,
  AppConfig,
  LibraryImportResult,
  ServiceResult,
  ServiceState,
  ServiceVerb,
  TrelloWatcher,
  TrelloWatcherStatus,
  newTrelloWatcher,
} from '../../core/models';
import { activeLevels, activeModels, activeSystems } from '../../shared/agent-choice';

@Component({
  selector: 'dc-settings',
  imports: [FormsModule, DatePipe],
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

      <section class="panel pad">
        <h2 class="label">Library</h2>
        <p class="muted small">
          Copy skills, standards, architectures and templates from your DevCraft 1.x profile into the library. Items that already
          exist are skipped.
        </p>
        <div class="actions left">
          <button type="button" class="btn ghost small" (click)="importLibrary()" [disabled]="importing()">Import library from DevCraft 1.x</button>
        </div>
        @if (importError()) {
          <p class="error-text" role="alert">{{ importError() }}</p>
        }
        @if (importResult(); as r) {
          <p class="small">
            From <span class="mono break">{{ r.profileFolder }}</span>: <span class="accent">{{ r.added }} added</span>, {{ r.skipped }} skipped.
          </p>
          <div class="table-wrap">
            <table class="table">
              <thead>
                <tr><th>Kind</th><th class="right">Added</th><th class="right">Skipped</th></tr>
              </thead>
              <tbody>
                @for (k of r.kinds; track k.kind) {
                  <tr [attr.data-import-kind]="k.kind">
                    <td>{{ k.kind }}</td>
                    <td class="right">{{ k.added }}</td>
                    <td class="right">{{ k.skipped }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (r.errors.length) {
            <h3 class="label warn-text">Errors</h3>
            <ul class="plain error-text small">
              @for (e of r.errors; track $index) {
                <li>{{ e }}</li>
              }
            </ul>
          }
        }
      </section>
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
          <legend class="label accent">WorkItem Init agent</legend>
          <p class="muted small field wide help">Runs WorkItem Init and tracker imports. Only active agent systems, models and thinking levels are listed.</p>
          <label class="field">
            <span class="label">Agent system</span>
            <select name="biSystem" (change)="changeBiSystem(selectValue($event))">
              @if (!biSystem()) {
                <option value="" selected>(choose)</option>
              } @else if (!biSystemEntry()) {
                <option [value]="biSystem()" selected>{{ biSystem() }} (not active)</option>
              }
              @for (s of biSystems(); track s.id) {
                <option [value]="s.name" [selected]="s.name === biSystem()">{{ s.name }}</option>
              }
            </select>
          </label>
          <label class="field">
            <span class="label">Model</span>
            <select name="biModel" (change)="biModel.set(selectValue($event))">
              @if (!biModel()) {
                <option value="" selected>(choose)</option>
              } @else if (!biModelKnown()) {
                <option [value]="biModel()" selected>{{ biModel() }} (not active)</option>
              }
              @for (m of biModels(); track m.id) {
                <option [value]="m.value" [selected]="m.value === biModel()">{{ m.name }}</option>
              }
            </select>
          </label>
          <label class="field">
            <span class="label">Thinking level</span>
            <select name="biLevel" (change)="biLevel.set(selectValue($event))">
              <option value="" [selected]="!biLevel()">(default)</option>
              @if (biLevel() && !biLevelKnown()) {
                <option [value]="biLevel()" selected>{{ biLevel() }} (not active)</option>
              }
              @for (t of biLevels(); track t.id) {
                <option [value]="t.value" [selected]="t.value === biLevel()">{{ t.name }}</option>
              }
            </select>
          </label>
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

        <fieldset>
          <legend class="label accent">Trello watchers</legend>
          <p class="muted small help">
            A watcher polls a Trello list, imports each new card as a Work Item and moves the card to the target list.
            <strong>Board</strong> is a board URL, short link or id. <strong>Source list</strong> and <strong>target list</strong> are list names
            as shown on the board. <strong>Key</strong> and <strong>token</strong> are the <em>names</em> of environment variables in your shell
            that hold them, never the secrets themselves.
          </p>
          @for (w of watchers(); track $index; let i = $index) {
            <div class="watcher form-grid" [attr.data-watcher]="i">
              <label class="field"><span class="label">Name *</span><input [name]="'twName' + i" [(ngModel)]="w.name" required /></label>
              <label class="field wide"><span class="label">Board *</span><input [name]="'twBoard' + i" [(ngModel)]="w.board" placeholder="https://trello.com/b/AbCd1234/my-board, AbCd1234 or a board id" /></label>
              <label class="field"><span class="label">Source list *</span><input [name]="'twSource' + i" [(ngModel)]="w.sourceList" placeholder="e.g. To DevCraft" /></label>
              <label class="field"><span class="label">Target list *</span><input [name]="'twTarget' + i" [(ngModel)]="w.targetList" placeholder="e.g. In DevCraft" /></label>
              <label class="field"><span class="label">Interval (seconds)</span><input type="number" min="10" [name]="'twInterval' + i" [(ngModel)]="w.intervalSeconds" /></label>
              <label class="field"><span class="label">API key variable</span><input class="mono" [name]="'twKey' + i" [(ngModel)]="w.apiKeyVariable" placeholder="TRELLO_KEY" /></label>
              <label class="field"><span class="label">Token variable</span><input class="mono" [name]="'twToken' + i" [(ngModel)]="w.tokenVariable" placeholder="TRELLO_TOKEN" /></label>
              <label class="field check"><input type="checkbox" [name]="'twEnabled' + i" [(ngModel)]="w.enabled" /><span class="label">Enabled</span></label>
              <label class="field check"><input type="checkbox" [name]="'twAuto' + i" [(ngModel)]="w.autoReady" /><span class="label">Auto Ready</span></label>
              @if (w.autoReady) {
                <p class="warn-text small field wide" role="note">
                  Auto Ready marks imported Work Items Ready, so cards start Full-automation agents without your approval.
                </p>
              }
              <div class="actions left field wide">
                <button type="button" class="btn danger-ghost small" (click)="removeWatcher(i)">Remove watcher</button>
              </div>
            </div>
          } @empty {
            <p class="muted small">No Trello watchers.</p>
          }
          <div class="actions left">
            <button type="button" class="btn ghost small" (click)="addWatcher()">Add watcher</button>
          </div>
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

    <section class="panel">
      <header class="panel-head">
        <h2 class="label">Trello watcher status</h2>
        <span class="spacer"></span>
        <button type="button" class="btn ghost small" (click)="pollWatchers()" [disabled]="polling()">{{ polling() ? 'Polling…' : 'Poll now' }}</button>
      </header>
      @if (watcherError()) {
        <p class="error-text pad" role="alert">{{ watcherError() }}</p>
      }
      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th>Name</th>
              <th>Enabled</th>
              <th>Last run</th>
              <th class="right">Last imported</th>
              <th class="right">Total imported</th>
              <th>Last error</th>
            </tr>
          </thead>
          <tbody>
            @for (st of watcherStatus(); track st.name) {
              <tr>
                <td>{{ st.name }}</td>
                <td>{{ st.enabled ? 'Yes' : 'No' }}</td>
                <td class="nowrap muted small">{{ st.lastRun ? (st.lastRun | date: 'medium') : 'Never' }}</td>
                <td class="right">{{ st.lastImported }}</td>
                <td class="right">{{ st.totalImported }}</td>
                <td class="error-text small">{{ st.lastError }}</td>
              </tr>
            } @empty {
              <tr><td colspan="6" class="muted">No Trello watchers are running. Saved watchers start after a service restart.</td></tr>
            }
          </tbody>
        </table>
      </div>
    </section>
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

  // Library import from DevCraft 1.x
  protected readonly importing = signal(false);
  protected readonly importResult = signal<LibraryImportResult | null>(null);
  protected readonly importError = signal<string | null>(null);

  // WorkItem Init agent (builtInAgents holds the system name, model value and thinking level value)
  private readonly systems = signal<AgentSystem[]>([]);
  protected readonly biSystem = signal('');
  protected readonly biModel = signal('');
  protected readonly biLevel = signal('');
  protected readonly biSystems = computed(() => activeSystems(this.systems()));
  protected readonly biSystemEntry = computed(() => this.biSystems().find((s) => s.name === this.biSystem()) ?? null);
  protected readonly biModels = computed(() => activeModels(this.biSystemEntry()));
  protected readonly biLevels = computed(() => activeLevels(this.biSystemEntry()));
  protected readonly biModelKnown = computed(() => this.biModels().some((m) => m.value === this.biModel()));
  protected readonly biLevelKnown = computed(() => this.biLevels().some((t) => t.value === this.biLevel()));

  // Trello watchers
  protected readonly watchers = signal<TrelloWatcher[]>([]);
  protected readonly watcherStatus = signal<TrelloWatcherStatus[]>([]);
  protected readonly watcherError = signal<string | null>(null);
  protected readonly polling = signal(false);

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
      const [config, health, systems] = await Promise.all([
        this.api.settings(),
        this.api.health().catch(() => null),
        this.api.agentSystems().catch(() => [] as AgentSystem[]),
      ]);
      this.systems.set(systems);
      this.biSystem.set(config.builtInAgents?.system ?? '');
      this.biModel.set(config.builtInAgents?.model ?? '');
      this.biLevel.set(config.builtInAgents?.thinkingLevel ?? '');
      this.watchers.set((config.trelloWatchers ?? []).map((w) => ({ ...newTrelloWatcher(), ...w })));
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
    void this.loadWatcherStatus();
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
    config.builtInAgents = { ...config.builtInAgents, system: this.biSystem(), model: this.biModel(), thinkingLevel: this.biLevel() };
    const watchers = this.watchers().map((w) => ({
      ...w,
      name: w.name.trim(),
      board: w.board.trim(),
      sourceList: w.sourceList.trim(),
      targetList: w.targetList.trim(),
      apiKeyVariable: w.apiKeyVariable.trim(),
      tokenVariable: w.tokenVariable.trim(),
      intervalSeconds: Number(w.intervalSeconds) || 60,
    }));
    if (watchers.some((w) => !w.name || !w.board || !w.sourceList || !w.targetList)) {
      this.dialogs.error('Each Trello watcher needs a name, board, source list and target list.');
      return;
    }
    if (watchers.some((w) => !w.apiKeyVariable || !w.tokenVariable)) {
      this.dialogs.error('Each Trello watcher needs the names of the environment variables that hold the key and token.');
      return;
    }
    config.trelloWatchers = watchers;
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

  protected selectValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  /** Models and thinking levels belong to a system, so switching system resets them. */
  protected changeBiSystem(name: string): void {
    this.biSystem.set(name);
    this.biModel.set(this.biModels()[0]?.value ?? '');
    this.biLevel.set('');
  }

  protected addWatcher(): void {
    this.watchers.update((list) => [...list, newTrelloWatcher()]);
  }

  protected removeWatcher(index: number): void {
    this.watchers.update((list) => list.filter((_, i) => i !== index));
  }

  protected async loadWatcherStatus(): Promise<void> {
    try {
      this.watcherStatus.set(await this.api.trelloWatchers());
      this.watcherError.set(null);
    } catch (e) {
      this.watcherError.set(errorMessage(e));
    }
  }

  protected async pollWatchers(): Promise<void> {
    this.polling.set(true);
    try {
      this.watcherStatus.set(await this.api.pollTrelloWatchers());
      this.watcherError.set(null);
    } catch (e) {
      this.watcherError.set(errorMessage(e));
    } finally {
      this.polling.set(false);
    }
  }

  protected async importLibrary(): Promise<void> {
    const ok = await this.dialogs.confirm(
      'Copy skills, standards, architectures and templates from your DevCraft 1.x profile into the library? Items that already exist are skipped.',
      { title: 'Import library from DevCraft 1.x', confirmLabel: 'Import' },
    );
    if (!ok) return;
    this.importing.set(true);
    this.importError.set(null);
    try {
      this.importResult.set(await this.api.importLibraryV1());
    } catch (e) {
      this.importResult.set(null);
      this.importError.set(errorMessage(e));
    } finally {
      this.importing.set(false);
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
