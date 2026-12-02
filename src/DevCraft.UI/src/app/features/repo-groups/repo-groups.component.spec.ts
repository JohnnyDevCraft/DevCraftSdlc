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

const groups = [{ id: 'g1', name: 'Main', path: '/src', forPrs: false, sortOrder: 0 }];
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
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn() };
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
    button(element, 'Rescan Repos').click();
    await settle(fixture);
    expect(api.rescanRepoGroup).toHaveBeenCalledWith('g1');
    expect(element.querySelector('[data-scan-report]')?.textContent).toContain('1 linked');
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
    const { element } = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    button(element.querySelectorAll('dc-crud-page')[0] as HTMLElement, 'Details').click();

    expect(navigate).toHaveBeenCalledWith(['/repo-groups', 'g1']);
  });
});
