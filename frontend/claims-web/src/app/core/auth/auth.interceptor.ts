import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthState } from './auth-state';

/** Adds the bearer token to API calls only. A 401 from any call except login ends the session. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const state = inject(AuthState);
  const router = inject(Router);
  const isApi = req.url.startsWith(environment.apiBaseUrl);
  const token = isApi ? state.token() : null;
  const request = token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(request).pipe(
    catchError((error: unknown) => {
      if (isApi && error instanceof HttpErrorResponse && error.status === 401 && !req.url.endsWith('/api/auth/login')) {
        const hadSession = state.user() !== null;
        state.clear();
        if (hadSession) void router.navigate(['/login'], { queryParams: { reason: 'expired' } });
      }
      return throwError(() => error);
    }),
  );
};
