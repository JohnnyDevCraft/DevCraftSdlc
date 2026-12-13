import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { ApiError, ApiService } from '../../../core/api.service';
import { EventsService, ServiceEvent } from '../../../core/events.service';
import { AutoMergePanelComponent } from './auto-merge-panel.component';

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
}

async function render(enabled: boolean | undefined) {
  const events = new Subject<ServiceEvent>();
  const api = {
    settings: vi.fn().mockResolvedValue({ automation: { autoMergeEnabled: enabled } }),
    saveSettings: vi.fn(),
    setAutoMerge: vi.fn().mockResolvedValue({ ok: true }),
  };
  await TestBed.configureTestingModule({
    imports: [AutoMergePanelComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: EventsService, useValue: { messages: events.asObservable() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(AutoMergePanelComponent);
  await settle(fixture);
  const element = fixture.nativeElement as HTMLElement;
  const box = () => element.querySelector('input[name="autoMergeEnabled"]') as HTMLInputElement;
  const set = async (checked: boolean) => {
    box().checked = checked;
    box().dispatchEvent(new Event('change'));
    await settle(fixture);
  };
  return { fixture, element, api, events, box, set };
}

// TEST-113 (WI-145 R2, R6)
describe('AutoMergePanel', () => {
  it('shows the stored value and is off when an older service omits it', async () => {
    expect((await render(true)).box().checked).toBe(true);
    TestBed.resetTestingModule();
    expect((await render(undefined)).box().checked).toBe(false);
  });

  it('saves through its own call, never through the general settings save', async () => {
    const { api, set, box } = await render(false);
    await set(true);
    expect(api.setAutoMerge).toHaveBeenCalledExactlyOnceWith(true);
    expect(api.saveSettings).not.toHaveBeenCalled();
    expect(box().checked).toBe(true);
  });

  it('goes back to the stored value and says why when the save fails', async () => {
    const { api, set, box, element } = await render(false);
    api.setAutoMerge.mockRejectedValueOnce(new ApiError(500, 'The disk is full.', null));
    await set(true);
    expect(box().checked).toBe(false);
    expect(element.querySelector('[data-switch-error]')?.textContent).toContain('The disk is full.');
  });

  it('reads the value again when it changed elsewhere', async () => {
    const { api, events, box, fixture } = await render(false);
    api.settings.mockResolvedValue({ automation: { autoMergeEnabled: true } });
    events.next({ kind: 'settings', id: null, at: '' } as unknown as ServiceEvent);
    await settle(fixture);
    expect(box().checked).toBe(true);
  });
});
