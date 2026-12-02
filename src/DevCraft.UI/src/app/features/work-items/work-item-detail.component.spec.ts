import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { WorkItemDetailComponent } from './work-item-detail.component';
import { ApiError, ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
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

let lastFixture: { detectChanges(): void; whenStable(): Promise<unknown> };
let lastApi: { initInteractive: ReturnType<typeof vi.fn>; workItem: ReturnType<typeof vi.fn> };

async function render(detail: WorkItemDetail) {
  const api = {
    workItem: vi.fn().mockResolvedValue(detail),
    list: vi.fn().mockResolvedValue([{ id: 'p1', name: 'Api' }, { id: 'p2', name: 'Web' }]),
    initInteractive: vi.fn().mockResolvedValue({}),
  };
  lastApi = api;
  await TestBed.configureTestingModule({
    imports: [WorkItemDetailComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages: new Subject() } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(WorkItemDetailComponent);
  lastFixture = fixture;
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
  it('offers Run Init interactively after a sign-in failure', async () => {
    const element = await render(
      item({ lastError: 'WorkInit failed: the tracker needs an interactive sign-in.', initFailure: { runId: 'r1', authRequired: true, interactive: false } }),
    );

    const panel = element.querySelector('[data-init-failure]');
    expect(panel?.textContent).toContain('sign in');
    (element.querySelector('[data-init-interactive]') as HTMLButtonElement).click();
    expect(lastApi.initInteractive).toHaveBeenCalledWith('w1');
  });

  it('hides Run Init interactively while Init runs or when it has not failed', async () => {
    expect((await render(item())).querySelector('[data-init-interactive]')).toBeNull();
    TestBed.resetTestingModule();
    const running = await render(item({ initRunning: true, initFailure: { runId: 'r1', authRequired: false, interactive: false } }));
    expect(running.querySelector('[data-init-interactive]')).toBeNull();
  });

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

  it('shows the Projects panel when the list is empty', async () => {
    const element = await render(item({ status: 'Unapproved' }));

    expect(element.querySelector('[data-projects-panel]')).toBeTruthy();
    expect(element.querySelector('[data-project-links-empty]')).toBeTruthy();
  });

  it('labels Reference Only and added by agent', async () => {
    const element = await render(
      item({
        projects: [
          { projectId: 'p1', name: 'Api', writes: true, addedBy: 'Operator', changedByAgent: false },
          { projectId: 'p2', name: 'Web', writes: false, addedBy: 'Agent', changedByAgent: true },
        ],
      }),
    );

    const web = element.querySelector('[data-project="p2"]')!;
    expect(web.querySelector('[data-link-kind]')?.textContent).toContain('Reference Only');
    expect(web.querySelector('[data-added-by-agent]')).toBeTruthy();
    expect(web.querySelector('[data-changed-by-agent]')).toBeTruthy();
    const api = element.querySelector('[data-project="p1"]')!;
    expect(api.querySelector('[data-link-kind]')?.textContent).toContain('Writes');
    expect(api.querySelector('[data-added-by-agent]')).toBeNull();
  });

  it('disables Mark Ready with no Projects', async () => {
    const element = await render(item({ status: 'Unapproved' }));

    const button = element.querySelector('[data-mark-ready]') as HTMLButtonElement;
    expect(button.disabled).toBe(true);
    expect(element.querySelector('[data-no-projects]')?.textContent).toContain('Link at least one Project');
  });

  it('enables Mark Ready once a Project is linked', async () => {
    const element = await render(item({ status: 'Unapproved', projects: [{ projectId: 'p1', name: 'Api', writes: true }] }));

    expect((element.querySelector('[data-mark-ready]') as HTMLButtonElement).disabled).toBe(false);
  });

  it('locks Project controls while Init runs', async () => {
    const element = await render(item({ initRunning: true, projects: [{ projectId: 'p1', name: 'Api', writes: true }] }));

    expect(element.querySelector('[data-project-links-locked]')?.textContent).toContain('WorkItem Init is running');
    expect(element.querySelector('[data-projects-panel] button')).toBeNull();
  });

  it('asks before downgrading a Writes link with a Feature', async () => {
    const detail = item({ status: 'InProgress', projects: [{ projectId: 'p1', name: 'Api', writes: true }] });
    const api = {
      workItem: vi.fn().mockResolvedValue(detail),
      list: vi.fn().mockResolvedValue([{ id: 'p1', name: 'Api' }]),
      setWorkItemProjectWrites: vi
        .fn()
        .mockRejectedValueOnce(new ApiError(409, null, "This change cancels the open Feature 'Login API'. Continue?"))
        .mockResolvedValueOnce({ ok: true }),
    };
    const dialogs = { confirm: vi.fn().mockResolvedValue(true), error: vi.fn(), info: vi.fn() };
    await TestBed.configureTestingModule({
      imports: [WorkItemDetailComponent],
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: api },
        { provide: DialogService, useValue: dialogs },
        { provide: EventsService, useValue: { messages: new Subject() } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemDetailComponent);
    fixture.componentRef.setInput('id', 'w1');
    for (let i = 0; i < 4; i++) {
      fixture.detectChanges();
      await new Promise((r) => setTimeout(r));
    }
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    (element.querySelector('[data-project="p1"] .link-actions button') as HTMLButtonElement).click();
    for (let i = 0; i < 4; i++) await new Promise((r) => setTimeout(r));

    expect(dialogs.confirm).toHaveBeenCalledWith(expect.stringContaining('Login API'), expect.anything());
    expect(api.setWorkItemProjectWrites).toHaveBeenNthCalledWith(1, 'w1', 'p1', false, false);
    expect(api.setWorkItemProjectWrites).toHaveBeenNthCalledWith(2, 'w1', 'p1', false, true);
  });

  it('renders each wait reason', async () => {
    const element = await render(
      item({
        waitingForRepoGroup: true,
        waitReasons: [
          {
            projectId: 'p1',
            projectName: 'DevCraft',
            groupName: 'repos',
            path: '/r/DevCraft',
            reason: 'Occupied',
            message: 'DevCraft in repos (/r/DevCraft) is held by WI-2 CLI Logo And Tagline (Implementation).',
          },
          { projectId: 'p2', projectName: 'Docs', groupName: 'repos', path: null, reason: 'NoCopyInGroup', message: 'Repo Group repos has no copy of Docs.' },
        ],
      }),
    );

    const reasons = element.querySelectorAll('[data-wait-reasons] li');
    expect(reasons.length).toBe(2);
    expect(reasons[0].textContent).toContain('held by WI-2 CLI Logo And Tagline');
    expect(reasons[1].querySelector('a')?.textContent).toContain('Repo Groups');
    expect(element.querySelector('[data-rerun-init]')).toBeTruthy();
  });

  it('shows the running badge and Running on a Feature row', async () => {
    const element = await render(
      item({
        status: 'InProgress',
        activeRunLabel: '1 Feature agent running',
        features: [{ id: 'f1', name: 'Login API', status: 'Research', branch: null, pullRequestUrl: null, project: 'Api', workingCopy: '/a/api', running: true }],
      }),
    );

    expect(element.querySelector('[data-running]')?.textContent).toContain('1 Feature agent running');
    expect(element.querySelector('[data-feature-running]')).toBeTruthy();
    expect(element.querySelector('[data-release-copy]')).toBeNull();
  });

  it('shows the AI Assistance button in the header', async () => {
    const element = await render(item({}));
    expect(element.querySelector('.page-head [data-ai-assist]')).toBeTruthy();
  });

  it('Refresh reloads the Work Item and shows the new status', async () => {
    const element = await render(item({ status: 'Ready' }));
    lastApi.workItem.mockResolvedValue(item({ status: 'InProgress' }));

    expect(element.textContent).toContain('Ready');

    (element.querySelector('[data-refresh]') as HTMLButtonElement).click();
    for (let i = 0; i < 3; i++) await new Promise((r) => setTimeout(r));
    await lastFixture.whenStable();
    lastFixture.detectChanges();

    expect(lastApi.workItem).toHaveBeenCalledTimes(2);
    expect(element.textContent).toContain('InProgress');
    expect(element.querySelector('[data-refresh]')?.textContent?.trim()).toBe('Refresh');
  });
});
