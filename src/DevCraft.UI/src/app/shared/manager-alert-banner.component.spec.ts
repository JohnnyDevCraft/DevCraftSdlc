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
});
