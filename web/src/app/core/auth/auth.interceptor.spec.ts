import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

const session = (accessToken: string) => ({
  accessToken,
  expiresAt: '2026-01-01T00:00:00Z',
  user: { id: '1', email: 'a@example.test', fullName: 'Ann', role: 'Customer' },
});
const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('authInterceptor', () => {
  let http: HttpClient;
  let api: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    api = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
    auth.login('a@example.test', 'secret').subscribe();
    api.expectOne('/api/v1/auth/login').flush(session('old'));
  });

  afterEach(() => api.verify());

  it('adds the token to our API and to nothing else', () => {
    http.get('/api/v1/policies').subscribe();
    http.get('https://elsewhere.example/api/v1/policies').subscribe();

    expect(api.expectOne('/api/v1/policies').request.headers.get('Authorization')).toBe('Bearer old');
    expect(api.expectOne('https://elsewhere.example/api/v1/policies').request.headers.has('Authorization')).toBe(false);
  });

  it('refreshes once when several requests expire together, then repeats them', async () => {
    const results: unknown[] = [];
    http.get('/api/v1/a').subscribe((value) => results.push(value));
    http.get('/api/v1/b').subscribe((value) => results.push(value));
    api.expectOne('/api/v1/a').flush(null, { status: 401, statusText: 'Unauthorized' });
    api.expectOne('/api/v1/b').flush(null, { status: 401, statusText: 'Unauthorized' });

    api.expectOne('/api/v1/auth/refresh').flush(session('new'));
    await settle();

    for (const path of ['/api/v1/a', '/api/v1/b']) {
      const repeated = api.expectOne(path);
      expect(repeated.request.headers.get('Authorization')).toBe('Bearer new');
      repeated.flush(path);
    }
    expect(results).toEqual(['/api/v1/a', '/api/v1/b']);
  });

  it('forgets the user and goes to the sign-in page when the session has ended', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    let status = 0;
    http.get('/api/v1/a').subscribe({ error: (error: { status: number }) => (status = error.status) });
    api.expectOne('/api/v1/a').flush(null, { status: 401, statusText: 'Unauthorized' });

    api.expectOne('/api/v1/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    expect(status).toBe(401);
    expect(auth.user()).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/' } });
  });

  it('keeps the user when the refresh fails for another reason', async () => {
    http.get('/api/v1/a').subscribe({ error: () => undefined });
    api.expectOne('/api/v1/a').flush(null, { status: 401, statusText: 'Unauthorized' });

    api.expectOne('/api/v1/auth/refresh').flush(null, { status: 503, statusText: 'Unavailable' });
    await settle();

    expect(auth.user()?.fullName).toBe('Ann');
  });
});
