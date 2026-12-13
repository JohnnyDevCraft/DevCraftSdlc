import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { WorkItemDetailComponent } from './work-item-detail.component';
import { ApiError, ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService } from '../../core/events.service';
import { WorkItemDetail } from '../../core/models';
import { FeatureActionsService, availableActions, featureActionLabels } from '../board/feature-actions.service';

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
        features: [{ id: 'f1', name: 'Login API', status: 'Research', branch: null, pullRequestUrl: null, project: 'Api', workingCopy: '/a/api', repoGroup: 'A', running: true }],
      }),
    );

    expect(element.querySelector('[data-running]')?.textContent).toContain('1 Feature agent running');
    expect(element.querySelector('[data-feature-running]')).toBeTruthy();
    expect(element.querySelector('[data-release-copy]')).toBeNull();
  });

  it("shows Local-only label and partial merge roll-up '1 of 2 merged' without all-or-nothing wording", async () => {
    const element = await render(
      item({
        status: 'InProgress',
        features: [
          { id: 'f1', name: 'Solo', status: 'Approval', branch: 'feature/x', pullRequestUrl: null, project: 'Solo', workingCopy: '/a/solo', repoGroup: 'A', running: false, localOnly: true, localMergeStatus: 'Merged' },
          { id: 'f2', name: 'Api', status: 'Approval', branch: 'b', pullRequestUrl: 'https://github.com/o/r/pull/1', project: 'Api', workingCopy: '/a/api', repoGroup: 'A', running: false, localOnly: false, localMergeStatus: 'None' },
        ],
      }),
    );

    const paths = [...element.querySelectorAll('[data-feature-path]')].map((e) => e.textContent?.trim());
    expect(paths).toEqual(['Local-only — no PR', 'PR']);
    expect(element.querySelector('[data-feature-merged]')?.textContent).toContain('Merged');
    const rollUp = element.querySelector('[data-merge-rollup]')?.textContent ?? '';
    expect(rollUp).toContain('1 of 2 merged');
    expect(rollUp.toLowerCase()).not.toMatch(/all or nothing|atomic|all merged/);
  });

  it('shows no merge roll-up when no Feature is local-only', async () => {
    const element = await render(
      item({ features: [{ id: 'f2', name: 'Api', status: 'Approval', branch: 'b', pullRequestUrl: 'https://x/pull/1', project: 'Api', workingCopy: null, repoGroup: null, running: false }] }),
    );

    expect(element.querySelector('[data-merge-rollup]')).toBeNull();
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

type Feature = WorkItemDetail['features'][number];

function feature(extra: Partial<Feature> = {}): Feature {
  return {
    id: 'f1',
    name: 'Login API',
    status: 'Research',
    branch: null,
    pullRequestUrl: null,
    project: 'Api',
    workingCopy: null,
    repoGroup: null,
    ...extra,
  };
}

describe('WorkItemDetail last error and repo groups', () => {
  const failing = { lastError: 'WorkInit failed: boom', lastErrorAt: '2026-12-02T10:00:00.123456', lastErrorDismissed: false };

  async function setup(details: WorkItemDetail[], dismiss: ReturnType<typeof vi.fn> = vi.fn().mockResolvedValue({ ok: true })) {
    const messages = new Subject<{ kind: string; id: string | null; at: string }>();
    const workItem = vi.fn();
    for (const d of details.slice(0, -1)) workItem.mockResolvedValueOnce(d);
    workItem.mockResolvedValue(details[details.length - 1]);
    const api = {
      workItem,
      list: vi.fn().mockResolvedValue([]),
      dismissWorkItemError: dismiss,
    };
    await TestBed.configureTestingModule({
      imports: [WorkItemDetailComponent],
      providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: EventsService, useValue: { messages } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemDetailComponent);
    fixture.componentRef.setInput('id', 'w1');
    const settle = async () => {
      fixture.detectChanges();
      for (let i = 0; i < 3; i++) {
        await new Promise((r) => setTimeout(r));
        fixture.detectChanges();
      }
      await fixture.whenStable();
      fixture.detectChanges();
    };
    await settle();
    return { element: fixture.nativeElement as HTMLElement, api, settle, messages };
  }

  it('shows the last error with an accessible Dismiss button', async () => {
    const { element } = await setup([item(failing)]);

    const alert = element.querySelector('[data-last-error]');
    expect(alert?.getAttribute('role')).toBe('alert');
    const button = alert?.querySelector('button[data-dismiss-error]') as HTMLButtonElement;
    expect(button.getAttribute('aria-label')).toBe('Dismiss last error');
    expect(button.type).toBe('button');
  });

  it('hides a dismissed error', async () => {
    const { element } = await setup([item({ ...failing, lastErrorDismissed: true })]);

    expect(element.querySelector('[data-last-error]')).toBeNull();
  });

  it('keeps the init-failure panel and Rerun Init after a dismissal', async () => {
    const { element } = await setup([
      item({
        ...failing,
        lastErrorDismissed: true,
        waitingForRepoGroup: true,
        initFailure: { runId: 'r1', authRequired: true, interactive: false },
      }),
    ]);

    expect(element.querySelector('[data-last-error]')).toBeNull();
    expect(element.querySelector('[data-init-interactive]')).not.toBeNull();
    expect(element.querySelector('[data-rerun-init]')).not.toBeNull();
  });

  it('dismisses with the shown lastErrorAt and disables the button while pending', async () => {
    let resolve!: (v: unknown) => void;
    const dismiss = vi.fn().mockReturnValue(new Promise((r) => (resolve = r)));
    const { element, api, settle } = await setup([item(failing), item({ ...failing, lastErrorDismissed: true })], dismiss);

    (element.querySelector('[data-dismiss-error]') as HTMLButtonElement).click();
    await settle();

    expect(api.dismissWorkItemError).toHaveBeenCalledWith('w1', '2026-12-02T10:00:00.123456');
    expect((element.querySelector('[data-dismiss-error]') as HTMLButtonElement).disabled).toBe(true);

    resolve({ ok: true });
    await settle();

    expect(api.workItem).toHaveBeenCalledTimes(2);
    expect(element.querySelector('[data-last-error]')).toBeNull();
  });

  it('shows an inline message when the dismiss fails, and a retry succeeds', async () => {
    const dismiss = vi.fn().mockRejectedValueOnce(new ApiError(500, 'The service is unavailable.', null)).mockResolvedValue({ ok: true });
    const { element, settle } = await setup([item(failing), item({ ...failing, lastErrorDismissed: true })], dismiss);

    (element.querySelector('[data-dismiss-error]') as HTMLButtonElement).click();
    await settle();

    expect(element.querySelector('[data-last-error]')).not.toBeNull();
    expect(element.querySelector('[data-dismiss-error-message]')?.textContent).toContain('The service is unavailable.');
    const button = element.querySelector('[data-dismiss-error]') as HTMLButtonElement;
    expect(button.disabled).toBe(false);

    button.click();
    await settle();

    expect(element.querySelector('[data-dismiss-error-message]')).toBeNull();
    expect(element.querySelector('[data-last-error]')).toBeNull();
  });

  it('reloads on a 409 and shows the newer error', async () => {
    const dismiss = vi.fn().mockRejectedValue(new ApiError(409, 'A newer error has been raised. Reload to see it.', null));
    const newer = { lastError: 'WorkInit failed: newer', lastErrorAt: '2026-12-02T11:00:00', lastErrorDismissed: false };
    const { element, api, settle } = await setup([item(failing), item(newer)], dismiss);

    (element.querySelector('[data-dismiss-error]') as HTMLButtonElement).click();
    await settle();

    expect(api.workItem).toHaveBeenCalledTimes(2);
    expect(element.querySelector('[data-last-error]')?.textContent).toContain('WorkInit failed: newer');
  });

  it('keeps a dismissed error hidden on event reloads and shows a new one with the same text', async () => {
    const dismissed = item({ ...failing, lastErrorDismissed: true });
    const again = item({ ...failing, lastErrorAt: '2026-12-02T12:00:00', lastErrorDismissed: false });
    const { element, messages, settle } = await setup([dismissed, dismissed, again]);

    messages.next({ kind: 'workitem', id: 'w1', at: '' });
    await new Promise((r) => setTimeout(r, 350));
    await settle();
    expect(element.querySelector('[data-last-error]')).toBeNull();

    messages.next({ kind: 'workitem', id: 'w1', at: '' });
    await new Promise((r) => setTimeout(r, 350));
    await settle();
    expect(element.querySelector('[data-last-error]')?.textContent).toContain('WorkInit failed: boom');
  });

  function cells(element: HTMLElement): string[] {
    return Array.from(element.querySelectorAll('[data-feature-repo-group]')).map((c) => c.textContent?.trim() ?? '');
  }

  function summaryText(element: HTMLElement): string {
    const entry = element.querySelector('[data-repo-group-summary]');
    return `${entry?.querySelector('dt')?.textContent?.trim()}: ${entry?.querySelector('dd')?.textContent?.trim()}`;
  }

  it('shows one shared group', async () => {
    const { element } = await setup([
      item({ features: [feature({ id: 'f1', repoGroup: 'A', workingCopy: '/a/api' }), feature({ id: 'f2', repoGroup: 'A', workingCopy: '/a/web' })] }),
    ]);

    expect(cells(element)).toEqual(['A', 'A']);
    expect(summaryText(element)).toBe('Repo group: A');
  });

  it('says multiple for different groups', async () => {
    const { element } = await setup([
      item({ features: [feature({ id: 'f1', repoGroup: 'A', workingCopy: '/a/api' }), feature({ id: 'f2', repoGroup: 'B', workingCopy: '/b/web' })] }),
    ]);

    expect(summaryText(element)).toBe('Repo groups: multiple');
  });

  it('says Not assigned when no feature has a group', async () => {
    const { element } = await setup([item({ features: [feature()] })]);

    expect(cells(element)).toEqual(['Not assigned']);
    expect(summaryText(element)).toBe('Repo group: Not assigned');
  });

  it('says Waiting while the Work Item waits for a group', async () => {
    const { element } = await setup([item({ waitingForRepoGroup: true, features: [feature()] })]);

    expect(summaryText(element)).toBe('Repo group: Waiting');
    expect(cells(element)).toEqual(['Waiting']);
    expect(element.querySelector('[data-feature-repo-group] .badge.warn')?.textContent?.trim()).toBe('Waiting');
  });

  it('summarizes only features with a repo when some are unassigned', async () => {
    const { element } = await setup([item({ features: [feature({ id: 'f1', repoGroup: 'A', workingCopy: '/a/api' }), feature({ id: 'f2' })] })]);

    expect(summaryText(element)).toBe('Repo group: A');
    expect(cells(element)).toEqual(['A', 'Not assigned']);
  });

  it('shows Not assigned for a missing branch', async () => {
    const { element } = await setup([item({ features: [feature({ branch: null })] })]);

    expect(element.querySelector('[data-feature-branch]')?.textContent?.trim()).toBe('Not assigned');
  });

  it('spans the empty features row across 7 columns', async () => {
    const { element } = await setup([item({ features: [] })]);

    const headers = element.querySelectorAll('.detail-main table thead th');
    expect(headers.length).toBe(7);
    expect(element.querySelector('.detail-main table tbody td')?.getAttribute('colspan')).toBe('7');
  });

  it('updates the group after a reload', async () => {
    const before = item({ features: [feature()] });
    const after = item({ features: [feature({ repoGroup: 'B', workingCopy: '/b/api', branch: 'feature/login' })] });
    const { element, messages, settle } = await setup([before, after]);

    messages.next({ kind: 'feature', id: 'f1', at: '' });
    await new Promise((r) => setTimeout(r, 350));
    await settle();

    expect(cells(element)).toEqual(['B']);
    expect(summaryText(element)).toBe('Repo group: B');
    expect(element.querySelector('[data-feature-branch]')?.textContent?.trim()).toBe('feature/login');
  });
});


describe('WorkItemDetail Feature row menu', () => {
  const row = {
    id: 'f1',
    name: 'Login API',
    status: 'Blocked' as const,
    branch: 'feature/login',
    pullRequestUrl: null,
    project: 'Api',
    workingCopy: '/a/api',
    repoGroup: 'A',
    running: false,
    isActive: false,
    waitingForOperator: true,
    runRequested: false,
  };

  async function renderMenu(overrides: Partial<typeof row> = {}, features: (typeof row)[] = [{ ...row, ...overrides }]) {
    const api = { workItem: vi.fn().mockResolvedValue(item({ features })), list: vi.fn().mockResolvedValue([]) };
    const actions = { perform: vi.fn().mockResolvedValue(true), release: vi.fn().mockResolvedValue(true) };
    await TestBed.configureTestingModule({
      imports: [WorkItemDetailComponent],
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: api },
        { provide: EventsService, useValue: { messages: new Subject() } },
        { provide: FeatureActionsService, useValue: actions },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(WorkItemDetailComponent);
    fixture.componentRef.setInput('id', 'w1');
    const settle = async () => {
      for (let i = 0; i < 3; i++) {
        await new Promise((r) => setTimeout(r));
        fixture.detectChanges();
      }
      await fixture.whenStable();
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const open = async (index = 0) => {
      (element.querySelectorAll('[data-feature-menu] button[aria-haspopup="menu"]')[index] as HTMLButtonElement).click();
      await settle();
      // the list is portaled into the app-level overlay, so its items are queried from the document (WI-150)
      return Array.from(document.querySelectorAll('[role="menuitem"]')) as HTMLButtonElement[];
    };
    return { element, api, actions, open, settle, component: fixture.componentInstance };
  }

  const renderMenuWith = (overrides: Partial<typeof row>) => renderMenu(overrides);

  it('row menu replaces Release copy and lists the same actions as the details view', async () => {
    const { element, open } = await renderMenu();

    expect(element.querySelector('[data-release-copy]')).toBeNull();
    const labels = (await open()).map((b) => b.textContent?.trim());
    const expected = availableActions({ ...row }).map((a) => featureActionLabels[a]);
    expect(labels).toEqual(expected);
    expect(labels).toContain('Release working copy');
    expect(labels).toContain('Open in VS Code');
  });

  it('Release Copy from the menu confirms, offers Make safe and release, then reloads the Work Item', async () => {
    const { api, actions, open, settle } = await renderMenu();

    (await open()).find((b) => b.textContent?.trim() === 'Release working copy')!.click();
    await settle();

    // The shared action flow runs release: it confirms and offers Make safe and release on a refusal (feature-actions.service).
    expect(actions.perform).toHaveBeenCalledWith('release', expect.objectContaining({ id: 'f1', branch: 'feature/login', workingCopy: '/a/api' }));
    expect(api.workItem).toHaveBeenCalledTimes(2);
  });

  it('a row that is running by either flag offers no Run or Release, as the CLI reads it (PR #16 review nit)', async () => {
    const { component } = await renderMenuWith({ isActive: false, running: true });

    const ids = (component as unknown as { rowMenus: () => Map<string, { id: string }[]> }).rowMenus().get('f1')!.map((i) => i.id);

    expect(ids).not.toContain('release');
    expect(ids).not.toContain('run');
  });

  it('Run from the menu uses existing eligibility and refreshes the row', async () => {
    const { api, actions, open, settle } = await renderMenu();

    (await open()).find((b) => b.textContent?.trim() === 'Run')!.click();
    await settle();

    expect(actions.perform).toHaveBeenCalledWith('run', expect.objectContaining({ id: 'f1', status: 'Blocked' }));
    expect(api.workItem).toHaveBeenCalledTimes(2);
  });

  it('TEST-029 first and last row menus (the last opens with up) dispatch each action once for their own feature', async () => {
    const features = [
      { ...row, id: 'f1', name: 'Login API' },
      { ...row, id: 'f2', name: 'Billing API' },
      { ...row, id: 'f3', name: 'Search API' },
    ];
    const { element, actions, open, settle } = await renderMenu({}, features);
    expect(element.querySelectorAll('[data-feature-menu] dc-action-menu').length).toBe(3);
    for (const [index, id] of [[0, 'f1'], [2, 'f3']] as const) {
      const labels = (await open(index)).map((b) => b.textContent?.trim());
      expect(labels.length).toBeGreaterThan(0);
      document.querySelector('[role="menuitem"]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle();
      for (let i = 0; i < labels.length; i++) {
        const items = await open(index);
        expect(document.querySelectorAll('[role="menu"]').length).toBe(1);
        const before = actions.perform.mock.calls.length;
        items[i].click();
        await settle();
        expect(actions.perform.mock.calls.length, `${labels[i]} on ${id}`).toBe(before + 1);
        expect(actions.perform.mock.calls.at(-1)?.[1]).toEqual(expect.objectContaining({ id }));
        expect(document.querySelector('[role="menu"]')).toBeNull();
      }
    }
  });

  it('layout smoke: row keeps one-line structure and menu cell is right-aligned; feature link still navigates', async () => {
    const { element } = await renderMenu();

    const tr = element.querySelector('tbody tr') as HTMLTableRowElement;
    expect(tr.cells.length).toBe(7);
    const cell = tr.cells[6];
    expect(cell.classList).toContain('cell-actions');
    expect(cell.querySelector('button')?.getAttribute('aria-label')).toBe('Actions for Login API');
    expect(tr.cells[0].querySelector('a')?.getAttribute('href')).toBe('/features/f1');
  });
});
