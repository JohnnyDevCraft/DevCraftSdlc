import { TestBed } from '@angular/core/testing';
import { ApiError, ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { FeatureCard } from '../../core/models';
import { FeatureActionsService, availableActions } from './feature-actions.service';
import eligibility from '../../../../../../tests/fixtures/feature-action-eligibility.json';

function card(extra: Partial<FeatureCard> = {}): FeatureCard {
  return {
    id: 'f1',
    name: 'Login API',
    status: 'Implementation',
    branch: null,
    isActive: false,
    runRequested: false,
    pullRequestUrl: null,
    statusChangedAt: '2026-11-30T10:00:00Z',
    startDate: '2026-11-30T10:00:00Z',
    completeDate: null,
    project: { id: 'p1', name: 'Api' },
    workItem: { id: 'w1', number: 7, name: 'Login', automationLevel: 'None', titleId: 'WI-7', externalUrl: null },
    workingCopy: null,
    waitingForOperator: false,
    waitingForCopy: false,
    noAgent: false,
    waitingForSlot: false,
    repoGroup: null,
    ...extra,
  };
}

function setup(confirm: boolean) {
  const api = {
    moveFeature: vi.fn().mockRejectedValueOnce(new ApiError(409, null, 'Move Login API from Implementation to Approval? No pull request will be created.')),
    completeFeature: vi.fn(),
  };
  api.moveFeature.mockResolvedValue({ ok: true });
  const dialogs = { confirm: vi.fn().mockResolvedValue(confirm), info: vi.fn(), error: vi.fn(), prompt: vi.fn() };
  TestBed.configureTestingModule({
    providers: [
      { provide: ApiService, useValue: api },
      { provide: DialogService, useValue: dialogs },
    ],
  });
  return { service: TestBed.inject(FeatureActionsService), api, dialogs };
}

describe('FeatureActionsService', () => {
  it('availableActions matches the shared eligibility fixture', () => {
    for (const row of eligibility.rows) {
      const state = card({
        status: row.card.status as FeatureCard['status'],
        isActive: row.card.isActive,
        waitingForOperator: row.card.waitingForOperator,
        workingCopy: row.card.workingCopy ? '/repos/g1/api' : null,
        canMergeLocally: row.card.canMergeLocally,
      });
      expect([row.name, availableActions(state)]).toEqual([row.name, row.actions]);
    }
  });

  it('launch opens the only copy directly and asks with the own copy first when there are several', async () => {
    const api = {
      launchTargets: vi
        .fn()
        .mockResolvedValueOnce({ featureId: 'f1', copies: [{ repoId: 'r1', project: 'Api', path: '/g/api', own: true, exists: true }], vsCode: { enabled: true }, terminal: { enabled: true } })
        .mockResolvedValue({
          featureId: 'f1',
          copies: [
            { repoId: 'r1', project: 'Api', path: '/g/api', own: true, exists: true },
            { repoId: 'r2', project: 'Web', path: '/g/web', own: false, exists: true },
          ],
          vsCode: { enabled: true },
          terminal: { enabled: true },
        }),
      launch: vi.fn().mockResolvedValue({ launched: true, message: 'Opened' }),
    };
    const dialogs = { confirm: vi.fn(), info: vi.fn(), error: vi.fn(), prompt: vi.fn(), choose: vi.fn().mockResolvedValue('r2') };
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: api }, { provide: DialogService, useValue: dialogs }] });
    const service = TestBed.inject(FeatureActionsService);

    expect(await service.perform('open-vscode', card({ workingCopy: '/g/api' }))).toBe(false);
    expect(api.launch).toHaveBeenLastCalledWith({ target: 'vscode', featureId: 'f1', repoId: 'r1' });
    await service.perform('open-terminal', card({ workingCopy: '/g/api' }));
    expect(dialogs.choose.mock.calls[0][1].map((o: { value: string }) => o.value)).toEqual(['r1', 'r2']);
    expect(api.launch).toHaveBeenLastCalledWith({ target: 'terminal', featureId: 'f1', repoId: 'r2' });
  });

  it('launch refusal shows the service reason', async () => {
    const api = {
      launchTargets: vi.fn().mockResolvedValue({ featureId: 'f1', copies: [{ repoId: 'r1', project: 'Api', path: '/g/api', own: true, exists: true }], vsCode: { enabled: true }, terminal: { enabled: true } }),
      launch: vi.fn().mockRejectedValue(new ApiError(409, 'The folder /g/api does not exist.', null)),
    };
    const dialogs = { confirm: vi.fn(), info: vi.fn(), error: vi.fn(), prompt: vi.fn(), choose: vi.fn() };
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: api }, { provide: DialogService, useValue: dialogs }] });

    await TestBed.inject(FeatureActionsService).perform('open-vscode', card({ workingCopy: '/g/api' }));

    expect(dialogs.error).toHaveBeenCalledWith('The folder /g/api does not exist.');
  });

  it('offers Move to Approval and Move to Complete on Implementation', () => {
    expect(availableActions(card())).toEqual(expect.arrayContaining(['move-approval', 'move-complete']));
    for (const status of ['Planning', 'Approval', 'Blocked', 'Complete'] as const) {
      expect(availableActions(card({ status }))).not.toContain('move-approval');
      expect(availableActions(card({ status }))).not.toContain('move-complete');
    }
  });

  it('Approval still offers Complete and Return, and no move actions', () => {
    expect(availableActions(card({ status: 'Approval' }))).toEqual(['complete', 'return', 'cancel']);
  });

  it('move asks for confirmation with the server warning, then resends confirmed', async () => {
    const { service, api, dialogs } = setup(true);

    const done = await service.perform('move-approval', card());

    expect(done).toBe(true);
    expect(dialogs.confirm).toHaveBeenCalledWith(
      'Move Login API from Implementation to Approval? No pull request will be created.',
      expect.objectContaining({ title: 'Move to Approval' }),
    );
    expect(api.moveFeature.mock.calls).toEqual([
      ['f1', 'Approval', false],
      ['f1', 'Approval', true],
    ]);
  });

  it('declining the move confirmation sends nothing further', async () => {
    const { service, api } = setup(false);

    const done = await service.perform('move-complete', card());

    expect(done).toBe(false);
    expect(api.moveFeature.mock.calls).toEqual([['f1', 'Complete', false]]);
  });

  it('Merge Locally shows the preview, then confirms with the previewed commit', async () => {
    const preview = {
      repository: '/g/solo', featureBranch: 'feature/x', baseBranch: 'main', reviewedCommit: 'abc123', tip: 'abc123',
      method: 'git merge --no-ff --no-edit', completesFeature: true,
    };
    const api = {
      mergeLocally: vi.fn()
        .mockRejectedValueOnce(new ApiError(409, null, 'Merge feature/x at abc123 into main. A successful merge completes the Feature.', { outcome: 'Preview', preview }))
        .mockResolvedValueOnce({ ok: true, outcome: 'Merged', message: 'Merged feature/x into main locally. The Feature is Complete.' }),
    };
    const dialogs = { confirm: vi.fn().mockResolvedValue(true), info: vi.fn(), error: vi.fn(), prompt: vi.fn() };
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: api }, { provide: DialogService, useValue: dialogs }] });

    const done = await TestBed.inject(FeatureActionsService).perform('merge-locally', card({ status: 'Approval', canMergeLocally: true }));

    expect(done).toBe(true);
    expect(api.mergeLocally.mock.calls).toEqual([['f1', { confirmed: false }], ['f1', { confirmed: true, expectedCommit: 'abc123' }]]);
    const message = dialogs.confirm.mock.calls[0][0] as string;
    expect(message).toContain('/g/solo');
    expect(message).toContain('feature/x');
    expect(message).toContain('main');
    expect(message).toContain('abc123');
    expect(message).toContain('git merge --no-ff --no-edit');
    expect(message).toContain('completes the Feature');
    expect(dialogs.info).toHaveBeenCalledWith('Merged feature/x into main locally. The Feature is Complete.');
  });

  it('Merge Locally sends nothing more when the preview is declined', async () => {
    const api = { mergeLocally: vi.fn().mockRejectedValueOnce(new ApiError(409, null, 'Merge?', { outcome: 'Preview', preview: { tip: 't' } })) };
    const dialogs = { confirm: vi.fn().mockResolvedValue(false), info: vi.fn(), error: vi.fn(), prompt: vi.fn() };
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: api }, { provide: DialogService, useValue: dialogs }] });

    const done = await TestBed.inject(FeatureActionsService).perform('merge-locally', card({ status: 'Approval', canMergeLocally: true }));

    expect(done).toBe(false);
    expect(api.mergeLocally).toHaveBeenCalledTimes(1);
  });
});
