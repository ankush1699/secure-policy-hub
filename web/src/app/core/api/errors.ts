import { HttpErrorResponse } from '@angular/common/http';
import { FormGroup } from '@angular/forms';

/** A sentence for the user. The API's own message is used only where it was written for users. */
export function describeError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) {
    return 'Something went wrong. Try again.';
  }
  const problem = error.error as { title?: string; detail?: string } | null;
  switch (error.status) {
    case 0:
      return 'The server cannot be reached. Check your connection and try again.';
    case 400:
      return 'Some fields need your attention.';
    case 401:
      return problem?.title ?? 'Sign in again.';
    case 403:
      return needsMfa(error) ? 'Confirm this with your authenticator app.' : 'You do not have access to this.';
    case 404:
      return 'This record does not exist, or you do not have access to it.';
    case 409:
      return problem?.detail ?? 'Someone else changed this record. Reload it and try again.';
    case 422:
      return problem?.detail ?? 'This is not allowed.';
    case 429: {
      const seconds = error.headers.get('Retry-After');
      return `Too many attempts. Try again in ${seconds ?? 'a few'} seconds.`;
    }
    default:
      return 'Something went wrong on the server. Try again in a moment.';
  }
}

/** True when the API would accept the same request after a fresh code from the authenticator app. */
export function needsMfa(error: unknown): boolean {
  return error instanceof HttpErrorResponse && (error.error as { code?: string } | null)?.code === 'mfa_required';
}

/** Puts the API's validation messages next to the matching fields. */
export function showFieldErrors(form: FormGroup, error: unknown): void {
  if (!(error instanceof HttpErrorResponse) || error.status !== 400) {
    return;
  }
  const errors = (error.error as { errors?: Record<string, string[]> } | null)?.errors ?? {};
  for (const [field, messages] of Object.entries(errors)) {
    const name = field.charAt(0).toLowerCase() + field.slice(1);
    form.get(name)?.setErrors({ server: messages.join(' ') });
  }
}
