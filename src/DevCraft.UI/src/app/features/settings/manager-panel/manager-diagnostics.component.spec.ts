import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { ManagerDiagnosticsComponent } from './manager-diagnostics.component';
import { ManagerStatusComponent } from './manager-status.component';
import { ApiService } from '../../../core/api.service';
import { DialogService } from '../../../core/dialog.service';
import { EventsService, ServiceEvent } from '../../../core/events.service';
import { ManagerCompleteness, ManagerHeldItem, ManagerHeldPage, ManagerStatus } from '../../../core/models';

const SHOP = '55555555-5555-5555-5555-555555555555';

function item(sourceId: string, name: string, overrides: Partial<ManagerHeldItem> = {}): ManagerHeldItem {
  return {
    entityType: 'Repos',
    sourceId,
    displayName: name,
    projectId: SHOP,
    projectName: 'Shop',
    reason: 'folder name exceeds 255 characters',
    holdKind: 'Validator',
    holdAttempts: 0,
    nextAttemptAt: null,
    ...overrides,
  };
}

const COMPLETENESS: ManagerCompleteness = {
  types: [{ entityType: 'Projects', projectId: null, name: 'projects', acknowledged: 3, pending: 1, held: 0, excluded: 2 }],
  projects: [{ entityType: null, projectId: SHOP, name: 'Shop', acknowledged: 6, pending: 0, held: 1, excluded: 0 }],
};

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

async function render() {
  const events = new Subject<ServiceEvent>();
  const first: ManagerHeldPage = { items: [item('r1', 'shop-1')], nextCursor: 'c1', total: 2 };
  const second: ManagerHeldPage = { items: [item('r2', 'shop-2')], nextCursor: null, total: 2 };
  const searched: ManagerHeldPage = { items: [item('r2', 'shop-2')], nextCursor: null, total: null };
  const api = {
    managerHeld: vi.fn().mockImplementation((query: { cursor?: string; text?: string }) =>
      Promise.resolve(query.cursor === 'c1' ? second : query.text ? searched : first),
    ),
    managerCompleteness: vi.fn().mockResolvedValue(COMPLETENESS),
    retryManagerHeld: vi.fn().mockResolvedValue({ ok: true, changed: 1 }),
    resendManager: vi.fn().mockResolvedValue({ ok: true, changed: 1 }),
    managerResendCandidates: vi.fn().mockResolvedValue({ available: true, reason: null, candidates: [{ entityType: 'Repos', sourceId: 'r9' }] }),
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), error: vi.fn(), info: vi.fn() };
  await TestBed.configureTestingModule({
    imports: [ManagerDiagnosticsComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
      { provide: EventsService, useValue: { messages: events.asObservable() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(ManagerDiagnosticsComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, dialogs };
}

function statusOf(overrides: Partial<ManagerStatus>): ManagerStatus {
  return {
    status: 'Connected',
    account: null,
    installationName: 'Mac Studio',
    installationKey: 'k',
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
    ...overrides,
  };
}

describe('Manager diagnostics', () => {
  // TEST-109 (WI-151 TASK-106)
  it('shows a partial cycle apart from Connected, and the completeness counts', async () => {
    await TestBed.configureTestingModule({ imports: [ManagerStatusComponent] }).compileComponents();
    const partial = TestBed.createComponent(ManagerStatusComponent);
    partial.componentRef.setInput('status', statusOf({ lastCycleOutcome: 'Partial', lastCycleReason: '1 record is held and was not sent; see the held list.', excludedRecordCount: 4 }));
    partial.detectChanges();
    const el = partial.nativeElement as HTMLElement;
    expect(el.querySelector('[data-connection-status]')?.textContent?.trim()).toBe('Connected');
    const outcome = el.querySelector('[data-cycle-outcome]') as HTMLElement;
    expect(outcome.textContent).toContain('Partial');
    expect(outcome.textContent).toContain('1 record is held');
    expect(outcome.classList).toContain('warn-text');
    expect(el.querySelector('[data-excluded-count]')?.textContent).toContain('4');

    partial.componentRef.setInput('status', statusOf({ lastCycleOutcome: 'Complete', lastCycleReason: null }));
    partial.detectChanges();
    expect(el.querySelector('[data-cycle-outcome]')?.classList).not.toContain('warn-text');
    expect(el.querySelector('[data-cycle-outcome]')?.textContent).toContain('Complete');
    expect(el.querySelector('[data-excluded-count]')).toBeNull();
    TestBed.resetTestingModule();

    const { element } = await render();
    const rows = Array.from(element.querySelectorAll('[data-completeness] tbody tr')).map((r) =>
      Array.from(r.querySelectorAll('td'))
        .map((td) => td.textContent?.trim())
        .join(' '),
    );
    expect(rows).toContain('projects 3 1 0 2');
    expect(rows).toContain('Shop 6 0 1 0');
  });

  // TEST-110 (WI-151 TASK-106)
  it('searches, pages and retries the held list, then refreshes it', async () => {
    const { fixture, element, api, dialogs } = await render();
    expect(element.querySelectorAll('[data-held-item]').length).toBe(1);
    expect(element.querySelector('[data-held-total]')?.textContent).toContain('2');

    (element.querySelector('[data-held-next]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.managerHeld).toHaveBeenLastCalledWith(expect.objectContaining({ cursor: 'c1' }));
    expect(element.querySelector('[data-held-item]')?.textContent).toContain('shop-2');

    const search = element.querySelector('input[name="heldSearch"]') as HTMLInputElement;
    search.value = 'shop-2';
    search.dispatchEvent(new Event('input'));
    (element.querySelector('[data-held-search-go]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.managerHeld).toHaveBeenLastCalledWith(expect.objectContaining({ text: 'shop-2', cursor: undefined }));

    const calls = api.managerHeld.mock.calls.length;
    (element.querySelector('[data-held-retry]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(dialogs.confirm).toHaveBeenCalledOnce();
    expect(api.retryManagerHeld).toHaveBeenCalledExactlyOnceWith({ scope: 'Record', entityType: 'Repos', sourceId: 'r2' });
    expect(api.managerHeld.mock.calls.length).toBeGreaterThan(calls);

    dialogs.confirm.mockResolvedValueOnce(false);
    (element.querySelector('[data-held-retry-all]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.retryManagerHeld).toHaveBeenCalledOnce();
  });

  it('finds and resends the records Manager is missing only after a confirmation', async () => {
    const { fixture, element, api, dialogs } = await render();
    expect(api.managerResendCandidates).not.toHaveBeenCalled();

    (element.querySelector('[data-resend-find]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(element.querySelector('[data-resend-count]')?.textContent).toContain('1');

    (element.querySelector('[data-resend-go]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(dialogs.confirm).toHaveBeenCalledOnce();
    expect(api.resendManager).toHaveBeenCalledExactlyOnceWith({ records: [{ entityType: 'Repos', sourceId: 'r9' }] });
  });

  // Code review S2 (WI-151, iteration 2): cancelling or a failed call must not throw away the candidates, because getting
  // them back means asking Manager again (an ask-first read).
  it('keeps the resend candidates when the operator declines or the resend fails, and clears them only on success', async () => {
    const { fixture, element, api, dialogs } = await render();
    (element.querySelector('[data-resend-find]') as HTMLButtonElement).click();
    await settle(fixture);

    dialogs.confirm.mockResolvedValueOnce(false);
    (element.querySelector('[data-resend-go]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.resendManager).not.toHaveBeenCalled();
    expect(element.querySelector('[data-resend-count]')?.textContent).toContain('1');

    api.resendManager.mockRejectedValueOnce(new Error('Manager is unreachable.'));
    (element.querySelector('[data-resend-go]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.resendManager).toHaveBeenCalledOnce();
    expect(element.querySelector('[data-resend-count]')?.textContent).toContain('1');
    expect(element.textContent).toContain('Manager is unreachable.');

    (element.querySelector('[data-resend-go]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.resendManager).toHaveBeenCalledTimes(2);
    expect(element.querySelector('[data-resend-count]')).toBeNull();
    expect(api.managerResendCandidates).toHaveBeenCalledOnce();
  });
});
