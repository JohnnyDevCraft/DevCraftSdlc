import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { SituationalComponent } from './situational.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService, ServiceEvent } from '../../core/events.service';

async function render(scale = 'weeks') {
  const events = new Subject<ServiceEvent>();
  const api = {
    list: vi.fn().mockResolvedValue([]),
    create: vi.fn().mockResolvedValue({ id: 'e1' }),
    settings: vi.fn().mockResolvedValue({ situation: { enabled: true, scale } }),
    summarize: vi.fn().mockResolvedValue({ runId: 'r1', level: 'Weekly', sources: 3 }),
    get: vi.fn().mockResolvedValue({ id: 'r1', endedAt: null, outcome: null }),
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn() };
  await TestBed.configureTestingModule({
    imports: [SituationalComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
      { provide: EventsService, useValue: { messages: events.asObservable() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(SituationalComponent);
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

function button(root: Element, text: string): HTMLButtonElement {
  const found = Array.from(root.querySelectorAll('button')).find((b) => b.textContent?.trim() === text);
  expect(found, text).toBeTruthy();
  return found as HTMLButtonElement;
}

async function openTab(fixture: Parameters<typeof settle>[0], element: HTMLElement, name: string) {
  button(element, name).click();
  await settle(fixture);
}

describe('Situational', () => {
  it('defaults a new log entry date to now', async () => {
    const { fixture, element } = await render();
    await openTab(fixture, element, 'Log entries');
    button(element, 'New').click();
    await settle(fixture);
    const input = element.querySelector('form input[type="datetime-local"]') as HTMLInputElement;
    expect(input).toBeTruthy();
    const value = new Date(input.value).getTime();
    expect(Math.abs(Date.now() - value)).toBeLessThan(2 * 60 * 1000);
  });

  it('saves logDate as a UTC ISO string', async () => {
    const { fixture, element, api } = await render();
    await openTab(fixture, element, 'Log entries');
    button(element, 'New').click();
    await settle(fixture);
    const input = element.querySelector('form input[type="datetime-local"]') as HTMLInputElement;
    input.value = '2026-03-04T05:06';
    input.dispatchEvent(new Event('input'));
    const contents = element.querySelector('form textarea') as HTMLTextAreaElement;
    contents.value = 'Met the team';
    contents.dispatchEvent(new Event('input'));
    await settle(fixture);
    button(element, 'Save').click();
    await settle(fixture);
    const body = api.create.mock.calls[0][1] as Record<string, string>;
    expect(body['logDate']).toBe(new Date('2026-03-04T05:06').toISOString());
    expect(body['logDate'].endsWith('Z')).toBe(true);
  });

  it('shows summarize buttons that follow the weeks scale', async () => {
    const { fixture, element } = await render('weeks');
    await openTab(fixture, element, 'Summaries');
    const labels = Array.from(element.querySelectorAll('[data-summarize]')).map((b) => b.getAttribute('data-summarize'));
    expect(labels).toEqual(['Weekly', 'Month', 'Quarterly', 'Annually']);
  });

  it('shows summarize buttons that follow the sprint scale, and starts a run', async () => {
    const { fixture, element, api } = await render('sprint');
    await openTab(fixture, element, 'Summaries');
    const labels = Array.from(element.querySelectorAll('[data-summarize]')).map((b) => b.getAttribute('data-summarize'));
    expect(labels).toEqual(['Sprint', 'Quarterly', 'Annually']);
    (element.querySelector('[data-summarize="Sprint"]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(api.summarize).toHaveBeenCalledWith('Sprint');
    expect(element.querySelector('[data-summary-status]')?.textContent).toContain('running');
  });

  it('reports when there is nothing to summarize', async () => {
    const { fixture, element, api, dialogs } = await render();
    api.summarize.mockResolvedValue({ nothing: true, level: 'Weekly' });
    await openTab(fixture, element, 'Summaries');
    (element.querySelector('[data-summarize="Weekly"]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(dialogs.info).toHaveBeenCalledWith(expect.stringContaining('Nothing to summarize'));
  });

  it('shows Legacy (v1) for marked entries', async () => {
    const { fixture, element, api } = await render();
    api.list.mockImplementation((endpoint: string) =>
      Promise.resolve(
        endpoint === '/api/sa-log'
          ? [
              { id: 'a', logDate: '2026-01-01T00:00:00Z', contextType: 'General', contents: 'rolled', summaryId: 's1', legacySummarized: false },
              { id: 'b', logDate: '2026-01-02T00:00:00Z', contextType: 'General', contents: 'legacy', summaryId: null, legacySummarized: true },
              { id: 'c', logDate: '2026-01-03T00:00:00Z', contextType: 'General', contents: 'open', summaryId: null, legacySummarized: false },
            ]
          : [],
      ),
    );
    await openTab(fixture, element, 'Log entries');
    const rows = Array.from(element.querySelectorAll('tbody tr')).map((r) => r.textContent ?? '');
    expect(rows.find((r) => r.includes('rolled'))).toContain('Yes');
    expect(rows.find((r) => r.includes('legacy'))).toContain('Legacy (v1)');
    const open = rows.find((r) => r.includes('open'))!;
    expect(open).not.toContain('Yes');
    expect(open).not.toContain('Legacy (v1)');
  });

  it('shows Rolled up column for summaries', async () => {
    const { fixture, element, api } = await render();
    api.list.mockImplementation((endpoint: string) =>
      Promise.resolve(
        endpoint === '/api/summaries'
          ? [
              { id: 'a', dateCreated: '2026-01-01T00:00:00Z', summaryType: 'Weekly', contents: 'rolled', summaryId: 's1', legacySummarized: false },
              { id: 'b', dateCreated: '2026-01-02T00:00:00Z', summaryType: 'Weekly', contents: 'legacy', summaryId: null, legacySummarized: true },
              { id: 'c', dateCreated: '2026-01-03T00:00:00Z', summaryType: 'Weekly', contents: 'open', summaryId: null, legacySummarized: false },
            ]
          : [],
      ),
    );
    await openTab(fixture, element, 'Summaries');
    const headers = Array.from(element.querySelectorAll('thead th')).map((h) => h.textContent?.trim());
    expect(headers).toContain('Rolled up');
    const rows = Array.from(element.querySelectorAll('tbody tr')).map((r) => r.textContent ?? '');
    expect(rows.find((r) => r.includes('rolled'))).toContain('Yes');
    expect(rows.find((r) => r.includes('legacy'))).toContain('Legacy (v1)');
    const open = rows.find((r) => r.includes('open'))!;
    expect(open).not.toContain('Yes');
    expect(open).not.toContain('Legacy (v1)');
  });

  it('nothing-to-summarize text reworded', async () => {
    const { fixture, element, api, dialogs } = await render();
    api.summarize.mockResolvedValue({ nothing: true, level: 'Month' });
    await openTab(fixture, element, 'Summaries');
    (element.querySelector('[data-summarize="Month"]') as HTMLButtonElement).click();
    await settle(fixture);
    const text = dialogs.info.mock.calls[0][0] as string;
    expect(text).toContain('Nothing to summarize');
    expect(text).toContain('no unsummarized Weekly summaries');
    expect(text).toContain('Legacy (v1)');
    expect(text).toContain('never summarized again');
  });

  it('shows the whole-area AI Assistance button in the header', async () => {
    const { element } = await render();
    expect(element.querySelector('.page-head [data-ai-assist]')).toBeTruthy();
  });
});
