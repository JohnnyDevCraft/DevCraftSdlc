import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { AnnouncePanelComponent, AVAILABILITY_TEXT, TEST_QUEUED } from './announce-panel.component';
import { ApiError, ApiService } from '../../../core/api.service';
import { EventsService, ServiceEvent } from '../../../core/events.service';
import { AnnounceStatus, AppConfig } from '../../../core/models';

function status(overrides: Partial<AnnounceStatus> = {}): AnnounceStatus {
  return {
    enabled: false,
    backend: 'macOS say',
    availability: 'Detected',
    reason: null,
    guidance: null,
    lastResult: 'Speech was found, but no playback has finished yet.',
    lastError: null,
    ...overrides,
  };
}

function config(): AppConfig {
  return {
    dataFolder: '',
    database: { provider: 'Sqlite', connectionString: '' },
    api: { port: 5517 },
    automation: { maxConcurrentAgents: 3, agentTimeoutMinutes: 30, loopIntervalSeconds: 30 },
    builtInAgents: { system: 'Claude', model: 'opus', thinkingLevel: '' },
    git: { branchTemplate: '', branchVariables: {}, baseBranch: '' },
    shell: { executable: '' },
    situation: { enabled: true, scale: 'weeks' },
    announce: { enabled: false },
    featureTypes: ['bug'],
  };
}

async function render(initial: AnnounceStatus = status()) {
  const events = new Subject<ServiceEvent>();
  const api = {
    announceStatus: vi.fn().mockResolvedValue(initial),
    testAnnouncement: vi.fn().mockResolvedValue(status({ availability: 'Detected' })),
    settings: vi.fn().mockResolvedValue(config()),
    saveSettings: vi.fn().mockResolvedValue({ ok: true, restartRequired: false }),
  };
  await TestBed.configureTestingModule({
    imports: [AnnouncePanelComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: EventsService, useValue: { messages: events.asObservable() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(AnnouncePanelComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, events };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function testButton(element: HTMLElement): HTMLButtonElement {
  const found = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Test Announcement');
  expect(found).toBeTruthy();
  return found as HTMLButtonElement;
}

describe('AnnouncePanel', () => {
  // TEST-230
  it('renders the toggle, the test button and status only', async () => {
    const { element } = await render();
    const panel = element.querySelector('[data-panel="announce"]') as HTMLElement;
    expect(panel.querySelector('h2')?.textContent).toBe('DevCraft Announce');
    expect(panel.querySelectorAll('input').length).toBe(1);
    expect((panel.querySelector('input[name="announceEnabled"]') as HTMLInputElement).type).toBe('checkbox');
    expect(panel.querySelectorAll('button').length).toBe(1);
    expect(panel.querySelector('select, input[type="range"], input[type="number"], textarea')).toBeNull();
    const text = panel.textContent!.toLowerCase();
    for (const word of ['voice:', 'rate', 'pitch', 'language']) {
      expect(text).not.toContain(word);
    }
  });

  // TEST-231
  it('toggle re-reads settings and saves only announce.enabled', async () => {
    const { fixture, element, api } = await render();
    const fresh = { ...config(), automation: { maxConcurrentAgents: 7, agentTimeoutMinutes: 30, loopIntervalSeconds: 30 } };
    api.settings.mockResolvedValueOnce(fresh);
    const toggle = element.querySelector('input[name="announceEnabled"]') as HTMLInputElement;
    toggle.checked = true;
    toggle.dispatchEvent(new Event('change'));
    await settle(fixture);
    expect(api.settings).toHaveBeenCalledTimes(1);
    const saved = api.saveSettings.mock.calls[0][0] as AppConfig;
    expect(saved).toEqual({ ...fresh, announce: { enabled: true } });
    expect(api.announceStatus).toHaveBeenCalledTimes(2);
  });

  // TEST-232
  it('disables the test button when speech is Unavailable and shows guidance', async () => {
    const { element } = await render(status({ availability: 'Unavailable', reason: 'spd-say was not found on PATH.', guidance: 'Install speech-dispatcher.' }));
    expect(testButton(element).disabled).toBe(true);
    expect(element.querySelector('[data-guidance]')?.textContent).toBe('Install speech-dispatcher.');
    expect(element.querySelector('[data-reason]')?.textContent).toBe('spd-say was not found on PATH.');
  });

  // TEST-233
  it('shows Detected and Verified distinctly', async () => {
    const detected = await render(status({ availability: 'Detected' }));
    expect(detected.element.querySelector('[data-availability]')?.textContent).toBe(AVAILABILITY_TEXT['Detected']);
    TestBed.resetTestingModule();
    const verified = await render(status({ availability: 'Verified' }));
    expect(verified.element.querySelector('[data-availability]')?.textContent).toBe(AVAILABILITY_TEXT['Verified']);
    expect(AVAILABILITY_TEXT['Verified']).toContain('finished without error');
    expect(AVAILABILITY_TEXT['Verified']).not.toMatch(/heard|audible/i);
  });

  // TEST-234
  it('refreshes on announce events only', async () => {
    const { fixture, api, events } = await render();
    events.next({ kind: 'announce', id: null, at: '2026-12-10T00:00:00Z' });
    events.next({ kind: 'feature', id: 'f1', at: '2026-12-10T00:00:00Z' });
    await settle(fixture);
    expect(api.announceStatus).toHaveBeenCalledTimes(2);
  });

  it('test button queues the test and confirms it', async () => {
    const { fixture, element, api } = await render();
    testButton(element).click();
    await settle(fixture);
    expect(api.testAnnouncement).toHaveBeenCalledTimes(1);
    expect(element.querySelector('[data-notice]')?.textContent).toBe(TEST_QUEUED);
  });

  it('test refused with 409 shows the service message', async () => {
    const { fixture, element, api } = await render();
    api.testAnnouncement.mockRejectedValueOnce(new ApiError(409, 'No speech here. Install a voice.', null));
    testButton(element).click();
    await settle(fixture);
    expect(element.querySelector('[data-action-error]')?.textContent).toBe('No speech here. Install a voice.');
  });
});
