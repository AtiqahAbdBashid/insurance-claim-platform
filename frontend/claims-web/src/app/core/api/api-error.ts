import { HttpErrorResponse } from '@angular/common/http';

/** A user-safe view of an API failure (RFC 7807 ProblemDetails). Never surfaces stack traces or raw server text. */
export interface ApiError {
  status: number;
  message: string;
  fieldErrors: Record<string, string[]>;
  conflict: boolean;
}

export function toApiError(error: unknown): ApiError {
  if (!(error instanceof HttpErrorResponse)) return { status: -1, message: 'Something went wrong. Please try again.', fieldErrors: {}, conflict: false };
  const body = (error.error && typeof error.error === 'object' ? error.error : {}) as { title?: string; detail?: string; errors?: Record<string, string[]> };
  const fieldErrors = body.errors ?? {};
  const firstField = Object.values(fieldErrors)[0]?.[0];
  const message = (() => {
    switch (error.status) {
      case 0: return 'Cannot reach the server. Check that the API is running, then try again.';
      case 400: return firstField ?? body.detail ?? body.title ?? 'Some details are invalid.';
      case 401: return 'Your session has expired. Please sign in again.';
      case 403: return body.detail ?? 'You do not have permission to do this.';
      case 404: return 'This claim does not exist or is not available to you.';
      case 409: return 'This claim was updated by another action since you opened it. The latest details have been loaded. Review them before trying again.';
      case 429: return body.title ?? 'Too many attempts. Please wait and try again.';
      default: return error.status >= 500 ? 'Something went wrong on the server. Please try again.' : (body.title ?? 'The request failed.');
    }
  })();
  return { status: error.status, message, fieldErrors, conflict: error.status === 409 };
}
