import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SettingsComponent } from './settings.component';
import { ApiService } from '../../core/api.service';
import { ConnectionService } from '../../core/connection.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';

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
    automation: { maxConcurrentAgents: 2, agentTimeoutMinutes: 30, loopIntervalSeconds: 30 },
    builtInAgents: { system: 'Claude', model: 'opus', thinkingLevel: '' },
    git: { branchTemplate: '', branchVariables: {}, baseBranch: '' },
    shell: { executable: '' },
    situation: { enabled: false, scale: 'weeks' },
    featureTypes: ['feature'],
    trelloWatchers: [],
  };
}

async function render() {
  const api = {
    settings: vi.fn().mockResolvedValue(config()),
    health: vi.fn().mockResolvedValue({ status: 'running', version: '2.0.0' }),
    agentSystems: vi.fn().mockResolvedValue(systems),
    trelloWatchers: vi.fn().mockResolvedValue([]),
    pollTrelloWatchers: vi.fn().mockResolvedValue([]),
    saveSettings: vi.fn().mockResolvedValue({ ok: true, restartRequired: true }),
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
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn() };
  await TestBed.configureTestingModule({
    imports: [SettingsComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
      { provide: EventsService, useValue: { restart: vi.fn() } },
      {
        provide: ConnectionService,
        useValue: {
          isDesktop: false,
          current: signal(null),
          storedToken: () => '',
          saveToken: vi.fn(),
          serviceControl: vi.fn(),
          get: vi.fn().mockResolvedValue({ baseUrl: 'http://127.0.0.1:5517', token: '' }),
        },
      },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(SettingsComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, dialogs };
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
});
