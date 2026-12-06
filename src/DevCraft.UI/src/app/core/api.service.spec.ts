import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApiService } from './api.service';
import { ConnectionService } from './connection.service';

describe('ApiService', () => {
  let api: ApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ConnectionService,
          useValue: { get: () => Promise.resolve({ baseUrl: 'http://127.0.0.1:5517', token: 'secret-token' }) },
        },
      ],
    });
    api = TestBed.inject(ApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends bearer token', async () => {
    const pending = api.board(false);
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/board'));
    expect(request.request.headers.get('Authorization')).toBe('Bearer secret-token');
    request.flush({ columns: [], report: null });
    await expect(pending).resolves.toEqual({ columns: [], report: null });
  });

  it('turns a 409 warning into an ApiError with the warning', async () => {
    const pending = api.completeFeature('f1', false);
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/features/f1/complete'));
    expect(request.request.body).toEqual({ confirmed: false });
    request.flush({ ok: false, warning: 'The PR is not merged.' }, { status: 409, statusText: 'Conflict' });
    await expect(pending).rejects.toMatchObject({ status: 409, warning: 'The PR is not merged.' });
  });

  it('calls the Trello connect, lists and watcher routes', async () => {
    const connect = api.connectTrello({ apiKey: null });
    const c = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/trello/connect'));
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({ apiKey: null });
    c.flush({ authorizeUrl: 'https://trello.com/1/authorize' });
    await expect(connect).resolves.toEqual({ authorizeUrl: 'https://trello.com/1/authorize' });

    const lists = api.trelloLists('b1');
    const l = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/trello/boards/b1/lists'));
    l.flush([]);
    await lists;

    const removal = api.deleteTrelloWatcher('w1');
    const d = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/watchers/trello/w1'));
    expect(d.request.method).toBe('DELETE');
    d.flush(null, { status: 204, statusText: 'No Content' });
    await removal;
  });

  it('posts the Version 1 project and situation imports', async () => {
    const projects = api.importProjectsV1();
    const p = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/projects/import-v1'));
    expect(p.request.method).toBe('POST');
    p.flush({ profileFolder: '/p', projectsAdded: 1, notes: [], errors: [] });
    await expect(projects).resolves.toMatchObject({ projectsAdded: 1 });

    const situation = api.importSituationV1();
    const s = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/situation/import-v1'));
    expect(s.request.method).toBe('POST');
    s.flush({ profileFolder: '/p', peopleAdded: 2, logEntriesAdded: 0, summariesAdded: 0, skipped: 0, errors: [] });
    await expect(situation).resolves.toMatchObject({ peopleAdded: 2 });
  });

  it('posts a dismiss with the lastErrorAt string unchanged', async () => {
    const pending = api.dismissWorkItemError('w1', '2026-12-02T10:00:00.123456');
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/workitems/w1/dismiss-error'));
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ errorAt: '2026-12-02T10:00:00.123456' });
    request.flush({ ok: true });
    await pending;
  });

  it('posts a dismiss of a legacy error with errorAt null', async () => {
    const pending = api.dismissWorkItemError('w1', null);
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/workitems/w1/dismiss-error'));
    expect(request.request.body).toEqual({ errorAt: null });
    request.flush({ ok: true });
    await pending;
  });
  it('reads repo group details', async () => {
    const pending = api.repoGroupDetails('g1');
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/repo-groups/g1/details'));
    expect(request.request.method).toBe('GET');
    request.flush({ id: 'g1', repos: [] });
    await expect(pending).resolves.toEqual({ id: 'g1', repos: [] });
  });

  it('reads the reset preview', async () => {
    const pending = api.repoResetPreview('r1');
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/repos/r1/reset-preview'));
    expect(request.request.method).toBe('GET');
    request.flush({ repoId: 'r1' });
    await pending;
  });

  it('posts a reset with confirmed', async () => {
    const pending = api.resetRepo('r1', true, ['f1']);
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/repos/r1/reset'));
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ confirmed: true, expectedFeatureIds: ['f1'] });
    request.flush({ ok: true });
    await pending;
  });

  it('posts a cleanup retry', async () => {
    const pending = api.retryRepoCleanup('r1');
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/repos/r1/cleanup/retry'));
    expect(request.request.method).toBe('POST');
    request.flush({ ok: true });
    await pending;
  });

  it('posts a feature move with target and confirmed', async () => {
    const pending = api.moveFeature('f1', 'Approval', false);
    const request = await vi.waitFor(() => http.expectOne('http://127.0.0.1:5517/api/features/f1/move'));
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ target: 'Approval', confirmed: false });
    request.flush({ ok: true });
    await pending;
  });

  it('calls the seven DevCraft Manager routes', async () => {
    const base = 'http://127.0.0.1:5517/api/manager';
    const calls: [Promise<unknown>, string, string, unknown][] = [
      [api.managerSettings(), 'GET', `${base}/settings`, undefined],
      [api.saveManagerSettings({ intervalSeconds: 90 }), 'PUT', `${base}/settings`, { intervalSeconds: 90 }],
      [api.managerStatus(), 'GET', `${base}/status`, undefined],
      [api.connectManager(), 'POST', `${base}/connect`, {}],
      [api.disconnectManager(), 'DELETE', `${base}/connection`, undefined],
      [api.syncManager(), 'POST', `${base}/sync`, {}],
      [api.reconcileManager(), 'POST', `${base}/reconcile`, {}],
    ];
    for (const [pending, method, url, body] of calls) {
      const request = await vi.waitFor(() => http.expectOne({ method, url }));
      if (body !== undefined) expect(request.request.body).toEqual(body);
      request.flush({ ok: true });
      await pending;
    }
  });
});
