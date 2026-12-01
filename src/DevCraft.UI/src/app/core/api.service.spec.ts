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
});
