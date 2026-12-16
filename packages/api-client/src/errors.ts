import type { components } from './generated/backoffice';

/** Every code a problem's `code` field can hold, from the API's error catalogue (D5.8). Branch on these, never on titles. */
export type ErrorCode = components['schemas']['ErrorCode'];

/** The catalogued code of a problem body, or `undefined` when the body isn't a problem with one. */
export function problemCode(body: unknown): ErrorCode | undefined {
  return typeof body === 'object' &&
    body !== null &&
    'code' in body &&
    typeof body.code === 'string'
    ? (body.code as ErrorCode)
    : undefined;
}
