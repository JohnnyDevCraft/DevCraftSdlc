import { TestBed } from '@angular/core/testing';
import { ApiError, ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { FeatureCard } from '../../core/models';
import { FeatureActionsService, availableActions } from './feature-actions.service';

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
});
