import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { ManagerAlertBannerComponent } from './manager-alert-banner.component';
import { ApiService } from '../core/api.service';
import { EventsService, ServiceEvent } from '../core/events.service';
import { ManagerStatus } from '../core/models';

/** PR #8 review 2 (code review item 3, security finding 1): custom origin and remote directives are shown on every page. */
function status(over: Partial<ManagerStatus> = {}): ManagerStatus {
  return {
    status: 'Connected',
    account: null,
    installationName: 'Mac',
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
    ...over,
  };
}

async function render(read: () => Promise<ManagerStatus>) {
  const messages = new Subject<ServiceEvent>();
  const managerStatus = vi.fn(read);
  TestBed.configureTestingModule({
    imports: [ManagerAlertBannerComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: { managerStatus } },
      { provide: EventsService, useValue: { messages: messages.asObservable() } },
    ],
  });
  const fixture = TestBed.createComponent(ManagerAlertBannerComponent);
  await fixture.componentInstance.refresh();
  fixture.detectChanges();
  const element = fixture.nativeElement as HTMLElement;
  return { fixture, messages, managerStatus, element };
}

describe('ManagerAlertBanner', () => {
  it('stays hidden for the default origin with directives off', async () => {
    const { element } = await render(async () => status());
    expect(element.querySelector('.manager-alert')).toBeNull();
  });

  it('names a custom origin', async () => {
    const { element } = await render(async () => status({ isCustomOrigin: true, useDefaultOrigin: false, effectiveOrigin: 'https://evil.example.com' }));
    const banner = element.querySelector('.manager-alert')!;
    expect(banner.getAttribute('role')).toBe('alert');
    expect(banner.textContent).toContain('https://evil.example.com');
    expect(banner.textContent).toContain('not the default DevCraft Manager');
  });

  it('shows remote directives that are on', async () => {
    const { element } = await render(async () => status({ directivesEnabled: true }));
    expect(element.querySelector('.manager-alert')!.textContent).toContain('Remote directives are on');
  });

  it('refreshes on the Manager events', async () => {
    let current = status();
    const { fixture, messages, managerStatus, element } = await render(async () => current);
    current = status({ directivesEnabled: true });
    const before = managerStatus.mock.calls.length;

    messages.next({ kind: 'manager-directives-enabled', id: null, at: '' });
    messages.next({ kind: 'feature', id: null, at: '' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(managerStatus.mock.calls.length - before).toBe(1);
    expect(element.querySelector('.manager-alert')!.textContent).toContain('Remote directives are on');
  });

  it('shows nothing when the status cannot be read', async () => {
    const { element } = await render(() => Promise.reject(new Error('404')));
    expect(element.querySelector('.manager-alert')).toBeNull();
  });

  // PR #8 review 3, nit N2: refreshes may overlap, and a failed read must not hide a warning already shown.
  it('ignores a response that started before a newer one', async () => {
    let resolveOld!: (s: ManagerStatus) => void;
    // The constructor and render() each read once before the two overlapping refreshes.
    const reads: (() => Promise<ManagerStatus>)[] = [
      async () => status(),
      async () => status(),
      () => new Promise<ManagerStatus>((resolve) => (resolveOld = resolve)),
      async () => status({ directivesEnabled: true }),
    ];
    const { fixture, element } = await render(() => reads.shift()!());

    const older = fixture.componentInstance.refresh();
    await fixture.componentInstance.refresh();
    resolveOld(status());
    await older;
    fixture.detectChanges();

    expect(element.querySelector('.manager-alert')!.textContent).toContain('Remote directives are on');
  });

  it('keeps the last warning when a later read fails', async () => {
    let fail = false;
    const { fixture, element } = await render(() => (fail ? Promise.reject(new Error('down')) : Promise.resolve(status({ directivesEnabled: true }))));

    fail = true;
    await fixture.componentInstance.refresh();
    fixture.detectChanges();

    expect(element.querySelector('.manager-alert')!.textContent).toContain('Remote directives are on');
  });
});
