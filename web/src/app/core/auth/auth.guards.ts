import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Role } from '../api/models';
import { AuthService } from './auth.service';

// Guards keep people away from screens that would not work for them. They protect nothing:
// anyone can change code in their own browser. The API checks every request itself.

export const signedInGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).user()
    ? true
    : inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });

export const signedOutGuard: CanActivateFn = () =>
  inject(AuthService).user() ? inject(Router).createUrlTree(['/']) : true;

export const roleGuard =
  (...roles: Role[]): CanActivateFn =>
  () =>
    roles.includes(inject(AuthService).user()?.role as Role) ? true : inject(Router).createUrlTree(['/']);
