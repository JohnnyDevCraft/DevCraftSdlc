import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { ApiService, errorMessage } from '../../core/api.service';
import { ConnectionService } from '../../core/connection.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import {
  AgentSystem,
  AppConfig,
  LibraryImportResult,
  ServiceResult,
  SituationImportResult,
  ServiceState,
  TerminalsResponse,
  EditorsResponse,
  ServiceVerb,
  TrelloWatcherView,
} from '../../core/models';
import { activeLevels, activeModels, activeSystems } from '../../shared/agent-choice';
import { FolderInputComponent } from '../../shared/folder-input.component';
import { AutoMergePanelComponent } from './auto-merge-panel/auto-merge-panel.component';
import { AnnouncePanelComponent } from './announce-panel/announce-panel.component';
import { ManagerPanelComponent } from './manager-panel/manager-panel.component';
import { ServiceLogModalComponent } from './service-log-modal.component';
import { TrelloWatcherWizardComponent } from './trello-watcher-wizard.component';

@Component({
  selector: 'dc-settings',
  imports: [FormsModule, DatePipe, RouterLink, TrelloWatcherWizardComponent, FolderInputComponent, ServiceLogModalComponent, ManagerPanelComponent, AnnouncePanelComponent, AutoMergePanelComponent],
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
        <div class="actions left">
          <a class="btn ghost small" routerLink="/settings/agent-instructions" data-agent-instructions>Desktop Agent Instructions</a>
          <button type="button" class="btn ghost small" (click)="logOpen.set(true)">Service log</button>
        </div>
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

      <section class="panel pad" data-panel="situation-import">
        <h2 class="label">Situational awareness</h2>
        <p class="muted small">
          Copy people, log entries and summaries from your DevCraft 1.x situation folder. Records that already exist are skipped.
        </p>
        <div class="actions left">
          <button type="button" class="btn ghost small" (click)="importSituation()" [disabled]="situationImporting()">Import situational awareness from DevCraft 1.x</button>
          @if (situationImporting()) {
            <span class="muted small" role="status">Importing…</span>
          }
        </div>
        @if (situationError()) {
          <p class="error-text" role="alert">{{ situationError() }}</p>
        }
        @if (situationResult(); as r) {
          <p class="small">
            From <span class="mono break">{{ r.profileFolder }}</span>:
            <span class="accent">{{ r.peopleAdded + r.logEntriesAdded + r.summariesAdded }} added</span>, {{ r.skipped }} skipped.
          </p>
          <div class="table-wrap">
            <table class="table">
              <thead>
                <tr><th>Kind</th><th class="right">Added</th></tr>
              </thead>
              <tbody>
                <tr data-situation-count="people"><td>People</td><td class="right">{{ r.peopleAdded }}</td></tr>
                <tr data-situation-count="logEntries"><td>Log entries</td><td class="right">{{ r.logEntriesAdded }}</td></tr>
                <tr data-situation-count="summaries"><td>Summaries</td><td class="right">{{ r.summariesAdded }}</td></tr>
              </tbody>
            </table>
          </div>
          <div class="table-wrap">
            <table class="table">
              <thead>
                <tr><th>Rollup</th><th class="right">Count</th></tr>
              </thead>
              <tbody>
                <tr data-situation-count="markedLegacy"><td>Marked Legacy (v1), never summarized again</td><td class="right">{{ r.markedLegacy }}</td></tr>
                <tr data-situation-count="alreadyRolledUp"><td>Already rolled up</td><td class="right">{{ r.alreadyRolledUp }}</td></tr>
                <tr data-situation-count="derivedIds"><td>Derived ids</td><td class="right">{{ r.derivedIds }}</td></tr>
                <tr data-situation-count="orphanSummaries"><td>Summaries no level of the {{ r.scale }} scale rolls up</td><td class="right">{{ r.orphanSummaries }}</td></tr>
                <tr data-situation-count="topLevelSummaries"><td>Top-level (terminal) summaries</td><td class="right">{{ r.topLevelSummaries }}</td></tr>
              </tbody>
            </table>
          </div>
          @if (r.alreadyRolledUpRecords.length) {
            <h3 class="label">Already rolled up</h3>
            <ul class="plain small" data-situation-rolled-up>
              @for (x of r.alreadyRolledUpRecords; track $index) {
                <li>{{ x }}</li>
              }
            </ul>
          }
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

    <dc-auto-merge-panel />

    <dc-announce-panel />

    @if (config(); as c) {
      <form class="panel pad" (submit)="$event.preventDefault(); save()">
        <header class="panel-head flush">
          <h2 class="label">AppConfig.json</h2>
          <span class="spacer"></span>
          <span class="muted small">Restart the service to apply changes.</span>
        </header>

        <fieldset class="form-grid">
          <legend class="label accent">General</legend>
          <label class="field wide"><span class="label">Data folder</span><dc-folder-input name="dataFolder" [(ngModel)]="c.dataFolder" placeholder="(default: ~/.DevCraft/data)" /></label>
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
          <label class="field"><span class="label">Max block resolution attempts</span><input type="number" min="0" step="1" name="maxBlockResolutionAttempts" [(ngModel)]="c.automation.maxBlockResolutionAttempts" /></label>
          <label class="field"><span class="label">Loop interval (seconds)</span><input type="number" min="5" name="loopIntervalSeconds" [(ngModel)]="c.automation.loopIntervalSeconds" /></label>
          <p class="muted small field wide help">{{ automationHelp.timeout }} {{ automationHelp.attempts }}</p>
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
          <div class="field wide actions left">
            <button type="button" class="btn ghost small" (click)="rescanAgents()" [disabled]="scanning()">{{ scanning() ? 'Scanning…' : 'Rescan agents' }}</button>
            @if (scanResult()) {
              <span class="small muted" role="status">{{ scanResult() }}</span>
            }
          </div>
        </fieldset>

        <fieldset class="form-grid" data-section="summary-agent">
          <legend class="label accent">Summary agent</legend>
          <p class="muted small field wide help">Writes Situation summaries. Leave it empty to use the WorkItem Init agent above.</p>
          <label class="field">
            <span class="label">Agent system</span>
            <select name="saSystem" (change)="changeSaSystem(selectValue($event))">
              <option value="" [selected]="!saSystem()">(built-in agent default)</option>
              @if (saSystem() && !saSystemEntry()) {
                <option [value]="saSystem()" selected>{{ saSystem() }} (not active)</option>
              }
              @for (s of biSystems(); track s.id) {
                <option [value]="s.name" [selected]="s.name === saSystem()">{{ s.name }}</option>
              }
            </select>
          </label>
          <label class="field">
            <span class="label">Model</span>
            <select name="saModel" (change)="saModel.set(selectValue($event))" [disabled]="!saSystem()">
              @if (!saModel()) {
                <option value="" selected>(choose)</option>
              } @else if (!saModelKnown()) {
                <option [value]="saModel()" selected>{{ saModel() }} (not active)</option>
              }
              @for (m of saModels(); track m.id) {
                <option [value]="m.value" [selected]="m.value === saModel()">{{ m.name }}</option>
              }
            </select>
          </label>
          <label class="field">
            <span class="label">Thinking level</span>
            <select name="saLevel" (change)="saLevel.set(selectValue($event))" [disabled]="!saSystem()">
              <option value="" [selected]="!saLevel()">(default)</option>
              @if (saLevel() && !saLevelKnown()) {
                <option [value]="saLevel()" selected>{{ saLevel() }} (not active)</option>
              }
              @for (t of saLevels(); track t.id) {
                <option [value]="t.value" [selected]="t.value === saLevel()">{{ t.name }}</option>
              }
            </select>
          </label>
          <div class="field wide actions left">
            <button type="button" class="btn ghost small" (click)="clearSummaryAgent()" [disabled]="!saSystem()">Use built-in agent default</button>
          </div>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Git</legend>
          <label class="field wide"><span class="label">Branch template</span><input name="branchTemplate" class="mono" [(ngModel)]="c.git.branchTemplate" placeholder="{user}/{type}/{ticket}-{description}" /></label>
          <label class="field"><span class="label">Base branch</span><input name="baseBranch" [(ngModel)]="c.git.baseBranch" placeholder="(repository default)" /></label>
          <label class="field wide"><span class="label">Branch variables (one key=value per line)</span><textarea name="branchVariables" rows="3" class="mono" [(ngModel)]="branchVariables"></textarea></label>
        </fieldset>

        <fieldset class="form-grid">
          <legend class="label accent">Shell &amp; situation</legend>
          <label class="field">
            <span class="label">Default terminal</span>
            <select name="terminal" (change)="terminal.set(selectValue($event))">
              <option value="" [selected]="!terminal()">(platform default{{ terminals()?.default ? ': ' + terminalName(terminals()!.default!) : '' }})</option>
              @if (terminal() && !terminalAvailable()) {
                <option [value]="terminal()" selected>{{ terminal() }} (not found)</option>
              }
              @for (t of availableTerminals(); track t.id) {
                <option [value]="t.id" [selected]="t.id === terminal()">{{ t.name }}{{ t.close === 'Limited' ? ' (window may stay open)' : '' }}{{ t.folderSupported === false ? ' (no Open in Terminal)' : '' }}</option>
              }
            </select>
            @if (terminalCloseNote(); as note) {
              <span class="muted small" data-terminal-close>{{ note }}</span>
            }
            @if (terminalFolderNote(); as note) {
              <span class="muted small" data-terminal-folder>{{ note }}</span>
            }
          </label>
          <label class="field">
            <span class="label">Open in VS Code</span>
            <select name="vsCode" (change)="vsCode.set(selectValue($event))" [disabled]="!editorItems().length">
              @for (e of editorItems(); track e.id) {
                <option [value]="e.id" [selected]="e.id === shownEditor()">{{ e.name }}</option>
              }
            </select>
            @if (editorNote(); as note) {
              <span class="muted small" data-editor-message>{{ note }}</span>
            }
          </label>
          <div class="field actions left">
            <button type="button" class="btn ghost small" data-rescan (click)="rescan()">Rescan</button>
          </div>
          <label class="field"><span class="label">Shell executable</span><input name="shell" [(ngModel)]="c.shell.executable" placeholder="(default: $SHELL)" /></label>
          <label class="field">
            <span class="label">Situation scale</span>
            <select name="scale" [(ngModel)]="c.situation.scale">
              <option value="sprint">Sprint</option>
              <option value="weeks">Weeks</option>
            </select>
          </label>
          <label class="field check"><input type="checkbox" name="situationEnabled" [(ngModel)]="c.situation.enabled" /><span class="label">Situational awareness enabled</span></label>
        </fieldset>

        <div class="actions">
          @if (saved()) {
            <span class="accent" data-saved>{{ restartRequired() ? 'Saved. Restart the service to apply.' : 'Saved.' }}</span>
          }
          @if (validationError()) {
            <span class="error-text" role="alert">{{ validationError() }}</span>
          }
          <span class="spacer"></span>
          <button type="button" class="btn ghost" (click)="load()">Reload</button>
          <button type="submit" class="btn primary" [disabled]="busy()">Save settings</button>
        </div>
      </form>
    } @else if (loadError()) {
      <p class="error-text panel pad" role="alert">{{ loadError() }}</p>
    }

    <section class="panel" data-panel="trello-watchers">
      <header class="panel-head">
        <h2 class="label">Trello watchers</h2>
        <span class="spacer"></span>
        <button type="button" class="btn ghost small" (click)="pollWatchers()" [disabled]="polling() || !watchers().length">{{ polling() ? 'Polling…' : 'Poll now' }}</button>
        <button type="button" class="btn primary small" (click)="wizardOpen.set(true)">Add a watcher</button>
      </header>
      <p class="muted small pad">
        A watcher imports each new card on its intake list as a Work Item and moves the card to the imported list. To change a
        watcher, remove it and add it again.
      </p>
      @if (watcherError()) {
        <p class="error-text pad" role="alert">{{ watcherError() }}</p>
      }
      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th>Board</th>
              <th>Intake → imported</th>
              <th class="right">Interval</th>
              <th>Auto Ready</th>
              <th>Last run</th>
              <th class="right">Last / total imported</th>
              <th>Last error</th>
              <th aria-label="Actions"></th>
            </tr>
          </thead>
          <tbody>
            @for (w of watchers(); track w.id) {
              <tr [attr.data-watcher]="w.id">
                <td>{{ w.boardName }}</td>
                <td>{{ w.intakeListName }} → {{ w.importedListName }}</td>
                <td class="right nowrap">{{ w.intervalSeconds }} s</td>
                <td [class.warn-text]="w.autoReady">{{ w.autoReady ? 'Yes' : 'No' }}</td>
                <td class="nowrap muted small">{{ w.lastRun ? (w.lastRun | date: 'medium') : 'Never' }}</td>
                <td class="right">{{ w.lastImported }} / {{ w.totalImported }}</td>
                <td class="error-text small">
                  {{ w.lastError }}
                  @if (w.failedCards) {
                    <span class="warn-text" data-failed-cards>
                      {{ w.failedCards }} {{ w.failedCards === 1 ? 'card needs' : 'cards need' }} a label named after a Project.
                    </span>
                  }
                </td>
                <td class="right">
                  <button type="button" class="btn danger-ghost small" (click)="removeWatcher(w)" [disabled]="removing() === w.id">Remove</button>
                </td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="muted">No Trello watchers. Add one to import cards from a Trello list.</td></tr>
            }
          </tbody>
        </table>
      </div>
    </section>

    <dc-manager-panel />

    @if (logOpen()) {
      <dc-service-log-modal (closed)="logOpen.set(false)" />
    }

    @if (wizardOpen()) {
      <dc-trello-watcher-wizard (closed)="wizardOpen.set(false)" (created)="watcherAdded()" />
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
  protected readonly restartRequired = signal(true);
  protected readonly validationError = signal<string | null>(null);

  /** The automation descriptions (WI-133 R6.1, R5.2, R7.1); one place for this client. */
  protected readonly automationHelp = {
    timeout: 'The agent timeout bounds every managed Feature run, attended or not, and every unattended run.',
    attempts:
      'Max block resolution attempts is how many times the Blocked agent may try a block before DevCraft stops and waits for you (0: never automatically). Run or Unblock allows another attempt.',
  };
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

  // Situational awareness import from DevCraft 1.x
  protected readonly situationImporting = signal(false);
  protected readonly situationResult = signal<SituationImportResult | null>(null);
  protected readonly situationError = signal<string | null>(null);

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

  // Summary agent (situation.summaryAgent; empty means the built-in agents)
  protected readonly saSystem = signal('');
  protected readonly saModel = signal('');
  protected readonly saLevel = signal('');
  protected readonly saSystemEntry = computed(() => this.biSystems().find((s) => s.name === this.saSystem()) ?? null);
  protected readonly saModels = computed(() => activeModels(this.saSystemEntry()));
  protected readonly saLevels = computed(() => activeLevels(this.saSystemEntry()));
  protected readonly saModelKnown = computed(() => this.saModels().some((m) => m.value === this.saModel()));
  protected readonly saLevelKnown = computed(() => this.saLevels().some((t) => t.value === this.saLevel()));

  // Default terminal for interactive sessions (terminal.default; empty means the platform default)
  protected readonly terminals = signal<TerminalsResponse | null>(null);
  protected readonly terminal = signal('');
  protected readonly availableTerminals = computed(() => (this.terminals()?.terminals ?? []).filter((t) => t.available));
  protected readonly terminalAvailable = computed(() => this.availableTerminals().some((t) => t.id === this.terminal()));
  /** Why the chosen (or default) terminal cannot be used for Open in Terminal (WI-143 R1.4). */
  protected readonly terminalFolderNote = computed(() => {
    const list = this.terminals();
    const id = this.terminal() || list?.default;
    return list?.terminals.find((t) => t.id === id)?.message ?? null;
  });

  // Open in VS Code (editor.vsCode.id; empty means the first install found, WI-143 R1.6)
  protected readonly editors = signal<EditorsResponse | null>(null);
  protected readonly vsCode = signal('');
  protected readonly editorItems = computed(() => this.editors()?.items ?? []);
  /** The saved install, or the first one found when none is saved: a single install is the only option (R1.1). */
  protected readonly shownEditor = computed(() => this.vsCode() || this.editorItems()[0]?.id || '');
  protected readonly editorNote = computed(() => {
    const list = this.editors();
    return list?.items.find((e) => e.id === this.shownEditor())?.message ?? list?.message ?? null;
  });

  // Trello watchers (stored by the service, not in AppConfig.json)
  protected readonly watchers = signal<TrelloWatcherView[]>([]);
  protected readonly watcherError = signal<string | null>(null);
  protected readonly polling = signal(false);
  protected readonly removing = signal<string | null>(null);
  protected readonly wizardOpen = signal(false);

  protected readonly logOpen = signal(false);
  protected readonly scanning = signal(false);
  protected readonly scanResult = signal<string | null>(null);

  constructor() {
    void this.load();
    if (this.desktop) void this.refreshState();
    this.events.messages
      .pipe(
        filter((e) => e.kind === 'watcher'),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => void this.loadWatchers());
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
      this.terminal.set(config.terminal?.default ?? '');
      this.vsCode.set(config.editor?.vsCode?.id ?? '');
      this.saSystem.set(config.situation?.summaryAgent?.system ?? '');
      this.saModel.set(config.situation?.summaryAgent?.model ?? '');
      this.saLevel.set(config.situation?.summaryAgent?.thinkingLevel ?? '');
      if (config.situation) config.situation.scale = config.situation.scale === 'sprint' ? 'sprint' : 'weeks';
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
    void this.loadWatchers();
    void this.loadTerminals();
    void this.loadEditors();
  }

  protected async save(): Promise<void> {
    const config = this.config();
    if (!config) return;
    const attempts = config.automation.maxBlockResolutionAttempts;
    if (attempts !== undefined && attempts !== null && (!Number.isInteger(Number(attempts)) || Number(attempts) < 0)) {
      this.validationError.set('Max block resolution attempts must be a whole number of 0 or more.');
      return;
    }
    this.validationError.set(null);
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
    config.terminal = { ...config.terminal, default: this.terminal() };
    config.editor = { vsCode: { id: this.vsCode(), path: config.editor?.vsCode?.path ?? '' } };
    config.situation = {
      ...config.situation,
      summaryAgent: this.saSystem()
        ? { system: this.saSystem(), model: this.saModel(), thinkingLevel: this.saLevel() }
        : { system: '', model: '', thinkingLevel: '' },
    };
    delete config['trelloWatchers'];
    this.busy.set(true);
    try {
      // The Announce toggle saves on its own; keep its current value so this form never undoes it (WI-140 TASK-082).
      const fresh = await this.api.settings();
      config.announce = fresh.announce ?? config.announce;
      const result = await this.api.saveSettings(config);
      this.restartRequired.set(result?.restartRequired !== false);
      this.saved.set(true);
      this.dialogs.info(this.restartRequired() ? 'Settings saved. Restart the service to apply.' : 'Settings saved.');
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

  /** Finds installed agent CLIs again and refreshes their paths, models and thinking levels (R10, TASK-018). */
  protected async rescanAgents(): Promise<void> {
    this.scanning.set(true);
    try {
      const result = await this.api.scanAgentSystems();
      const found = result.found.length ? result.found.join(', ') : 'none';
      const missing = result.missing.length ? ` · Missing: ${result.missing.join(', ')}` : '';
      this.scanResult.set(`Found: ${found}${missing}`);
      this.systems.set(await this.api.agentSystems());
    } catch (e) {
      this.scanResult.set(null);
      this.dialogs.error(errorMessage(e));
    } finally {
      this.scanning.set(false);
    }
  }

  /** One Rescan for both lists (WI-143 R1.7). */
  protected async rescan(): Promise<void> {
    await Promise.all([this.loadTerminals(), this.loadEditors()]);
  }

  protected async loadEditors(): Promise<void> {
    try {
      this.editors.set(await this.api.editors());
    } catch {
      this.editors.set(null);
    }
  }

  protected async loadTerminals(): Promise<void> {
    try {
      this.terminals.set(await this.api.terminals());
    } catch {
      this.terminals.set(null);
    }
  }

  /** What happens to the chosen terminal's window when a run ends (Spec R3.4). */
  protected readonly terminalCloseNote = computed(() => {
    const list = this.terminals();
    const id = this.terminal() || list?.default;
    const close = list?.terminals.find((t) => t.id === id)?.close;
    switch (close) {
      case 'OnExit':
        return 'The window closes by itself when the run ends.';
      case 'ByHandle':
        return 'DevCraft closes the window when the run ends.';
      case 'Limited':
        return 'The window may stay open after the run ends; close it yourself. The agent is still stopped.';
      default:
        return null;
    }
  });

  protected terminalName(id: string): string {
    return this.terminals()?.terminals.find((t) => t.id === id)?.name ?? id;
  }

  protected changeSaSystem(name: string): void {
    this.saSystem.set(name);
    this.saModel.set(name ? (this.saModels()[0]?.value ?? '') : '');
    this.saLevel.set('');
  }

  protected clearSummaryAgent(): void {
    this.changeSaSystem('');
  }

  protected async loadWatchers(): Promise<void> {
    try {
      this.watchers.set(await this.api.trelloWatchers());
      this.watcherError.set(null);
    } catch (e) {
      this.watcherError.set(errorMessage(e));
    }
  }

  protected async pollWatchers(): Promise<void> {
    this.polling.set(true);
    try {
      this.watchers.set(await this.api.pollTrelloWatchers());
      this.watcherError.set(null);
    } catch (e) {
      this.watcherError.set(errorMessage(e));
    } finally {
      this.polling.set(false);
    }
  }

  protected async removeWatcher(watcher: TrelloWatcherView): Promise<void> {
    const ok = await this.dialogs.confirm(
      `Stop watching '${watcher.intakeListName}' on '${watcher.boardName}'? Cards already imported stay as Work Items.`,
      { title: 'Remove Trello watcher', confirmLabel: 'Remove', danger: true },
    );
    if (!ok) return;
    this.removing.set(watcher.id);
    try {
      await this.api.deleteTrelloWatcher(watcher.id);
      await this.loadWatchers();
    } catch (e) {
      this.dialogs.error(errorMessage(e));
    } finally {
      this.removing.set(null);
    }
  }

  protected watcherAdded(): void {
    this.wizardOpen.set(false);
    this.dialogs.info('Trello watcher added.');
    void this.loadWatchers();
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

  protected async importSituation(): Promise<void> {
    const ok = await this.dialogs.confirm(
      'Copy people, log entries and summaries from your DevCraft 1.x situation folder? Records that already exist are skipped.',
      { title: 'Import situational awareness from DevCraft 1.x', confirmLabel: 'Import' },
    );
    if (!ok) return;
    this.situationImporting.set(true);
    this.situationError.set(null);
    try {
      this.situationResult.set(await this.api.importSituationV1());
    } catch (e) {
      this.situationResult.set(null);
      this.situationError.set(errorMessage(e));
    } finally {
      this.situationImporting.set(false);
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
