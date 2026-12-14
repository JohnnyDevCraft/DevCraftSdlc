import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RepoGroupsComponent } from './repo-groups.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';

const scan = {
  groupId: 'g1',
  path: '/src',
  addedRepos: ['api', 'notes'],
  linkedRepos: ['api'],
  createdProjects: ['notes'],
  localOnlyRepos: ['notes'],
  missing: ['old'],
  skipped: ['docs'],
  notes: [],
  added: 2,
  linked: 1,
  projectsCreated: 1,
  localOnly: 1,
  existing: 0,
};

let groups: Record<string, unknown>[] = [];
beforeEach(() => {
  groups = [{ id: 'g1', name: 'Main', path: '/src', forPrs: false, sortOrder: 0, isLocked: false, lockNote: null }];
});
const repos = [
  { id: 'r1', projectId: 'p1', repoGroupId: 'g1', folderName: 'api', missing: false },
  { id: 'r2', projectId: 'p1', repoGroupId: 'g1', folderName: 'old', missing: true },
];

async function render() {
  const api = {
    list: vi.fn((path: string) =>
      Promise.resolve(path === '/api/repo-groups' ? groups : path === '/api/repos' ? repos : [{ id: 'p1', name: 'API' }]),
    ),
    create: vi.fn().mockResolvedValue({ group: groups[0], scan }),
    rescanRepoGroup: vi.fn().mockResolvedValue(scan),
    lockRepoGroup: vi.fn().mockResolvedValue({}),
    unlockRepoGroup: vi.fn().mockResolvedValue({}),
    remove: vi.fn().mockResolvedValue(undefined),
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn(), prompt: vi.fn().mockResolvedValue('release freeze') };
  await TestBed.configureTestingModule({
    imports: [RepoGroupsComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(RepoGroupsComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, dialogs };
}

/** Opens the first group row's menu and returns its item labelled text. */
async function groupMenuItem(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }, element: HTMLElement, text: string): Promise<HTMLButtonElement> {
  const page = element.querySelectorAll('dc-crud-page')[0] as HTMLElement;
  (page.querySelector('tbody button[aria-haspopup="menu"]') as HTMLButtonElement).click();
  await settle(fixture);
  // the list is portaled into the app-level overlay, so its items are queried from the document (WI-150)
  const found = Array.from(document.querySelectorAll('[role="menuitem"]')).find((b) => b.textContent?.trim() === text);
  expect(found, text).toBeTruthy();
  return found as HTMLButtonElement;
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function button(element: HTMLElement, text: string): HTMLButtonElement {
  const found = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === text);
  expect(found, text).toBeTruthy();
  return found as HTMLButtonElement;
}

describe('RepoGroups', () => {
  it('shows the scan report after create', async () => {
    const { fixture, element, api } = await render();
    button(element.querySelector('dc-crud-page') as HTMLElement, 'New').click();
    await settle(fixture);
    const inputs = element.querySelectorAll('dc-crud-page')[0].querySelectorAll('form input');
    (inputs[0] as HTMLInputElement).value = 'Main';
    inputs[0].dispatchEvent(new Event('input'));
    (inputs[1] as HTMLInputElement).value = '/src';
    inputs[1].dispatchEvent(new Event('input'));
    button(element, 'Save').click();
    await settle(fixture);
    expect(api.create).toHaveBeenCalled();
    const report = element.querySelector('[data-scan-report]')!;
    expect(report.textContent).toContain('2 added');
    expect(report.textContent).toContain('notes');
    expect(report.textContent).toContain('old');
  });

  it('rescan action calls the API and shows the report', async () => {
    const { fixture, element, api } = await render();
    (await groupMenuItem(fixture, element, 'Rescan Repos')).click();
    await settle(fixture);
    expect(api.rescanRepoGroup).toHaveBeenCalledWith('g1');
    expect(element.querySelector('[data-scan-report]')?.textContent).toContain('1 linked');
  });

  it('rescan result lists remote updates and conflicts (WI-151 TEST-029)', async () => {
    const { fixture, element, api } = await render();
    api.rescanRepoGroup.mockResolvedValue({
      ...scan,
      remoteUpdates: [{ project: 'ShipSimV2', kind: 'Fill', oldValue: '(blank)', newValue: 'https://github.com/acme/ShipSimV2.git', note: 'ShipSimV2: remote filled.' }],
      remoteConflicts: [{ project: 'Api', kind: 'Conflict', oldValue: 'https://github.com/acme/api.git', newValue: 'https://github.com/acme/api.git', note: 'Api: a different repository.' }],
    });
    (await groupMenuItem(fixture, element, 'Rescan Repos')).click();
    await settle(fixture);
    const report = element.querySelector('[data-scan-report]')!;
    expect(report.querySelector('[data-remote-update]')?.textContent).toContain('ShipSimV2: remote filled.');
    expect(report.querySelector('[data-remote-conflict]')?.textContent).toContain('Api: a different repository.');
  });

  it('rescan result without remote outcomes shows neither section', async () => {
    const { fixture, element } = await render();
    (await groupMenuItem(fixture, element, 'Rescan Repos')).click();
    await settle(fixture);
    const report = element.querySelector('[data-scan-report]')!;
    expect(report.querySelector('[data-remote-update]')).toBeNull();
    expect(report.querySelector('[data-remote-conflict]')).toBeNull();
  });

  it('renders a missing badge on repo rows', async () => {
    const { element } = await render();
    const badges = element.querySelectorAll('.badge[data-missing]');
    expect(badges.length).toBe(1);
    expect(badges[0].closest('tr')?.textContent).toContain('old');
  });

  it('shows the AI Assistance button on repo rows', async () => {
    const { element } = await render();
    const row = element.querySelector('.badge[data-missing]')?.closest('tr');
    expect(row?.querySelector('[data-ai-assist]')).toBeTruthy();
  });
  it('offers Details on a group row and navigates to it', async () => {
    const { fixture, element } = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    (await groupMenuItem(fixture, element, 'Details')).click();

    expect(navigate).toHaveBeenCalledWith(['/repo-groups', 'g1']);
  });

  it('TEST-028 Edit from the group menu opens the edit form for that group, once', async () => {
    const { fixture, element } = await render();
    (await groupMenuItem(fixture, element, 'Edit')).click();
    await settle(fixture);
    const page = element.querySelectorAll('dc-crud-page')[0] as HTMLElement;
    expect(page.querySelectorAll('form.editor').length).toBe(1);
    expect(page.querySelector('form.editor h3')?.textContent).toContain('Edit');
    expect((page.querySelector('form.editor input') as HTMLInputElement).value).toBe('Main');
    expect(document.querySelector('[role="menu"]')).toBeNull();
  });

  it('TEST-028 Delete from the group menu asks for confirmation once, with the menu already closed', async () => {
    const { fixture, element, api, dialogs } = await render();
    let menuOpenAtConfirm: boolean | null = null;
    dialogs.confirm.mockImplementation(() => {
      // the confirm dialog renders in the next change detection; by then the menu must be gone
      fixture.detectChanges();
      menuOpenAtConfirm = document.querySelector('[role="menu"]') !== null;
      return Promise.resolve(true);
    });
    (await groupMenuItem(fixture, element, 'Delete')).click();
    await settle(fixture);
    expect(dialogs.confirm).toHaveBeenCalledTimes(1);
    expect(dialogs.confirm.mock.calls[0][0]).toBe('Delete Main?');
    expect(menuOpenAtConfirm).toBe(false);
    expect(api.remove).toHaveBeenCalledTimes(1);
    expect(api.remove).toHaveBeenCalledWith('/api/repo-groups', 'g1');
  });

  it('group menu holds Details, Rescan Repos, Edit, Delete and Lock; locked group shows Unlock and a Locked badge', async () => {
    const { fixture, element, api, dialogs } = await render();
    const page = element.querySelectorAll('dc-crud-page')[0] as HTMLElement;
    expect(page.querySelector('tbody tr')?.querySelectorAll(':scope > td:last-child > button:not([aria-haspopup])').length).toBe(0);
    (await groupMenuItem(fixture, element, 'Lock Repo Group')).click();
    await settle(fixture);
    const labels = Array.from(document.querySelectorAll('[role="menuitem"]')).map((b) => b.textContent?.trim());
    expect(labels).toEqual([]);
    expect(dialogs.prompt).toHaveBeenCalled();
    expect(api.lockRepoGroup).toHaveBeenCalledWith('g1', 'release freeze');

    TestBed.resetTestingModule();
    groups = [{ id: 'g1', name: 'Main', path: '/src', forPrs: false, sortOrder: 0, isLocked: true, lockNote: 'release freeze' }];
    const locked = await render();
    const lockedPage = locked.element.querySelectorAll('dc-crud-page')[0] as HTMLElement;
    expect(lockedPage.querySelector('tbody tr .badge')?.textContent?.trim()).toBe('Locked');
    (lockedPage.querySelector('tbody button[aria-haspopup="menu"]') as HTMLButtonElement).click();
    await settle(locked.fixture);
    expect(Array.from(document.querySelectorAll('[role="menuitem"]')).map((b) => b.textContent?.trim())).toEqual([
      'Details',
      'Rescan Repos',
      'Edit',
      'Delete',
      'Unlock Repo Group',
    ]);
    (Array.from(document.querySelectorAll('[role="menuitem"]')).at(-1) as HTMLButtonElement).click();
    await settle(locked.fixture);
    expect(locked.dialogs.confirm).toHaveBeenCalled();
    expect(locked.api.unlockRepoGroup).toHaveBeenCalledWith('g1');
  });
});
