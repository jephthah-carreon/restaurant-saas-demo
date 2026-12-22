import { createPlatformClient } from '@demo/api-client/platform';

export const platform = createPlatformClient();

let sessionEnded: (() => void) | null = null;

/**
 * Calls `handler` when a write is refused because the platform session ended (401), so every write sends the admin to
 * sign in, not only the ones that check. Sign-in's own refusals don't count. Returns a function that stops it.
 */
export function whenSessionEnds(handler: () => void) {
  sessionEnded = handler;
  return () => {
    if (sessionEnded === handler) {
      sessionEnded = null;
    }
  };
}

platform.use({
  onResponse({ request, response }) {
    if (
      response.status === 401 &&
      request.method !== 'GET' &&
      !new URL(request.url).pathname.startsWith('/api/platform/auth/sign-in')
    ) {
      sessionEnded?.();
    }
    return undefined;
  },
});

/** A query answered 401: the platform session ended or was revoked. The staff layout sends the user to sign in. */
export class SessionEndedError extends Error {
  constructor() {
    super('The platform session has ended.');
    this.name = 'SessionEndedError';
  }
}
