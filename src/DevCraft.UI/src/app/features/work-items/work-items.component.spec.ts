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
});
