import type { ErrorCode } from './errors';

/** A validation problem's messages by field, the first message of each, with field names starting lower case as forms name them. */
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
      result[field.charAt(0).toLowerCase() + field.slice(1)] = messages[0];
    }
  }

  return result;
}

/** Whether a response body is a problem with this code. */
export function isProblem(body: unknown, code: ErrorCode): boolean {
  return typeof body === 'object' && body !== null && 'code' in body && body.code === code;
}
