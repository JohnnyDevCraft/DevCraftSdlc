import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { WorkItemDetailComponent } from './work-item-detail.component';
import { ApiService } from '../../core/api.service';
import { EventsService } from '../../core/events.service';
import { WorkItemDetail } from '../../core/models';

function item(extra: Partial<WorkItemDetail> = {}): WorkItemDetail {
  return {
    id: 'w1',
    number: 7,
    displayNumber: '#7',
    titleId: 'WI-7',
    name: 'Login page',
    system: 'Jira',
    externalId: 'ABC-1',
    externalUrl: 'https://example.atlassian.net/browse/ABC-1',
    status: 'Ready',
    automationLevel: 'None',
    dateCreated: '2026-11-30T10:00:00Z',
    dateCompleted: null,
    lastError: null,
    description: null,
    repoSteps: null,
    acceptanceCriteria: null,
    dossier: '# Imported dossier\n\nThe login button is misaligned.',
    waitingForRepoGroup: false,
    projects: [],
    features: [],
    ...extra,
  };
}

async function render(detail: WorkItemDetail) {
  const api = { workItem: vi.fn().mockResolvedValue(detail) };
  await TestBed.configureTestingModule({
    imports: [WorkItemDetailComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages: new Subject() } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(WorkItemDetailComponent);
  fixture.componentRef.setInput('id', 'w1');
  fixture.detectChanges();
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

describe('WorkItemDetail', () => {
  it('shows the repo group wait notice', async () => {
    const element = await render(item({ waitingForRepoGroup: true }));

    const notice = element.querySelector('[data-repo-group-wait]');
    expect(notice).toBeTruthy();
    expect(notice?.textContent).toContain('Waiting for an available Repo Group');
    expect(notice?.textContent).toContain('base branch with a clean working tree');
    expect(element.querySelector('.markdown h1')?.textContent).toContain('Imported dossier');
  });

  it('hides the repo group wait notice when not waiting', async () => {
    const element = await render(item());
    expect(element.querySelector('[data-repo-group-wait]')).toBeNull();
  });
});
