import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Role } from '../models';
import { AuthState, homeFor } from './auth-state';

/** Navigation and usability only: the backend enforces every permission independently. */
export const roleGuard = (...roles: Role[]): CanActivateFn => () => {
  const state = inject(AuthState);
  const router = inject(Router);
  const role = state.role();
  if (!role) return router.createUrlTree(['/login']);
  return roles.includes(role) ? true : router.createUrlTree([homeFor(role)], { queryParams: { denied: 1 } });
};

export const guestGuard: CanActivateFn = () => {
  const role = inject(AuthState).role();
  return role ? inject(Router).createUrlTree([homeFor(role)]) : true;
};
