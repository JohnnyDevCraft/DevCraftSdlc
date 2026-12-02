import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { WorkItemsComponent } from './work-items.component';
import { ApiService } from '../../core/api.service';
import { EventsService, ServiceEvent } from '../../core/events.service';
import { WorkItemSummary } from '../../core/models';

function summary(extra: Partial<WorkItemSummary> = {}): WorkItemSummary {
  return {
    id: 'w1',
    number: 124,
    displayNumber: 'WI-124',
    titleId: 'WI-124',
    name: 'Agent setup',
    system: 'AdHoc',
    externalId: null,
    externalUrl: null,
    status: 'Ready',
    automationLevel: 'Full',
    dateCreated: '2026-12-01T10:00:00Z',
    dateCompleted: null,
    lastError: null,
    featureCount: 0,
    ...extra,
  };
}

describe('WorkItems', () => {
  it('shows the running badge and refreshes on tick', async () => {
    const messages = new Subject<ServiceEvent>();
    const api = {
      workItems: vi
        .fn()
        .mockResolvedValueOnce([summary({ activeRunCount: 1, activeRunLabel: 'WorkItem Init running' })])
        .mockResolvedValue([summary()]),
    };
    await TestBed.configureTestingModule({
      imports: [WorkItemsComponent],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemsComponent);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('[data-running]')?.textContent).toContain('WorkItem Init running');

    messages.next({ kind: 'tick', id: null, at: new Date().toISOString() });
    await new Promise((r) => setTimeout(r, 400));
    fixture.detectChanges();

    expect(api.workItems).toHaveBeenCalledTimes(2);
    expect(element.querySelector('[data-running]')).toBeNull();
  });

  it('shows the AI Assistance button on each row', async () => {
    const api = { workItems: vi.fn().mockResolvedValue([summary()]) };
    await TestBed.configureTestingModule({
      imports: [WorkItemsComponent],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages: new Subject<ServiceEvent>() } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemsComponent);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr [data-ai-assist]').length).toBe(1);
  });

  it('Refresh reloads the list and shows the new status', async () => {
    const api = { workItems: vi.fn().mockResolvedValueOnce([summary({ status: 'Ready' })]).mockResolvedValue([summary({ status: 'InProgress' })]) };
    await TestBed.configureTestingModule({
      imports: [WorkItemsComponent],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages: new Subject<ServiceEvent>() } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemsComponent);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('tbody')?.textContent).toContain('Ready');

    (element.querySelector('[data-refresh]') as HTMLButtonElement).click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(api.workItems).toHaveBeenCalledTimes(2);
    expect(element.querySelector('tbody')?.textContent).toContain('InProgress');
  });

  async function render(items: WorkItemSummary[]) {
    const api = { workItems: vi.fn().mockResolvedValue(items) };
    await TestBed.configureTestingModule({
      imports: [WorkItemsComponent],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages: new Subject<ServiceEvent>() } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemsComponent);
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('has no Last error column', async () => {
    const element = await render([summary({ lastError: 'x'.repeat(500) })]);

    const headers = Array.from(element.querySelectorAll('thead th')).map((th) => th.textContent?.trim());
    expect(headers).not.toContain('Last error');
    expect(headers.length).toBe(8);
  });

  it('does not render the error text anywhere', async () => {
    const element = await render([summary({ lastError: 'boom-'.repeat(100) })]);

    expect(element.textContent).not.toContain('boom-boom');
    expect(element.querySelector('.error-text.small')).toBeNull();
  });

  it('spans the empty row across all 8 columns', async () => {
    const element = await render([]);

    expect(element.querySelector('tbody td')?.getAttribute('colspan')).toBe('8');
  });

  it('keeps the Number column compact', async () => {
    const element = await render([summary()]);

    const th = element.querySelector('thead th') as HTMLElement;
    const td = element.querySelector('tbody td') as HTMLElement;
    expect(th.classList).toContain('nowrap');
    expect(th.classList).toContain('shrink');
    expect(td.classList).toContain('nowrap');
    expect(td.classList).toContain('shrink');
  });

  it('links Number and Name to the work item detail', async () => {
    const element = await render([summary()]);

    const links = Array.from(element.querySelectorAll('tbody tr a')).map((a) => a.getAttribute('href'));
    expect(links.filter((href) => href === '/work-items/w1').length).toBe(2);
  });

  it('gives the free width to Name: every other column shrinks to its content', async () => {
    const element = await render([summary()]);

    const headers = Array.from(element.querySelectorAll('thead th'));
    const shrinking = headers.filter((th) => th.classList.contains('shrink')).map((th) => th.textContent?.trim());
    expect(shrinking.length).toBe(7);
    expect(shrinking).not.toContain('Name');
  });
});

