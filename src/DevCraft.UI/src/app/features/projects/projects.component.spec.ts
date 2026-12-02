import { TestBed } from '@angular/core/testing';
import { ProjectsComponent } from './projects.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';

const importResult = {
  profileFolder: '/Users/someone/.DevCraft',
  projectsAdded: 3,
  groupsAdded: 2,
  reposAdded: 4,
  featuresAdded: 6,
  featuresSkipped: 1,
  workItemsAdded: 6,
  documentsAdded: 12,
  attachmentsAdded: 5,
  binaryFilesSkipped: 2,
  notes: ['Project Legacy has no repositories.'],
  errors: ['feature-x: spec.md could not be read'],
};

async function render() {
  const api = {
    list: vi.fn().mockImplementation((path: string) => Promise.resolve(path === '/api/projects' ? [{ id: 'p1', name: 'Core', remoteRepoUrl: null }] : [])),
    libraryPath: (kind: string) => `/api/library/${kind}`,
    importProjectsV1: vi.fn().mockResolvedValue(importResult),
  };
  const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn() };
  await TestBed.configureTestingModule({
    imports: [ProjectsComponent],
    providers: [
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(ProjectsComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, dialogs };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function importButton(element: HTMLElement): HTMLButtonElement | undefined {
  return Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Import projects from DevCraft 1.x');
}

describe('Projects', () => {
  it('imports projects from DevCraft 1.x after confirmation and shows the result', async () => {
    const { fixture, element, api, dialogs } = await render();
    const listCalls = api.list.mock.calls.filter((c) => c[0] === '/api/projects').length;

    const action = importButton(element);
    expect(action).toBeTruthy();
    action!.click();
    await settle(fixture);

    expect(dialogs.confirm).toHaveBeenCalledTimes(1);
    const message = String(dialogs.confirm.mock.calls[0][0]);
    expect(message).toContain('Work Item');
    expect(message).toContain('skipped');
    expect(api.importProjectsV1).toHaveBeenCalledTimes(1);

    const panel = element.querySelector('[data-panel="v1-project-import"]') as HTMLElement;
    expect(panel).toBeTruthy();
    expect(panel.textContent).toContain('/Users/someone/.DevCraft');
    expect(panel.querySelector('[data-count="projectsAdded"]')?.textContent).toContain('3');
    expect(panel.querySelector('[data-count="featuresSkipped"]')?.textContent).toContain('1');
    expect(panel.querySelector('[data-count="attachmentsAdded"]')?.textContent).toContain('5');
    expect(panel.querySelector('[data-count="binaryFilesSkipped"]')?.textContent).toContain('2');
    expect(panel.textContent).toContain('Project Legacy has no repositories.');
    const error = panel.querySelector('.error-text');
    expect(error?.textContent).toContain('feature-x: spec.md could not be read');

    expect(api.list.mock.calls.filter((c) => c[0] === '/api/projects').length).toBe(listCalls + 1);
  });

  it('does not import when the confirmation is declined', async () => {
    const { fixture, element, api, dialogs } = await render();
    dialogs.confirm.mockResolvedValue(false);

    importButton(element)!.click();
    await settle(fixture);

    expect(api.importProjectsV1).not.toHaveBeenCalled();
    expect(element.querySelector('[data-panel="v1-project-import"]')).toBeNull();
  });

  it('disables the action and shows progress while importing', async () => {
    const { fixture, element, api } = await render();
    let finish!: (value: unknown) => void;
    api.importProjectsV1.mockReturnValue(new Promise((r) => (finish = r)));

    importButton(element)!.click();
    await settle(fixture);

    expect(importButton(element)!.disabled).toBe(true);
    expect(element.textContent).toContain('Importing');

    finish(importResult);
    await settle(fixture);
    expect(importButton(element)!.disabled).toBe(false);
  });

  it('shows the AI Assistance button on the project detail', async () => {
    const { fixture, element } = await render();
    expect(element.querySelector('[data-ai-assist]')).toBeNull();
    (element.querySelector('.list-item') as HTMLButtonElement).click();
    await settle(fixture);
    expect(element.querySelector('form h2 [data-ai-assist]')).toBeTruthy();
  });
});
