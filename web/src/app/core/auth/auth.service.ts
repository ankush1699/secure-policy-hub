import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DOCUMENT, Injectable, inject, signal } from '@angular/core';
import {
  Observable,
  catchError,
  defer,
  finalize,
  firstValueFrom,
  from,
  map,
  of,
  shareReplay,
  switchMap,
  tap,
  throwError,
} from 'rxjs';
import { RegisterRequest, Session, User } from '../api/models';

/**
 * Holds the signed-in user. The access token lives only in this object, so it is gone after a page
 * reload. The refresh cookie, which scripts cannot read, then provides a new one.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly window = inject(DOCUMENT).defaultView;
  private readonly currentUser = signal<User | null>(null);
  private readonly otherTabs = this.connectTabs();
  private accessToken: string | null = null;
  private refreshInProgress: Observable<boolean> | null = null;

  readonly user = this.currentUser.asReadonly();

  get token(): string | null {
    return this.accessToken;
  }

  login(email: string, password: string): Observable<void> {
    return this.http.post<Session>('/api/v1/auth/login', { email, password }).pipe(
      tap((session) => this.accept(session)),
      tap(() => this.otherTabs?.postMessage('changed')),
      map(() => undefined),
    );
  }

  register(request: RegisterRequest): Observable<void> {
    return this.http
      .post('/api/v1/auth/register', request)
      .pipe(switchMap(() => this.login(request.email, request.password)));
  }

  /**
   * Gets a new access token. All callers share one request, because a refresh token works only once
   * and a second use ends the session. Emits false when the user has to sign in again.
   */
  refresh(): Observable<boolean> {
    this.refreshInProgress ??= defer(() => from(this.refreshAlone())).pipe(
      tap((session) => this.accept(session)),
      map(() => true),
      catchError((error: unknown) => {
        if (error instanceof HttpErrorResponse && (error.status === 401 || error.status === 403)) {
          this.clear();
          return of(false);
        }
        return throwError(() => error);
      }),
      finalize(() => (this.refreshInProgress = null)),
      shareReplay(1),
    );
    return this.refreshInProgress;
  }

  logout(): Observable<void> {
    return this.http.post('/api/v1/auth/logout', null).pipe(
      map(() => undefined),
      tap(() => {
        this.clear();
        this.otherTabs?.postMessage('changed');
      }),
    );
  }

  private accept(session: Session): void {
    this.accessToken = session.accessToken;
    this.currentUser.set(session.user);
  }

  private clear(): void {
    this.accessToken = null;
    this.currentUser.set(null);
  }

  /** Browser tabs share the cookie, so they take turns: each one then sees the newest cookie. */
  private refreshAlone(): Promise<Session> {
    const send = () => firstValueFrom(this.http.post<Session>('/api/v1/auth/refresh', null));
    const locks = this.window?.navigator.locks as LockManager | undefined;
    return locks ? locks.request('session-refresh', send) : send();
  }

  /** When the user changes in one tab, the others reload instead of showing the previous user's data. */
  private connectTabs(): BroadcastChannel | null {
    if (typeof BroadcastChannel === 'undefined') {
      return null;
    }
    const channel = new BroadcastChannel('session');
    channel.onmessage = () => this.window?.location.reload();
    return channel;
  }
}
