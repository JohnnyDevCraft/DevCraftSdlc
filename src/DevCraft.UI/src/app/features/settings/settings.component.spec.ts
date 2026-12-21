import { signal } from '@angular/core';
import { Subject } from 'rxjs';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SettingsComponent } from './settings.component';
import { ApiError, ApiService } from '../../core/api.service';
import { ConnectionService } from '../../core/connection.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService, ServiceEvent } from '../../core/events.service';

const systems = [
  {
    id: 's1',
    name: 'Claude',
    executable: 'claude',
    active: true,
    models: [
      { id: 'm1', name: 'Opus', value: 'opus', active: true },
      { id: 'm2', name: 'Haiku', value: 'haiku', active: false },
    ],
    thinkingLevels: [{ id: 't1', name: 'High', value: 'high', active: true }],
  },
  {
    id: 's2',
    name: 'Codex',
    executable: 'codex',
    active: true,
    models: [
      { id: 'm3', name: 'GPT-5', value: 'gpt-5', active: true },
      { id: 'm4', name: 'GPT-4', value: 'gpt-4', active: false },
    ],
    thinkingLevels: [{ id: 't2', name: 'Medium', value: 'medium', active: true }],
  },
  { id: 's3', name: 'Retired', executable: 'gone', active: false, models: [], thinkingLevels: [] },
];

function config() {
  return {
    dataFolder: '',
    database: { provider: 'Sqlite', connectionString: '' },
    api: { port: 5517 },
    automation: { maxConcurrentAgents: 2, agentTimeoutMinutes: 30, loopIntervalSeconds: 30, maxBlockResolutionAttempts: 2 },
    builtInAgents: { system: 'Claude', model: 'opus', thinkingLevel: '' },
    git: { branchTemplate: '', branchVariables: {}, baseBranch: '' },
    shell: { executable: '' },
    situation: { enabled: false, scale: 'weeks' },
    featureTypes: ['feature'],
  };
}

const watcher = {
  id: 'w1',
  boardId: 'b1',
  boardName: 'Board One',
  intakeListId: 'l2',
  intakeListName: 'To DevCraft',
  importedListId: 'l3',
  importedListName: 'In DevCraft',
  intervalSeconds: 90,
  autoReady: true,
  dateCreated: '2026-11-30T10:00:00Z',
  lastRun: null,
  lastImported: 2,
  totalImported: 7,
  lastError: 'Trello: 429',
};

const vsCode = {
  id: 'vscode:/Applications/Visual Studio Code.app',
  name: 'Visual Studio Code',
  path: '/Applications/Visual Studio Code.app',
  available: true,
  supported: true,
  message: null,
};

async function render(overrides: Record<string, unknown> = {}, connection: Record<string, unknown> = {}) {
  const events = new Subject<ServiceEvent>();
  const api = {
    editors: vi.fn().mockResolvedValue({ selected: '', items: [vsCode], message: null }),
    settings: vi.fn().mockResolvedValue(config()),
    health: vi.fn().mockResolvedValue({ status: 'running', version: '2.0.0' }),
    agentSystems: vi.fn().mockResolvedValue(systems),
    trelloWatchers: vi.fn().mockResolvedValue([watcher]),
    pollTrelloWatchers: vi.fn().mockResolvedValue([watcher]),
    deleteTrelloWatcher: vi.fn().mockResolvedValue(null),
    trelloConnection: vi.fn().mockResolvedValue({ hasApiKey: true, connected: true, username: 'john', error: null }),
    saveSettings: vi.fn().mockResolvedValue({ ok: true, restartRequired: true }),
    announceStatus: vi.fn().mockResolvedValue({
      enabled: false,
      backend: 'macOS say',
      availability: 'Detected',
      reason: null,
      guidance: null,
      lastResult: null,
      lastError: null,
    }),
    testAnnouncement: vi.fn(),
    terminals: vi.fn().mockResolvedValue({
      platform: 'Linux',
      default: 'konsole',
      selected: '',
      terminals: [
        { id: 'gnome-terminal', name: 'GNOME Terminal', available: false, close: 'OnExit' },
        { id: 'konsole', name: 'Konsole', available: true, close: 'OnExit' },
        { id: 'kitty', name: 'kitty', available: true, close: 'Limited' },
      ],
    }),
    scanAgentSystems: vi.fn().mockResolvedValue({ found: ['Claude Code'], missing: ['Codex'] }),
    serviceLogDates: vi.fn().mockResolvedValue([]),
    serviceLog: vi.fn().mockResolvedValue({ total: 0, page: 1, pageSize: 50, items: [] }),
    importLibraryV1: vi.fn().mockResolvedValue({
      profileFolder: '/Users/someone/.DevCraft',
      added: 5,
      skipped: 2,
      kinds: [
        { kind: 'skills', added: 3, skipped: 1 },
        { kind: 'standards', added: 2, skipped: 0 },
        { kind: 'architectures', added: 0, skipped: 1 },
        { kind: 'templates', added: 0, skipped: 0 },
      ],
      errors: ['bad.md: no front matter'],
    }),
    managerSettings: vi.fn().mockResolvedValue({
      useDefaultOrigin: true,
      defaultOrigin: 'https://manage.xelseor.com',
      customOrigin: null,
      effectiveOrigin: 'https://manage.xelseor.com',
      clientIdOverride: null,
      intervalSeconds: 60,
      directivesEnabled: false,
      installationKey: '33333333-3333-3333-3333-333333333333',
      installationName: 'Mac Studio',
      updatedAt: '2026-12-05T09:00:00Z',
    }),
    managerStatus: vi.fn().mockResolvedValue({
      status: 'NotConnected',
      account: null,
      installationName: 'Mac Studio',
      installationKey: '33333333-3333-3333-3333-333333333333',
      effectiveOrigin: 'https://manage.xelseor.com',
      useDefaultOrigin: true,
      lastPushAt: null,
      lastPullAt: null,
      nextAttemptAt: null,
      pendingDirectiveCount: 0,
      heldRecords: [],
      heldRecordCount: 0,
      lastError: null,
      lastErrorAt: null,
      capabilities: [],
      capabilityWarning: null,
      directivesEnabled: false,
      serverDirectivesEnabled: false,
      isCustomOrigin: false,
    }),
    importSituationV1: vi.fn().mockResolvedValue({
      profileFolder: '/Users/someone/.DevCraft',
      peopleAdded: 4,
      logEntriesAdded: 17,
      summariesAdded: 3,
      skipped: 6,
      scale: 'weeks',
      markedLegacy: 9,
      alreadyRolledUp: 2,
      alreadyRolledUpRecords: ['summary 2025-W01 (already rolled up)'],
      derivedIds: 5,
      orphanSummaries: 7,
      topLevelSummaries: 1,
      errors: ['log-entries.json: entry 9 has no date'],
    }),
    ...overrides,
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn() };
  await TestBed.configureTestingModule({
    imports: [SettingsComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
      { provide: EventsService, useValue: { restart: vi.fn(), messages: events.asObservable() } },
      {
        provide: ConnectionService,
        useValue: {
          isDesktop: false,
          current: signal(null),
          storedToken: () => '',
          saveToken: vi.fn(),
          serviceControl: vi.fn(),
          get: vi.fn().mockResolvedValue({ baseUrl: 'http://127.0.0.1:5517', token: '' }),
          ...connection,
        },
      },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(SettingsComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, dialogs, events };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function optionValues(element: HTMLElement, selector: string): string[] {
  const select = element.querySelector(selector) as HTMLSelectElement;
  expect(select, selector).toBeTruthy();
  return Array.from(select.options).map((o) => o.value);
}

describe('Settings', () => {
  // WI-160: the CLI also reports the leftover processes it ended.
  async function stopService(result: Record<string, unknown>) {
    const serviceControl = vi.fn(async (verb: string) => (verb === 'status' ? { state: result['ok'] ? 'Stopped' : 'Running' } : result));
    const { fixture, element } = await render({}, { isDesktop: true, serviceControl });
    (fixture.componentInstance as unknown as { state: { set(value: string): void } }).state.set('Running');
    fixture.detectChanges();
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Stop')!.click();
    await settle(fixture);
    expect(serviceControl).toHaveBeenCalledWith('stop');
    return element;
  }

  it('shows a stop that also ended a leftover process as a success', async () => {
    const element = await stopService({ ok: true, error: null, state: 'Stopped', swept: [{ pid: 62409, outcome: 'Forced' }], note: 'A note.' });
    expect(element.querySelector('.error-text[role="alert"]')).toBeNull();
  });

  it('names the process that a stop could not end', async () => {
    const element = await stopService({
      ok: false, error: 'devcraft-service is still running and could not be stopped (PID 62409).', state: 'Running',
      swept: [{ pid: 62409, outcome: 'Remaining' }], note: null,
    });
    expect(element.querySelector('.error-text[role="alert"]')?.textContent).toContain('62409');
  });

  it('imports the library from DevCraft 1.x', async () => {
    const { fixture, element, api, dialogs } = await render();

    const action = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Import library from DevCraft 1.x');
    expect(action).toBeTruthy();
    action!.click();
    await settle(fixture);

    expect(dialogs.confirm).toHaveBeenCalled();
    expect(api.importLibraryV1).toHaveBeenCalledTimes(1);
    const skills = element.querySelector('[data-import-kind="skills"]');
    expect(skills?.textContent).toContain('3');
    expect(skills?.textContent).toContain('1');
    expect(element.querySelector('[data-import-kind="standards"]')?.textContent).toContain('2');
    expect(element.textContent).toContain('bad.md: no front matter');
    expect(element.textContent).toContain('/Users/someone/.DevCraft');
  });

  it('imports situational awareness from DevCraft 1.x', async () => {
    const { fixture, element, api, dialogs } = await render();

    const action = Array.from(element.querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === 'Import situational awareness from DevCraft 1.x',
    );
    expect(action).toBeTruthy();
    action!.click();
    await settle(fixture);

    expect(dialogs.confirm).toHaveBeenCalled();
    expect(api.importSituationV1).toHaveBeenCalledTimes(1);
    const panel = element.querySelector('[data-panel="situation-import"]') as HTMLElement;
    expect(panel).toBeTruthy();
    expect(panel.querySelector('[data-situation-count="people"]')?.textContent).toContain('4');
    expect(panel.querySelector('[data-situation-count="logEntries"]')?.textContent).toContain('17');
    expect(panel.querySelector('[data-situation-count="summaries"]')?.textContent).toContain('3');
    expect(panel.textContent).toContain('6 skipped');
    expect(panel.querySelector('.error-text')?.textContent).toContain('log-entries.json: entry 9 has no date');
    expect(panel.textContent).toContain('/Users/someone/.DevCraft');
  });

  it('import result shows marked legacy and orphan counters', async () => {
    const { fixture, element } = await render();
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Import situational awareness from DevCraft 1.x')!
      .click();
    await settle(fixture);
    const panel = element.querySelector('[data-panel="situation-import"]') as HTMLElement;
    expect(panel.querySelector('[data-situation-count="markedLegacy"]')?.textContent).toContain('9');
    expect(panel.querySelector('[data-situation-count="alreadyRolledUp"]')?.textContent).toContain('2');
    expect(panel.querySelector('[data-situation-count="derivedIds"]')?.textContent).toContain('5');
    expect(panel.querySelector('[data-situation-count="orphanSummaries"]')?.textContent).toContain('7');
    expect(panel.querySelector('[data-situation-count="orphanSummaries"]')?.textContent).toContain('weeks');
    expect(panel.querySelector('[data-situation-count="topLevelSummaries"]')?.textContent).toContain('1');
    expect(panel.querySelector('[data-situation-rolled-up]')?.textContent).toContain('summary 2025-W01 (already rolled up)');
  });

  it('does not import situational awareness when the confirmation is declined', async () => {
    const { fixture, element, api, dialogs } = await render();
    dialogs.confirm.mockResolvedValue(false);
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Import situational awareness from DevCraft 1.x')!
      .click();
    await settle(fixture);
    expect(api.importSituationV1).not.toHaveBeenCalled();
  });

  it('offers a folder picker for the data folder only', async () => {
    const { element } = await render();
    expect(element.querySelector('dc-folder-input[name="dataFolder"]')).toBeTruthy();
    expect(element.querySelector('dc-folder-input[name="connectionString"]')).toBeNull();
    expect(element.querySelector('dc-folder-input[name="shell"]')).toBeNull();
  });

  it('filters models by the chosen WorkItem Init system', async () => {
    const { fixture, element, api } = await render();

    expect(optionValues(element, 'select[name="biSystem"]')).toEqual(['Claude', 'Codex']);
    expect(optionValues(element, 'select[name="biModel"]')).toEqual(['opus']);

    const system = element.querySelector('select[name="biSystem"]') as HTMLSelectElement;
    system.value = 'Codex';
    system.dispatchEvent(new Event('change'));
    await settle(fixture);

    expect(optionValues(element, 'select[name="biModel"]')).toEqual(['gpt-5']);
    expect((element.querySelector('select[name="biModel"]') as HTMLSelectElement).value).toBe('gpt-5');
    expect(optionValues(element, 'select[name="biLevel"]')).toEqual(['', 'medium']);

    const save = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings');
    save!.click();
    await settle(fixture);
    expect(api.saveSettings).toHaveBeenCalledWith(
      expect.objectContaining({ builtInAgents: { system: 'Codex', model: 'gpt-5', thinkingLevel: '' } }),
    );
  });

  it('lists Trello watchers without an edit control', async () => {
    const { element } = await render();

    const panel = element.querySelector('[data-panel="trello-watchers"]') as HTMLElement;
    expect(panel).toBeTruthy();
    const row = panel.querySelector('[data-watcher="w1"]') as HTMLElement;
    expect(row.textContent).toContain('Board One');
    expect(row.textContent).toContain('To DevCraft');
    expect(row.textContent).toContain('In DevCraft');
    expect(row.textContent).toContain('90');
    expect(row.textContent).toContain('Yes');
    expect(row.textContent).toContain('Never');
    expect(row.textContent).toContain('7');
    expect(row.textContent).toContain('Trello: 429');
    const labels = Array.from(panel.querySelectorAll('button, a')).map((b) => b.textContent?.trim() ?? '');
    expect(labels.some((l) => /edit/i.test(l))).toBe(false);
    expect(element.querySelector('input[name="twBoard0"]')).toBeNull();
  });

  it('removes a watcher after confirmation', async () => {
    const { fixture, element, api, dialogs } = await render();
    const row = element.querySelector('[data-watcher="w1"]') as HTMLElement;
    const remove = Array.from(row.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Remove');
    expect(remove).toBeTruthy();
    api.trelloWatchers.mockResolvedValue([]);

    remove!.click();
    await settle(fixture);

    expect(dialogs.confirm).toHaveBeenCalled();
    expect(api.deleteTrelloWatcher).toHaveBeenCalledWith('w1');
    expect(element.querySelector('[data-watcher="w1"]')).toBeNull();
  });

  it('does not remove a watcher when the confirmation is declined', async () => {
    const { fixture, element, api, dialogs } = await render();
    dialogs.confirm.mockResolvedValue(false);
    const row = element.querySelector('[data-watcher="w1"]') as HTMLElement;
    Array.from(row.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Remove')!
      .click();
    await settle(fixture);
    expect(api.deleteTrelloWatcher).not.toHaveBeenCalled();
  });

  it('polls watchers now', async () => {
    const { fixture, element, api } = await render();
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Poll now')!
      .click();
    await settle(fixture);
    expect(api.pollTrelloWatchers).toHaveBeenCalledTimes(1);
  });

  it('opens the wizard from Add a watcher', async () => {
    const { fixture, element } = await render();
    expect(element.querySelector('dc-trello-watcher-wizard')).toBeNull();
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Add a watcher')!
      .click();
    await settle(fixture);
    expect(element.querySelector('dc-trello-watcher-wizard')).toBeTruthy();
    expect(element.textContent).toContain('Connected to Trello as john');
  });

  it('reloads watchers when the service publishes a watcher event', async () => {
    const { fixture, api, events } = await render();
    const before = api.trelloWatchers.mock.calls.length;
    events.next({ kind: 'watcher', id: 'w1', at: '2026-12-01T00:00:00Z' });
    events.next({ kind: 'feature', id: 'f1', at: '2026-12-01T00:00:00Z' });
    await settle(fixture);
    expect(api.trelloWatchers.mock.calls.length).toBe(before + 1);
  });

  it('does not send trelloWatchers when saving settings', async () => {
    const { fixture, element, api } = await render();
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Save settings')!
      .click();
    await settle(fixture);
    expect(api.saveSettings).toHaveBeenCalledTimes(1);
    expect(api.saveSettings.mock.calls[0][0]).not.toHaveProperty('trelloWatchers');
  });

  it('opens the service log modal', async () => {
    const { fixture, element } = await render();
    expect(element.querySelector('dc-service-log-modal')).toBeNull();
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Service log')!
      .click();
    await settle(fixture);
    expect(element.querySelector('dc-service-log-modal')).toBeTruthy();
  });

  it('rescan agents calls the API and reloads systems', async () => {
    const { fixture, element, api } = await render();
    const before = api.agentSystems.mock.calls.length;
    Array.from(element.querySelectorAll('button'))
      .find((b) => b.textContent?.trim() === 'Rescan agents')!
      .click();
    await settle(fixture);
    expect(api.scanAgentSystems).toHaveBeenCalledTimes(1);
    expect(api.agentSystems.mock.calls.length).toBeGreaterThan(before);
    expect(element.textContent).toContain('Found: Claude Code');
  });

  it('shows situation scale as a sprint/weeks select', async () => {
    const { element } = await render();
    expect(optionValues(element, 'select[name="scale"]')).toEqual(['sprint', 'weeks']);
    expect((element.querySelector('select[name="scale"]') as HTMLSelectElement).value).toBe('weeks');
  });

  it('settings shows MaxBlockResolutionAttempts next to the timeout and saves it', async () => {
    const { fixture, element, api } = await render();
    const names = Array.from(element.querySelectorAll('fieldset input')).map((i) => i.getAttribute('name'));
    expect(names.indexOf('maxBlockResolutionAttempts')).toBe(names.indexOf('agentTimeoutMinutes') + 1);
    const input = element.querySelector('input[name="maxBlockResolutionAttempts"]') as HTMLInputElement;
    expect(input.value).toBe('2');
    expect(input.getAttribute('min')).toBe('0');

    input.value = '0';
    input.dispatchEvent(new Event('input'));
    await settle(fixture);
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);

    expect(api.saveSettings.mock.calls[0][0].automation.maxBlockResolutionAttempts).toBe(0);
  });

  it('settings rejects a negative attempt limit', async () => {
    const { fixture, element, api } = await render();
    const input = element.querySelector('input[name="maxBlockResolutionAttempts"]') as HTMLInputElement;
    input.value = '-1';
    input.dispatchEvent(new Event('input'));
    await settle(fixture);

    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);

    expect(api.saveSettings).not.toHaveBeenCalled();
    expect(element.textContent).toContain('Max block resolution attempts must be a whole number of 0 or more.');
  });

  it('saves and clears the summary agent', async () => {
    const { fixture, element, api } = await render();
    const system = element.querySelector('select[name="saSystem"]') as HTMLSelectElement;
    system.value = 'Codex';
    system.dispatchEvent(new Event('change'));
    await settle(fixture);
    expect(optionValues(element, 'select[name="saModel"]')).toContain('gpt-5');
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(api.saveSettings.mock.calls[0][0].situation.summaryAgent).toEqual({ system: 'Codex', model: 'gpt-5', thinkingLevel: '' });

    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Use built-in agent default')!.click();
    await settle(fixture);
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(api.saveSettings.mock.calls[1][0].situation.summaryAgent).toEqual({ system: '', model: '', thinkingLevel: '' });
  });

  it('lists available terminals in the default terminal select and saves the choice', async () => {
    const { fixture, element, api } = await render();
    expect(optionValues(element, 'select[name="terminal"]')).toEqual(['', 'konsole', 'kitty']);
    const select = element.querySelector('select[name="terminal"]') as HTMLSelectElement;
    expect(select.options[0].textContent).toContain('(platform default');
    select.value = 'kitty';
    select.dispatchEvent(new Event('change'));
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(api.saveSettings.mock.calls[0][0].terminal).toEqual({ default: 'kitty' });
  });

  it('labels terminals whose window may stay open, and explains the chosen one', async () => {
    const { fixture, element } = await render();
    const select = element.querySelector('select[name="terminal"]') as HTMLSelectElement;
    const labels = Array.from(select.options).map((o) => o.textContent?.trim());
    expect(labels).toContain('Konsole');
    expect(labels).toContain('kitty (window may stay open)');
    select.value = 'kitty';
    select.dispatchEvent(new Event('change'));
    await settle(fixture);
    expect(element.querySelector('[data-terminal-close]')?.textContent).toContain('may stay open after the run ends');
    select.value = 'konsole';
    select.dispatchEvent(new Event('change'));
    await settle(fixture);
    expect(element.querySelector('[data-terminal-close]')?.textContent).toContain('closes by itself');
  });

  it('shows the service message when a terminal choice is refused, and does not mark the settings saved', async () => {
    const { fixture, element, api, dialogs } = await render();
    const refusal = "Terminal 'kitty' is not detected on this computer, so it was not saved. Detected terminals: konsole.";
    api.saveSettings.mockRejectedValueOnce(new ApiError(400, refusal, null));
    const select = element.querySelector('select[name="terminal"]') as HTMLSelectElement;
    select.value = 'kitty';
    select.dispatchEvent(new Event('change'));
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(dialogs.error).toHaveBeenCalledWith(refusal);
    expect(dialogs.info).not.toHaveBeenCalledWith('Settings saved. Restart the service to apply.');
  });

  it('rescan reloads the terminal list', async () => {
    const { fixture, element, api } = await render();
    const before = api.terminals.mock.calls.length;
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Rescan')!.click();
    await settle(fixture);
    expect(api.terminals.mock.calls.length).toBe(before + 1);
  });

  it('single VS Code install is the only option', async () => {
    const { element } = await render();
    const select = element.querySelector('select[name="vsCode"]') as HTMLSelectElement;
    expect(optionValues(element, 'select[name="vsCode"]')).toEqual([vsCode.id]);
    expect(select.value).toBe(vsCode.id);
  });

  it('stale saved editor stays selected with message', async () => {
    const stale = {
      id: 'vscode:/Users/me/Applications/Visual Studio Code.app',
      name: 'Visual Studio Code (not found)',
      path: '/Users/me/Applications/Visual Studio Code.app',
      available: false,
      supported: true,
      message: 'The saved Visual Studio Code installation (/Users/me/Applications/Visual Studio Code.app) was not found.',
    };
    const saved = { ...config(), editor: { vsCode: { id: stale.id, path: stale.path } } };
    const { element } = await render({
      settings: vi.fn().mockResolvedValue(saved),
      editors: vi.fn().mockResolvedValue({ selected: stale.id, items: [vsCode, stale], message: null }),
    });
    const select = element.querySelector('select[name="vsCode"]') as HTMLSelectElement;
    expect(select.value).toBe(stale.id);
    expect(select.selectedOptions[0].textContent).toContain('(not found)');
    expect(element.querySelector('[data-editor-message]')?.textContent).toContain('was not found');
  });

  it('rescan reloads both lists and shows messages', async () => {
    const editors = vi
      .fn()
      .mockResolvedValueOnce({ selected: '', items: [vsCode], message: null })
      .mockResolvedValue({ selected: '', items: [], message: 'No Visual Studio Code installation was found.' });
    const terminals = vi.fn().mockResolvedValue({
      platform: 'Linux',
      default: 'x-terminal-emulator',
      selected: '',
      terminals: [
        {
          id: 'x-terminal-emulator',
          name: 'System default',
          available: true,
          close: 'OnExit',
          folderSupported: false,
          message: 'System default is not supported for Open in Terminal; choose another terminal in Settings.',
        },
        { id: 'konsole', name: 'Konsole', available: true, close: 'OnExit', folderSupported: true, message: null },
      ],
    });
    const { fixture, element, api } = await render({ editors, terminals });
    const before = [api.editors.mock.calls.length, api.terminals.mock.calls.length];
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Rescan')!.click();
    await settle(fixture);
    expect([api.editors.mock.calls.length, api.terminals.mock.calls.length]).toEqual([before[0] + 1, before[1] + 1]);
    expect(element.querySelector('[data-editor-message]')?.textContent).toContain('No Visual Studio Code installation was found.');
    expect(element.querySelector('[data-terminal-folder]')?.textContent).toContain('not supported for Open in Terminal');
    const labels = Array.from((element.querySelector('select[name="terminal"]') as HTMLSelectElement).options).map((o) => o.textContent?.trim());
    expect(labels).toContain('System default (no Open in Terminal)');
  });

  it('saves the chosen VS Code install', async () => {
    const second = { ...vsCode, id: 'vscode:/Users/me/Applications/Visual Studio Code.app', name: 'Visual Studio Code (~/Applications)' };
    const { fixture, element, api } = await render({
      editors: vi.fn().mockResolvedValue({ selected: '', items: [vsCode, second], message: null }),
    });
    const select = element.querySelector('select[name="vsCode"]') as HTMLSelectElement;
    select.value = second.id;
    select.dispatchEvent(new Event('change'));
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(api.saveSettings.mock.calls[0][0].editor.vsCode.id).toBe(second.id);
  });

  it('links to the Desktop Agent Instructions page', async () => {
    const { element } = await render();
    expect(element.querySelector('a[data-agent-instructions]')?.getAttribute('href')).toBe('/settings/agent-instructions');
  });

  it('shows the DevCraft Manager panel', async () => {
    const { element, api } = await render();
    const panel = element.querySelector('[data-panel="manager"]') as HTMLElement;
    expect(panel).toBeTruthy();
    expect(api.managerStatus).toHaveBeenCalled();
    expect(panel.querySelector('[data-default-origin]')?.textContent).toContain('https://manage.xelseor.com');
  });

  it('shows the DevCraft Announce panel above the AppConfig form', async () => {
    const { element, api } = await render();
    const panel = element.querySelector('[data-panel="announce"]') as HTMLElement;
    const form = Array.from(element.querySelectorAll('form')).find((f) => f.querySelector('h2')?.textContent === 'AppConfig.json') as HTMLElement;
    expect(form).toBeTruthy();
    expect(panel).toBeTruthy();
    expect(api.announceStatus).toHaveBeenCalled();
    expect(panel.compareDocumentPosition(form) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  // WI-140 TEST-235
  it('settings save keeps the fresh announce value instead of a stale copy', async () => {
    const { fixture, element, api } = await render();
    api.settings.mockResolvedValueOnce({ ...config(), announce: { enabled: true } });
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(api.saveSettings.mock.calls[0][0].announce).toEqual({ enabled: true });
  });

  // WI-140 TEST-236
  it('hides the restart notice when the save needs no restart', async () => {
    const { fixture, element, api, dialogs } = await render();
    api.saveSettings.mockResolvedValueOnce({ ok: true, restartRequired: false });
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(dialogs.info).toHaveBeenCalledWith('Settings saved.');
    expect(element.querySelector('[data-saved]')?.textContent?.trim()).toBe('Saved.');
  });

  it('keeps the restart notice when the save needs a restart', async () => {
    const { fixture, element, dialogs } = await render();
    Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save settings')!.click();
    await settle(fixture);
    expect(dialogs.info).toHaveBeenCalledWith('Settings saved. Restart the service to apply.');
    expect(element.querySelector('[data-saved]')?.textContent).toContain('Restart the service to apply.');
  });
});
