import { createBackofficeClient } from '@demo/api-client/backoffice';
import { problemCode, type ErrorCode } from '@demo/api-client/errors';

export const backoffice = createBackofficeClient();

/** A query answered 401: the session ended or was revoked. The layout sends the user to sign in. */
export class SessionEndedError extends Error {
  constructor() {
    super('The session has ended.');
    this.name = 'SessionEndedError';
  }
}

/** A refused read, or a route guard refusing in its place; `RouteError` shows the matching page. */
export class ProblemError extends Error {
  readonly status: number;
  readonly code: ErrorCode | undefined;
  readonly permission: string | undefined;

  constructor(status: number, body: unknown) {
    super(`The API answered ${status}.`);
    this.name = 'ProblemError';
    this.status = status;
    this.code = problemCode(body);
    this.permission =
      typeof body === 'object' &&
      body !== null &&
      'permission' in body &&
      typeof body.permission === 'string'
        ? body.permission
        : undefined;
  }
}

/** The body of a successful read; throws what the layout and the error page handle otherwise. */
export function read<T>({
  data,
  error,
  response,
}: {
  data?: T | undefined;
  error?: unknown;
  response: Response;
}): T {
  if (response.status === 401) {
    throw new SessionEndedError();
  }

  if (data === undefined) {
    throw new ProblemError(response.status, error);
  }

  return data;
}
