import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, CanActivateFn, RouterStateSnapshot, provideRouter } from '@angular/router';
import { roleGuard, signedInGuard } from './auth.guards';
import { AuthService } from './auth.service';

describe('guards', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  const run = (guard: CanActivateFn) =>
    TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, { url: '/admin/users' } as RouterStateSnapshot),
    );

  const signInAs = (role: string, mfaEnabled = true) => {
    TestBed.inject(AuthService).login('a@example.test', 'secret').subscribe();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/auth/login')
      .flush({ accessToken: 't', expiresAt: '', mfaEnabled, user: { id: '1', email: 'a@example.test', fullName: 'Ann', role } });
  };

  it('sends a visitor to the sign-in page and remembers where they were going', () => {
    expect(String(run(signedInGuard))).toBe('/login?returnUrl=%2Fadmin%2Fusers');
  });

  it('lets the right role in and sends others home', () => {
    signInAs('Admin');
    expect(run(roleGuard('Admin'))).toBe(true);
    expect(String(run(roleGuard('Agent')))).toBe('/');
  });

  it('sends an administrator without a second factor to the page that sets one up', () => {
    signInAs('Admin', false);
    expect(String(run(roleGuard('Admin')))).toBe('/security');
  });
});
