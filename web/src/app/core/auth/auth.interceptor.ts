import { HttpErrorResponse, HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, of, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

const WITHOUT_TOKEN = /^\/api\/v1\/auth\/(login|login\/mfa|register|refresh|logout)$/;

/** Adds the access token to calls to our own API and renews it once when it has expired. */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  // Only relative addresses, so the token can never be sent to another server.
  if (!request.url.startsWith('/api/') || WITHOUT_TOKEN.test(request.url)) {
    return next(request);
  }

  const auth = inject(AuthService);
  const router = inject(Router);
  const usedToken = auth.token;

  return send(request, next, usedToken).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || !usedToken) {
        return throwError(() => error);
      }

      // Another request may have renewed the token while this one was on its way.
      const renewed = auth.token && auth.token !== usedToken ? of(true) : auth.refresh();
      return renewed.pipe(
        switchMap((signedIn) => {
          if (signedIn) {
            return send(request, next, auth.token);
          }
          void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
          return throwError(() => error);
        }),
      );
    }),
  );
};

function send(request: HttpRequest<unknown>, next: HttpHandlerFn, token: string | null) {
  return next(token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request);
}
