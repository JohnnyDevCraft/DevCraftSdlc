import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { ManagerPanelComponent, DIRECTIVES_WARNING, RECONCILE_UNAVAILABLE } from './manager-panel.component';
import { ApiError, ApiService } from '../../../core/api.service';
import { DialogService } from '../../../core/dialog.service';
import { EventsService, ServiceEvent } from '../../../core/events.service';
import { ManagerSettings, ManagerStatus } from '../../../core/models';
import { CUSTOM_ORIGIN_WARNING } from './manager-status.component';

const DEFAULT_ORIGIN = 'https://manage.xelseor.com';
const HELD_REASON = 'Manager requires a remote repo URL (WI-129)';

function settings(overrides: Partial<ManagerSettings> = {}): ManagerSettings {
  return {
    useDefaultOrigin: true,
    defaultOrigin: DEFAULT_ORIGIN,
    customOrigin: null,
    effectiveOrigin: DEFAULT_ORIGIN,
    clientIdOverride: null,
    intervalSeconds: 60,
    directivesEnabled: false,
    installationKey: '33333333-3333-3333-3333-333333333333',
    installationName: 'Mac Studio',
    updatedAt: '2026-12-05T09:00:00Z',
    ...overrides,
  };
}

function status(overrides: Partial<ManagerStatus> = {}): ManagerStatus {
  return {
    status: 'Connected',
    account: null,
    installationName: 'Mac Studio',
    installationKey: '33333333-3333-3333-3333-333333333333',
    effectiveOrigin: DEFAULT_ORIGIN,
    useDefaultOrigin: true,
    lastPushAt: '2026-12-05T10:00:00Z',
    lastPullAt: '2026-12-05T10:01:00Z',
    nextAttemptAt: '2026-12-05T10:02:00Z',
    pendingDirectiveCount: 2,
    heldRecords: [{ entityType: 'Projects', sourceId: '44444444-4444-4444-4444-444444444444', reason: HELD_REASON, displayName: 'Shop' }],
    heldRecordCount: 1,
    lastError: 'Manager answered 503; retrying.',
    lastErrorAt: '2026-12-05T10:03:00Z',
    capabilities: [],
    capabilityWarning: null,
    directivesEnabled: false,
    serverDirectivesEnabled: true,
    isCustomOrigin: false,
    ...overrides,
  };
}

async function render(options: { settings?: ManagerSettings; status?: ManagerStatus; notFound?: boolean } = {}) {
  const events = new Subject<ServiceEvent>();
  const notFound = new ApiError(404, null, null);
  const api = {
    managerSettings: options.notFound ? vi.fn().mockRejectedValue(notFound) : vi.fn().mockResolvedValue(options.settings ?? settings()),
    managerStatus: options.notFound ? vi.fn().mockRejectedValue(notFound) : vi.fn().mockResolvedValue(options.status ?? status()),
    saveManagerSettings: vi.fn().mockResolvedValue({ ok: true, originChanged: false, settings: settings() }),
    connectManager: vi.fn().mockResolvedValue({ authorizeUrl: 'https://manage.xelseor.com/oauth/authorize?state=s' }),
    disconnectManager: vi.fn().mockResolvedValue({ ok: true, managerNotified: true, warning: null }),
    syncManager: vi.fn().mockResolvedValue({ ok: true }),
    reconcileManager: vi.fn().mockResolvedValue({ ok: true }),
    managerHeld: vi.fn().mockResolvedValue({ items: [], nextCursor: null, total: 0 }),
    managerCompleteness: vi.fn().mockResolvedValue({ types: [], projects: [] }),
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), error: vi.fn(), info: vi.fn() };
  await TestBed.configureTestingModule({
    imports: [ManagerPanelComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
      { provide: EventsService, useValue: { messages: events.asObservable() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(ManagerPanelComponent);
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

function setValue(element: HTMLElement, selector: string, value: string) {
  const control = element.querySelector(selector) as HTMLInputElement;
  expect(control, selector).toBeTruthy();
  control.value = value;
  control.dispatchEvent(new Event('input'));
}

function setChecked(element: HTMLElement, selector: string, checked: boolean) {
  const control = element.querySelector(selector) as HTMLInputElement;
  expect(control, selector).toBeTruthy();
  control.checked = checked;
  control.dispatchEvent(new Event('change'));
}

function button(element: HTMLElement, label: string): HTMLButtonElement {
  const found = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === label);
  expect(found, `button ${label}`).toBeTruthy();
  return found as HTMLButtonElement;
}

describe('ManagerPanel defaults and toggle', () => {
  it('renders inside data-panel="manager" with the default URL shown read-only', async () => {
    const { element } = await render();
    const panel = element.querySelector('[data-panel="manager"]');
    expect(panel).toBeTruthy();
    expect((element.querySelector('input[name="useDefaultOrigin"]') as HTMLInputElement).checked).toBe(true);
    expect(element.querySelector('[data-default-origin]')?.textContent).toContain(DEFAULT_ORIGIN);
    expect(element.querySelector('input[name="customOrigin"]')).toBeNull();
    expect((element.querySelector('input[name="intervalSeconds"]') as HTMLInputElement).value).toBe('60');
    expect((element.querySelector('input[name="installationName"]') as HTMLInputElement).value).toBe('Mac Studio');
    expect(element.querySelector('input[name="clientIdOverride"]')).toBeTruthy();
  });

  it('toggle off shows an editable URL field and saves only what changed', async () => {
    const { fixture, element, api } = await render();
    setChecked(element, 'input[name="useDefaultOrigin"]', false);
    await settle(fixture);
    expect(element.querySelector('[data-default-origin]')).toBeNull();
    setValue(element, 'input[name="customOrigin"]', 'https://manager.example.com');
    await settle(fixture);
    button(element, 'Save').click();
    await settle(fixture);
    expect(api.saveManagerSettings).toHaveBeenCalledWith({ useDefaultOrigin: false, customOrigin: 'https://manager.example.com' });
  });

  it('a URL change asks first and nothing is saved when declined', async () => {
    const { fixture, element, api, dialogs } = await render();
    dialogs.confirm.mockResolvedValue(false);
    setChecked(element, 'input[name="useDefaultOrigin"]', false);
    await settle(fixture);
    setValue(element, 'input[name="customOrigin"]', 'https://manager.example.com');
    await settle(fixture);
    button(element, 'Save').click();
    await settle(fixture);
    expect(dialogs.confirm).toHaveBeenCalled();
    expect(api.saveManagerSettings).not.toHaveBeenCalled();
  });

  it('shows the service error for an invalid URL', async () => {
    const { fixture, element, api } = await render();
    api.saveManagerSettings.mockRejectedValue(new ApiError(400, 'The Manager URL must be an absolute HTTPS URL.', null));
    setChecked(element, 'input[name="useDefaultOrigin"]', false);
    await settle(fixture);
    setValue(element, 'input[name="customOrigin"]', 'http://insecure.example.com');
    await settle(fixture);
    button(element, 'Save').click();
    await settle(fixture);
    expect(element.querySelector('[data-save-error]')?.textContent).toContain('The Manager URL must be an absolute HTTPS URL.');
  });

  it('says to connect again after the origin changed', async () => {
    const { fixture, element, api } = await render();
    api.saveManagerSettings.mockResolvedValue({ ok: true, originChanged: true, settings: settings({ useDefaultOrigin: false, customOrigin: 'https://m.example.com', effectiveOrigin: 'https://m.example.com' }) });
    setChecked(element, 'input[name="useDefaultOrigin"]', false);
    await settle(fixture);
    setValue(element, 'input[name="customOrigin"]', 'https://m.example.com');
    await settle(fixture);
    button(element, 'Save').click();
    await settle(fixture);
    expect(element.textContent).toContain('Connect again');
  });

  it('the directives opt-in shows the warning and asks before turning on', async () => {
    const { fixture, element, api, dialogs } = await render();
    expect(element.querySelector('[data-directives-warning]')?.textContent).toContain(DIRECTIVES_WARNING);
    expect(DIRECTIVES_WARNING).toContain('reach the agents');
    expect(DIRECTIVES_WARNING).toContain('a remote Run on a gated step opens a terminal on this machine');
    setChecked(element, 'input[name="directivesEnabled"]', true);
    await settle(fixture);
    expect(dialogs.confirm).toHaveBeenCalledWith(DIRECTIVES_WARNING, expect.anything());
    expect(api.saveManagerSettings).toHaveBeenCalledWith({ directivesEnabled: true });
  });

  it('a declined opt-in sends nothing and stays off', async () => {
    const { fixture, element, api, dialogs } = await render();
    dialogs.confirm.mockResolvedValue(false);
    setChecked(element, 'input[name="directivesEnabled"]', true);
    await settle(fixture);
    expect(api.saveManagerSettings).not.toHaveBeenCalled();
    expect((element.querySelector('input[name="directivesEnabled"]') as HTMLInputElement).checked).toBe(false);
  });
});

describe('ManagerPanel actions', () => {
  it('Connect opens the returned URL', async () => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const { fixture, element, api } = await render({ status: status({ status: 'NotConnected' }) });
    button(element, 'Connect').click();
    await settle(fixture);
    expect(api.connectManager).toHaveBeenCalled();
    // Security review 2, finding 4: the Manager page gets no window.opener (no reverse tabnabbing).
    expect(open).toHaveBeenCalledWith('https://manage.xelseor.com/oauth/authorize?state=s', '_blank', 'noopener,noreferrer');
    expect(element.textContent).toContain('Finish signing in to DevCraft Manager in your browser');
    open.mockRestore();
  });

  it('Disconnect asks first and does nothing when declined', async () => {
    const { fixture, element, api, dialogs } = await render();
    dialogs.confirm.mockResolvedValue(false);
    button(element, 'Disconnect').click();
    await settle(fixture);
    expect(dialogs.confirm).toHaveBeenCalled();
    expect(api.disconnectManager).not.toHaveBeenCalled();

    dialogs.confirm.mockResolvedValue(true);
    api.disconnectManager.mockResolvedValue({ ok: true, managerNotified: false, warning: 'Manager was not told about the disconnect: offline.' });
    button(element, 'Disconnect').click();
    await settle(fixture);
    expect(api.disconnectManager).toHaveBeenCalledTimes(1);
    expect(element.textContent).toContain('Manager was not told about the disconnect: offline.');
  });

  it('the busy flag disables only the clicked button', async () => {
    let finish: (v: unknown) => void = () => undefined;
    const { fixture, element, api } = await render();
    api.syncManager.mockReturnValue(new Promise((r) => (finish = r)));
    button(element, 'Sync Now').click();
    await settle(fixture);
    expect(button(element, 'Syncing…').disabled).toBe(true);
    expect(button(element, 'Disconnect').disabled).toBe(false);
    finish({ ok: true });
    await settle(fixture);
    expect(button(element, 'Sync Now').disabled).toBe(false);
    expect(api.syncManager).toHaveBeenCalledTimes(1);
  });

  it('Reconcile is disabled with a reason without the capability', async () => {
    const { element } = await render();
    expect(button(element, 'Reconcile').disabled).toBe(true);
    expect(element.querySelector('[data-reconcile-reason]')?.textContent).toContain(RECONCILE_UNAVAILABLE);
  });

  it('Reconcile runs with the capability and shows a refusal', async () => {
    const { fixture, element, api } = await render({ status: status({ capabilities: ['safe-full-sync'] }) });
    api.reconcileManager.mockRejectedValue(new ApiError(409, 'Reconcile needs a newer Manager (WI-129)', null));
    expect(element.querySelector('[data-reconcile-reason]')).toBeNull();
    button(element, 'Reconcile').click();
    await settle(fixture);
    expect(api.reconcileManager).toHaveBeenCalled();
    expect(element.querySelector('[data-action-error]')?.textContent).toContain('Reconcile needs a newer Manager (WI-129)');
  });

  it('refreshes on manager events only', async () => {
    const { fixture, api, events } = await render();
    const before = api.managerStatus.mock.calls.length;
    events.next({ kind: 'watcher', id: null, at: '' });
    await settle(fixture);
    expect(api.managerStatus.mock.calls.length).toBe(before);
    events.next({ kind: 'manager', id: null, at: '' });
    await settle(fixture);
    expect(api.managerStatus.mock.calls.length).toBe(before + 1);
  });
});

describe('ManagerPanel refresh failures', () => {
  // Review S6: one failed status read must not replace the panel until the page reloads.
  it('a failed status refresh keeps the panel and the last good status and reports the error', async () => {
    const { fixture, element, api, events } = await render();
    api.managerStatus.mockRejectedValueOnce(new ApiError(500, 'The service is restarting.', null));
    events.next({ kind: 'manager', id: null, at: '' });
    await settle(fixture);
    expect(element.querySelector('[role="alert"]:not([data-action-error])')).toBeNull();
    expect(element.querySelector('input[name="useDefaultOrigin"]')).toBeTruthy();
    expect(button(element, 'Connect')).toBeTruthy();
    expect(element.querySelector('[data-connection-status]')?.textContent).toContain('Connected');
    expect(element.querySelector('[data-action-error]')?.textContent).toContain('The service is restarting.');
  });

  it('a failed refresh after an action keeps the panel', async () => {
    const { fixture, element, api } = await render();
    api.managerStatus.mockRejectedValueOnce(new ApiError(500, 'The service is restarting.', null));
    button(element, 'Sync Now').click();
    await settle(fixture);
    expect(element.querySelector('input[name="installationName"]')).toBeTruthy();
    expect(element.querySelector('[data-manager-status]')).toBeTruthy();
    expect(element.querySelector('[data-action-error]')?.textContent).toContain('The service is restarting.');
  });

  it('a failed first load shows the error, and a later successful refresh clears it', async () => {
    const events = new Subject<ServiceEvent>();
    const api = {
      managerSettings: vi.fn().mockRejectedValueOnce(new ApiError(500, 'The service is starting.', null)).mockResolvedValue(settings()),
      managerStatus: vi.fn().mockResolvedValue(status()),
    };
    await TestBed.configureTestingModule({
      imports: [ManagerPanelComponent],
      providers: [
        { provide: ApiService, useValue: api },
        { provide: DialogService, useValue: { confirm: vi.fn() } },
        { provide: EventsService, useValue: { messages: events.asObservable() } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(ManagerPanelComponent);
    fixture.detectChanges();
    await settle(fixture);
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('The service is starting.');
    expect(element.querySelector('input[name="useDefaultOrigin"]')).toBeNull();

    events.next({ kind: 'manager', id: null, at: '' });
    await settle(fixture);
    expect(element.textContent).not.toContain('The service is starting.');
    expect(element.querySelector('input[name="useDefaultOrigin"]')).toBeTruthy();
  });
});

describe('ManagerPanel status', () => {
  it('shows the R6 fields, held records with their reason and the redacted error', async () => {
    const { element } = await render();
    const block = element.querySelector('[data-manager-status]') as HTMLElement;
    expect(block).toBeTruthy();
    const text = block.textContent ?? '';
    expect(text).toContain('Connected');
    expect(text).toContain('Not reported by Manager');
    expect(text).toContain('Mac Studio');
    expect(text).toContain('33333333-3333-3333-3333-333333333333');
    expect(text).toContain(DEFAULT_ORIGIN);
    expect(block.querySelector('[data-last-push]')?.textContent?.trim()).not.toBe('Never');
    expect(block.querySelector('[data-last-pull]')?.textContent?.trim()).not.toBe('Never');
    expect(block.querySelector('[data-next-attempt]')?.textContent?.trim()).not.toBe('Not scheduled');
    expect(block.querySelector('[data-pending-directives]')?.textContent).toContain('2');
    expect(text).toContain('Off here, on in Manager');
    const held = block.querySelectorAll('[data-held-record]');
    expect(held.length).toBe(1);
    expect(held[0].textContent).toContain(HELD_REASON);
    expect(held[0].textContent).toContain('Projects');
    expect(held[0].querySelector('[data-held-name]')?.textContent).toContain('Shop');
    expect(block.querySelector('[data-last-error]')?.textContent).toContain('Manager answered 503; retrying.');
  });

  it('flags a custom Manager origin', async () => {
    const { element } = await render({
      status: status({ effectiveOrigin: 'https://other.example', useDefaultOrigin: false, isCustomOrigin: true }),
    });
    expect(element.querySelector('[data-custom-origin]')?.textContent).toContain(CUSTOM_ORIGIN_WARNING);
  });

  it('shows no custom origin warning for the default Manager', async () => {
    const { element } = await render();
    expect(element.querySelector('[data-custom-origin]')).toBeNull();
  });

  it('never shows token-like text', async () => {
    // Review N10: token-shaped values in fields the panel must never show, so this fails if the panel ever dumps them.
    const accessToken = 'eyJhbGciOiJSUzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl';
    const refreshToken = 'def50200a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6';
    const { element } = await render({
      settings: { ...settings(), refreshToken } as ManagerSettings,
      status: { ...status(), accessToken, refreshToken, codeVerifier: refreshToken } as ManagerStatus,
    });
    const text = element.textContent ?? '';
    expect(text).not.toContain(accessToken);
    expect(text).not.toContain(refreshToken);
    expect(text).not.toMatch(/token|verifier|Bearer/i);
  });

  it('counts held records beyond the listed ones', async () => {
    const { element } = await render({ status: status({ heldRecordCount: 75 }) });
    expect(element.querySelector('[data-held-more]')?.textContent).toContain('74 more');
  });

  it('says the service does not support Manager on a 404', async () => {
    const { element } = await render({ notFound: true });
    expect(element.querySelector('[data-panel="manager"]')?.textContent).toContain('This service does not support Manager');
    expect(element.querySelector('input[name="useDefaultOrigin"]')).toBeNull();
    expect(Array.from(element.querySelectorAll('button')).length).toBe(0);
  });
});
