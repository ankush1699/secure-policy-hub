import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DOCUMENT, Injectable, computed, inject, signal } from '@angular/core';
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
import { MfaChallenge, MfaSetup, RecoveryCodes, RegisterRequest, Session } from '../api/models';

/**
 * Holds the current session. The access token lives only in this object, so it is gone after a page
 * reload. The refresh cookie, which scripts cannot read, then provides a new one.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly window = inject(DOCUMENT).defaultView;
  private readonly session = signal<Session | null>(null);
  private readonly otherTabs = this.connectTabs();
  private refreshInProgress: Observable<boolean> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly mfaEnabled = computed(() => this.session()?.mfaEnabled ?? false);

  get token(): string | null {
    return this.session()?.accessToken ?? null;
  }

  /** Emits null when the user is signed in, or a challenge that needs a code from the authenticator app. */
  login(email: string, password: string): Observable<string | null> {
    return this.http.post<Session | MfaChallenge>('/api/v1/auth/login', { email, password }).pipe(
      map((answer) => {
        if ('challenge' in answer) {
          return answer.challenge;
        }
        this.start(answer);
        return null;
      }),
    );
  }

  completeLogin(challenge: string, code: string): Observable<void> {
    return this.http
      .post<Session>('/api/v1/auth/login/mfa', { challenge, code })
      .pipe(map((session) => this.start(session)));
  }

  register(request: RegisterRequest): Observable<string | null> {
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
      tap((session) => this.session.set(session)),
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

  beginMfaSetup(password: string): Observable<MfaSetup> {
    return this.http.post<MfaSetup>('/api/v1/auth/mfa/setup', { password });
  }

  /** Emits the recovery codes, which the server shows only this once. */
  enableMfa(code: string): Observable<string[]> {
    return this.http.post<RecoveryCodes>('/api/v1/auth/mfa/enable', { code }).pipe(
      // The new access token says that a second factor was used. If fetching it fails, the codes still matter.
      switchMap(({ recoveryCodes }) =>
        this.refresh().pipe(
          catchError(() => of(false)),
          map(() => recoveryCodes),
        ),
      ),
    );
  }

  replaceRecoveryCodes(code: string): Observable<string[]> {
    return this.http
      .post<RecoveryCodes>('/api/v1/auth/mfa/recovery-codes', { code })
      .pipe(map(({ recoveryCodes }) => recoveryCodes));
  }

  disableMfa(code: string): Observable<boolean> {
    return this.http.post('/api/v1/auth/mfa/disable', { code }).pipe(switchMap(() => this.refresh()));
  }

  /** Proves the second factor again, for actions that need a recent proof. */
  confirmMfa(code: string): Observable<boolean> {
    return this.http.post('/api/v1/auth/mfa/confirm', { code }).pipe(switchMap(() => this.refresh()));
  }

  private start(session: Session): void {
    this.session.set(session);
    this.otherTabs?.postMessage('changed');
  }

  private clear(): void {
    this.session.set(null);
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
