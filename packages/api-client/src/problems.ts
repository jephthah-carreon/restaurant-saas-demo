import type { ErrorCode } from './errors';

/** A validation problem's messages by field, the first message of each, with every part of a field name starting lower case as forms name them. */
export function fieldErrors(body: unknown): Record<string, string> {
  if (typeof body !== 'object' || body === null || !('errors' in body)) {
    return {};
  }

  const { errors } = body;
  if (typeof errors !== 'object' || errors === null) {
    return {};
  }

  const result: Record<string, string> = {};
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages) && typeof messages[0] === 'string') {
      result[field.replace(/(?:^|\.)[A-Z]/g, (start) => start.toLowerCase())] = messages[0];
    }
  }

  return result;
}

export function isProblem(body: unknown, code: ErrorCode): boolean {
  return typeof body === 'object' && body !== null && 'code' in body && body.code === code;
}

export const unreachableMessage = "Couldn't reach the server. Check your connection and try again.";

/** The sentence to show for a refused request: wait on 429, else the server's own detail, else `fallback`. */
export function problemMessage(response: Response, body: unknown, fallback: string): string {
  if (response.status === 429) {
    return 'Too many attempts. Try again in a minute.';
  }

  if (
    typeof body === 'object' &&
    body !== null &&
    'detail' in body &&
    typeof body.detail === 'string'
  ) {
    return body.detail;
  }

  return fallback;
}
