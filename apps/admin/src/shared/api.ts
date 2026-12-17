import { createPlatformClient } from '@demo/api-client/platform';

/** The admin app's one client for the platform API. */
export const platform = createPlatformClient();

/** A query answered 401: the platform session ended or was revoked. The staff layout sends the user to sign in. */
export class SessionEndedError extends Error {
  constructor() {
    super('The platform session has ended.');
    this.name = 'SessionEndedError';
  }
}
