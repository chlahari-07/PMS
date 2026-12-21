import { HttpErrorResponse } from '@angular/common/http';

export function extractApiError(err: unknown, fallback = 'An unexpected error occurred.'): string {
  if (err instanceof HttpErrorResponse) {
    const body = err.error;
    if (body && typeof body === 'object') {
      if (Array.isArray(body.errors) && body.errors.length > 0) {
        return body.errors.join(' ');
      }
      if (typeof body.message === 'string' && body.message.trim()) {
        return body.message;
      }
      if (body.errors && typeof body.errors === 'object') {
        const flat = Object.values(body.errors).flat().filter(Boolean);
        if (flat.length > 0) return flat.join(' ');
      }
    }
    if (typeof body === 'string' && body.trim()) {
      return body;
    }
    if (err.status === 0) {
      return 'Unable to connect to the API Gateway (http://localhost:5000). Please ensure backend services are running.';
    }
    if (err.message) return err.message;
  }
  return fallback;
}
