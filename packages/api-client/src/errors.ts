import type { components } from './generated/backoffice';

/** Every code a problem's `code` field can hold, from the API's error catalogue (D5.8). Branch on these, never on titles. */
export type ErrorCode = components['schemas']['ErrorCode'];

/** The `code` of a problem body, typed as an `ErrorCode` (the API only sends catalogued ones; this doesn't check), or `undefined` when there is none. */
export function problemCode(body: unknown): ErrorCode | undefined {
  return typeof body === 'object' &&
    body !== null &&
    'code' in body &&
    typeof body.code === 'string'
    ? (body.code as ErrorCode)
    : undefined;
}
