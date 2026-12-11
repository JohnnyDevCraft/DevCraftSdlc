import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { EventsService, ServiceEvent } from '../../core/events.service';
import { RepoGroupDetails } from '../../core/models';
import { RepoGroupDetailComponent } from './repo-group-detail.component';
import { details, holder, row } from './repo-fixtures.spec-helper';

async function render(response: RepoGroupDetails | Error) {
  const api = {
    repoGroupDetails: vi.fn(() => (response instanceof Error ? Promise.reject(response) : Promise.resolve(response))),
    rescanRepoGroup: vi.fn().mockResolvedValue({}),
    repoResetPreview: vi.fn(),
  };
  const messages = new Subject<ServiceEvent>();
  await TestBed.configureTestingModule({
    imports: [RepoGroupDetailComponent],
    providers: [
      provideRouter([]),
      { provide: ApiService, useValue: api },
      { provide: EventsService, useValue: { messages } },
      { provide: DialogService, useValue: { error: vi.fn(), info: vi.fn(), confirm: vi.fn() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(RepoGroupDetailComponent);
  fixture.componentRef.setInput('id', 'g1');
  fixture.detectChanges();
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
  return { fixture, element: fixture.nativeElement as HTMLElement, api, messages };
}

function rows(element: HTMLElement): HTMLElement[] {
  return Array.from(element.querySelectorAll('[data-repo-row]'));
}

describe('RepoGroupDetailComponent', () => {
  it('shows only the repos returned for the routed group', async () => {
    const { element, api } = await render(details([row(), row({ repoId: 'r2', folderName: 'web', projectName: 'Web' })]));

    expect(api.repoGroupDetails).toHaveBeenCalledWith('g1');
    expect(rows(element).map((r) => r.getAttribute('data-repo-row'))).toEqual(['api', 'web']);
    expect(element.querySelector('h1')?.textContent).toContain('Main');
  });

  it("shows the live branch beside the feature's assigned branch", async () => {
    const { element } = await render(
      details([row({ branch: 'operator/hotfix', availability: 'Held', holders: [holder({ branch: 'john/feature/wi-7' })] })]),
    );

    expect(element.querySelector('[data-live-branch]')?.textContent).toContain('operator/hotfix');
    expect(element.querySelector('[data-assigned-branch]')?.textContent).toContain('john/feature/wi-7');
  });

  it('renders idle, held and reference-only holders with distinct badges', async () => {
    const { element } = await render(
      details([
        row({ folderName: 'idle' }),
        row({ repoId: 'r2', folderName: 'held', availability: 'Held', holders: [holder()] }),
        row({ repoId: 'r3', folderName: 'read', availability: 'Reserved', holders: [holder({ kind: 'ReadOnly', featureId: null, featureName: null, branch: null })] }),
      ]),
    );

    const badge = (folder: string) => element.querySelector(`[data-repo-row="${folder}"] [data-availability]`)!;
    expect(badge('idle').textContent?.trim()).toBe('Available');
    expect(badge('held').textContent?.trim()).toBe('Held');
    expect(badge('read').textContent?.trim()).toBe('Reserved (reference only)');
    expect(badge('read').classList).toContain('reserved');
    expect(badge('held').classList).not.toContain('reserved');
  });

  it('flags dirty, missing, detached and cleanup-failed repos', async () => {
    const { element } = await render(
      details([
        row({ folderName: 'dirty', dirty: true, dirtyCount: 2 }),
        row({ repoId: 'r2', folderName: 'gone', missing: true, branch: null }),
        row({ repoId: 'r3', folderName: 'detached', detached: true, branch: null }),
        row({ repoId: 'r4', folderName: 'failed', cleanupStatus: 'Failed', cleanupError: 'main has commits that are not on its upstream', availability: 'Blocked' }),
      ]),
    );

    const flags = (folder: string) => element.querySelector(`[data-repo-row="${folder}"]`)!.textContent ?? '';
    expect(flags('dirty')).toContain('Dirty');
    expect(flags('gone')).toContain('Missing');
    expect(flags('detached')).toContain('Detached');
    expect(flags('failed')).toContain('Cleanup failed');
    expect(flags('failed')).toContain('main has commits that are not on its upstream');
  });

  it('links holders to the feature and work item pages', async () => {
    const { element } = await render(details([row({ availability: 'Held', holders: [holder()] })]));

    const hrefs = Array.from(element.querySelectorAll('[data-holder] a')).map((a) => a.getAttribute('href'));
    expect(hrefs).toContain('/features/f1');
    expect(hrefs).toContain('/work-items/w1');
  });

  it('separates the holder number, name and state with spaces', async () => {
    const { element } = await render(details([row({ availability: 'Held', holders: [holder()] })]));

    const text = element.querySelector('[data-holder]')!.textContent!.replace(/\s+/g, ' ').trim();
    expect(text).toMatch(/^WI-7 Login API \(/);
  });

  it('shows the empty state', async () => {
    const { element } = await render(details([]));

    expect(element.querySelector('[data-empty]')?.textContent).toContain('No repos in this group');
    expect(element.querySelector('[data-empty] button')?.textContent).toContain('Rescan Repos');
  });

  it('shows the error state when the request fails', async () => {
    const { element } = await render(new Error('Service unavailable'));

    expect(element.querySelector('[data-load-error]')?.textContent).toContain('Service unavailable');
    expect(element.querySelector('[data-load-error] button')?.textContent).toContain('Retry');
  });

  it('shows a per-row error', async () => {
    const { element } = await render(details([row(), row({ repoId: 'r2', folderName: 'broken', error: 'fatal: not a git repository' })]));

    expect(element.querySelector('[data-repo-row="broken"] [data-row-error]')?.textContent).toContain('not a git repository');
    expect(element.querySelector('[data-repo-row="api"] [data-row-error]')).toBeNull();
  });

  it('opens the repo dialog when a repo is selected', async () => {
    const { element, fixture } = await render(details([row()]));

    (element.querySelector('[data-repo-row="api"] [data-open-repo]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(element.querySelector('dc-repo-detail-dialog [role="dialog"]')?.textContent).toContain('/src/api');
  });

  it('keeps the open dialog on the fresh row after a reload', async () => {
    const { element, fixture, api } = await render(details([row({ cleanupStatus: 'Failed', cleanupError: 'diverged' })]));
    (element.querySelector('[data-repo-row="api"] [data-open-repo]') as HTMLButtonElement).click();
    fixture.detectChanges();
    api.repoGroupDetails.mockResolvedValue(details([row({ cleanupStatus: 'None', cleanupError: null })]));

    await fixture.componentInstance.load();
    fixture.detectChanges();

    const dialog = element.querySelector('dc-repo-detail-dialog [role="dialog"]')!.textContent!;
    expect(dialog).not.toContain('diverged');
    expect(element.querySelector('dc-repo-detail-dialog [data-retry]')).toBeNull();
  });

  it('reloads when a repo or feature event arrives', async () => {
    const { api, messages } = await render(details([row()]));

    messages.next({ kind: 'repo', id: 'r1', at: '' });
    await new Promise((r) => setTimeout(r, 300));

    expect(api.repoGroupDetails).toHaveBeenCalledTimes(2);
  });
});

describe('RepoGroupDetailComponent lock', () => {
  it('lock indicator, note and holder shown separately from copy availability', async () => {
    const held = row({ availability: 'Held', holders: [holder()] });
    const { element } = await render({ ...details([held]), locked: true, lockedAt: '2026-12-11T09:00:00Z', lockNote: 'release freeze', lockLabel: 'Locked (in use by WI-7)' });

    const lock = element.querySelector('[data-lock]') as HTMLElement;
    expect(lock.textContent).toContain('Locked (in use by WI-7)');
    expect(lock.textContent).toContain('release freeze');
    expect(lock.closest('[data-repo-row]')).toBeNull();
    expect(element.querySelector('[data-availability]')?.textContent?.trim()).toBe('Held');
  });

  it('shows no lock indicator for an unlocked group', async () => {
    const { element } = await render(details([row()]));

    expect(element.querySelector('[data-lock]')).toBeNull();
  });
});
