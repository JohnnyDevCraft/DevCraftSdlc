import { CopyHolder, RepoDetailRow, RepoGroupDetails, RepoResetPreview } from '../../core/models';

export function holder(extra: Partial<CopyHolder> = {}): CopyHolder {
  return {
    repoId: 'r1',
    kind: 'Writes',
    workItemId: 'w1',
    number: 7,
    title: 'Login',
    featureId: 'f1',
    featureName: 'Login API',
    status: 'Implementation',
    branch: 'john/feature/wi-7',
    isActive: false,
    runId: null,
    ...extra,
  };
}

export function row(extra: Partial<RepoDetailRow> = {}): RepoDetailRow {
  return {
    repoId: 'r1',
    projectId: 'p1',
    projectName: 'Api',
    folderName: 'api',
    path: '/src/api',
    branch: 'main',
    detached: false,
    baseBranch: 'main',
    dirty: false,
    dirtyCount: 0,
    missing: false,
    upstream: 'origin/main',
    ahead: 0,
    behind: 0,
    unpushed: 0,
    cleanupStatus: 'None',
    cleanupError: null,
    cleanupAt: null,
    availability: 'Available',
    blockedReason: null,
    holders: [],
    error: null,
    ...extra,
  };
}

export function details(repos: RepoDetailRow[], extra: Partial<RepoGroupDetails> = {}): RepoGroupDetails {
  return { id: 'g1', name: 'Main', path: '/src', forPrs: false, sortOrder: 0, repos, ...extra };
}

export function preview(extra: Partial<RepoResetPreview> = {}): RepoResetPreview {
  return {
    repoId: 'r1',
    path: '/src/api',
    branch: 'john/feature/wi-7',
    detached: false,
    baseBranch: 'main',
    dirtyCount: 0,
    unpushedCount: 0,
    upstream: null,
    ahead: 0,
    behind: 0,
    cleanupStatus: 'None',
    cleanupError: null,
    holders: [holder()],
    blockers: [],
    effects: ['Login API (WI-7, Implementation): stop its running agent, release the copy, and block it until you Unblock it.'],
    error: null,
    ...extra,
  };
}
