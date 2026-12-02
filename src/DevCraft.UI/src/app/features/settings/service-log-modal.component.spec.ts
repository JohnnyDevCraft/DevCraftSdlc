import { TestBed } from '@angular/core/testing';
import { ServiceLogModalComponent } from './service-log-modal.component';
import { ApiService } from '../../core/api.service';

const page = {
  total: 2,
  page: 1,
  pageSize: 50,
  items: [
    {
      id: 'e1',
      start: '2026-12-02T09:00:00Z',
      end: '2026-12-02T09:01:00Z',
      level: 'Error',
      category: 'Agent',
      action: 'headless',
      message: 'Claude Code exited with code 127.',
      agent: { shell: '/bin/zsh', command: 'claude -p', workingDirectory: '/w', childPath: '/usr/bin', exitCode: 127, timedOut: false, output: 'zsh: command not found: claude', runLog: '/d/runs/1.log' },
    },
    { id: 'e2', start: '2026-12-02T10:00:00Z', level: 'Information', category: 'Api', action: 'post', message: 'POST /api/people -> 200' },
  ],
};

async function render() {
  const api = {
    serviceLogDates: vi.fn().mockResolvedValue(['2026-12-02', '2026-12-01']),
    serviceLog: vi.fn().mockResolvedValue(page),
  };
  await TestBed.configureTestingModule({
    imports: [ServiceLogModalComponent],
    providers: [{ provide: ApiService, useValue: api }],
  }).compileComponents();
  const fixture = TestBed.createComponent(ServiceLogModalComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

describe('ServiceLogModal', () => {
  it('defaults to the newest date', async () => {
    const { element, api } = await render();
    const select = element.querySelector('select[name="date"]') as HTMLSelectElement;
    expect(select.value).toBe('2026-12-02');
    expect(api.serviceLog).toHaveBeenCalledWith(expect.objectContaining({ date: '2026-12-02', sort: 'start', desc: true, page: 1 }));
    expect(element.querySelectorAll('tbody tr[data-entry]').length).toBe(2);
  });

  it('sends contains and level filters', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      const { fixture, element, api } = await render();
      const level = element.querySelector('select[name="level"]') as HTMLSelectElement;
      level.value = 'Error';
      level.dispatchEvent(new Event('change'));
      const search = element.querySelector('input[name="contains"]') as HTMLInputElement;
      search.value = 'not found';
      search.dispatchEvent(new Event('input'));
      vi.advanceTimersByTime(400);
      await settle(fixture);
      expect(api.serviceLog).toHaveBeenLastCalledWith(expect.objectContaining({ level: 'Error', contains: 'not found', page: 1 }));
    } finally {
      vi.useRealTimers();
    }
  });

  it('sorts by end time, toggling direction', async () => {
    const { fixture, element, api } = await render();
    const endHeader = element.querySelector('button[data-sort="end"]') as HTMLButtonElement;
    endHeader.click();
    await settle(fixture);
    expect(api.serviceLog).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'end', desc: true }));
    endHeader.click();
    await settle(fixture);
    expect(api.serviceLog).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'end', desc: false }));
  });

  it('shows the agent block when an entry is expanded', async () => {
    const { fixture, element } = await render();
    (element.querySelector('tr[data-entry="e1"]') as HTMLElement).click();
    await settle(fixture);
    const detail = element.querySelector('[data-detail="e1"]')!;
    expect(detail.textContent).toContain('command not found: claude');
    expect(detail.textContent).toContain('/usr/bin');
    expect(detail.textContent).toContain('127');
  });
});
