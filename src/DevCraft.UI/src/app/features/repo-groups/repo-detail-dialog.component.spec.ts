import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiError, ApiService } from '../../core/api.service';
import { RepoDetailRow, RepoResetPreview } from '../../core/models';
import { RepoDetailDialogComponent } from './repo-detail-dialog.component';
import { holder, preview, row } from './repo-fixtures.spec-helper';

async function render(value: RepoDetailRow, previewValue: RepoResetPreview = preview(), reset: () => Promise<unknown> = () => Promise.resolve({ ok: true })) {
  const api = {
    repoResetPreview: vi.fn().mockResolvedValue(previewValue),
    resetRepo: vi.fn(reset),
    retryRepoCleanup: vi.fn().mockResolvedValue({ ok: true }),
  };
  await TestBed.configureTestingModule({
    imports: [RepoDetailDialogComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }],
  }).compileComponents();
  const fixture = TestBed.createComponent(RepoDetailDialogComponent);
  fixture.componentRef.setInput('row', value);
  const closed = vi.fn();
  fixture.componentInstance.closed.subscribe(closed);
  fixture.detectChanges();
  await fixture.whenStable();
  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    }
  };
  const click = async (selector: string) => {
    (fixture.nativeElement.querySelector(selector) as HTMLButtonElement).click();
    await settle();
  };
  return { fixture, element: fixture.nativeElement as HTMLElement, api, click, closed };
}

describe('RepoDetailDialogComponent', () => {
  it('shows live state, holders and cleanup status', async () => {
    const { element } = await render(
      row({ branch: 'operator/hotfix', availability: 'Held', cleanupStatus: 'Pending', holders: [holder({ featureName: 'Login API' })] }),
    );

    const text = element.querySelector('[role="dialog"]')!.textContent!;
    expect(text).toContain('/src/api');
    expect(text).toContain('operator/hotfix');
    expect(text).toContain('Login API');
    expect(text).toContain('Pending');
  });

  it('Reset loads the preview and lists affected features and pending changes', async () => {
    const { element, api, click } = await render(row(), preview({ dirtyCount: 0, unpushedCount: 0 }));

    await click('[data-reset]');

    expect(api.repoResetPreview).toHaveBeenCalledWith('r1');
    expect(api.resetRepo).not.toHaveBeenCalled();
    const confirmation = element.querySelector('[data-reset-confirm]')!.textContent!;
    expect(confirmation).toContain('Login API (WI-7, Implementation)');
    expect(confirmation).toContain('No uncommitted changes');
  });

  it('Reset is disabled and recovery steps shown when the preview has blockers', async () => {
    const { element, api, click } = await render(
      row(),
      preview({ dirtyCount: 2, blockers: ['/src/api has 2 uncommitted change(s); use Make safe and release on Login API, then Reset.'] }),
    );

    await click('[data-reset]');

    expect((element.querySelector('[data-confirm-reset]') as HTMLButtonElement).disabled).toBe(true);
    expect(element.querySelector('[data-blockers]')?.textContent).toContain('use Make safe and release');
    expect(api.resetRepo).not.toHaveBeenCalled();
  });

  it('confirmed Reset posts confirmed:true and reports success', async () => {
    const { element, api, click } = await render(row());

    await click('[data-reset]');
    await click('[data-confirm-reset]');

    expect(api.resetRepo).toHaveBeenCalledWith('r1', true, ['f1']);
    expect(element.querySelector('[data-result]')?.textContent).toContain('back on main');
  });

  it('confirmed Reset sends no holders when the preview listed none', async () => {
    const { api, click } = await render(row(), preview({ holders: [holder({ kind: 'ReadOnly', featureId: null })], effects: [] }));

    await click('[data-reset]');
    await click('[data-confirm-reset]');

    expect(api.resetRepo).toHaveBeenCalledWith('r1', true, []);
  });

  it('when the holders changed since the preview, reloads it and asks again', async () => {
    const warning = 'The Features holding /src/api changed since the preview. Reset /src/api to main? Billing (WI-9, Research): release the copy.';
    const { element, api, click } = await render(row(), preview({ holders: [], effects: [] }), () => Promise.reject(new ApiError(409, null, warning)));
    api.repoResetPreview
      .mockResolvedValueOnce(preview({ holders: [], effects: [] }))
      .mockResolvedValueOnce(preview({ holders: [holder({ featureId: 'f9', featureName: 'Billing' })], effects: ['Billing (WI-9, Research): release the copy.'] }));

    await click('[data-reset]');
    await click('[data-confirm-reset]');

    expect(api.repoResetPreview).toHaveBeenCalledTimes(2);
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('changed since the preview');
    expect(element.querySelector('[data-reset-confirm]')?.textContent).toContain('Billing (WI-9, Research)');
    expect(element.querySelector('[data-result]')).toBeNull();
  });

  it('tells the group view to reload after Reset or Retry, so the dialog shows fresh state', async () => {
    const { fixture, click } = await render(row({ cleanupStatus: 'Failed', cleanupError: 'diverged' }));
    const changed = vi.fn();
    fixture.componentInstance.changed.subscribe(changed);

    await click('[data-retry]');
    expect(changed).toHaveBeenCalledTimes(1);

    await click('[data-reset]');
    await click('[data-confirm-reset]');
    expect(changed).toHaveBeenCalledTimes(2);
  });

  it('shows a pull failure returned by the server', async () => {
    const failure = 'git pull --ff-only failed in /src/api: could not read from remote. Check the network and Git credentials, then Retry.';
    const { element, click } = await render(row(), preview(), () => Promise.reject(new ApiError(409, failure, null)));

    await click('[data-reset]');
    await click('[data-confirm-reset]');

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('git pull --ff-only failed');
  });

  it('Retry cleanup appears only when cleanup failed and calls the retry endpoint', async () => {
    const idle = await render(row());
    expect(idle.element.querySelector('[data-retry]')).toBeNull();
    TestBed.resetTestingModule();

    const failed = await render(row({ cleanupStatus: 'Failed', cleanupError: 'diverged', availability: 'Blocked' }));
    await failed.click('[data-retry]');

    expect(failed.api.retryRepoCleanup).toHaveBeenCalledWith('r1');
  });

  it('Retry cleanup is disabled with the reason when the copy is held', async () => {
    const { element } = await render(row({ cleanupStatus: 'Failed', cleanupError: 'dirty', availability: 'Held', holders: [holder()] }));

    const retry = element.querySelector('[data-retry]') as HTMLButtonElement;
    expect(retry.disabled).toBe(true);
    expect(element.querySelector('[data-retry-reason]')?.textContent).toContain('use Reset Repository');
  });

  it('cancelling the confirmation makes no request', async () => {
    const { element, api, click } = await render(row());

    await click('[data-reset]');
    await click('[data-cancel-reset]');

    expect(api.resetRepo).not.toHaveBeenCalled();
    expect(element.querySelector('[data-reset-confirm]')).toBeNull();
  });
});
