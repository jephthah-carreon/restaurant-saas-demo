import createClient, { type ClientOptions } from 'openapi-fetch';
import { csrfFetch } from './csrf';
import type { components, paths } from './generated/platform';

export type PlatformPaths = paths;

/** Where the admin host hands out the token for writes. */
export const platformTokenPath = '/api/platform/auth/csrf-token';

/** Typed client for the platform API document; paths carry their full `/api/...` prefix. Writes carry the antiforgery header. */
export function createPlatformClient(options: ClientOptions = {}) {
  return createClient<paths>({
    baseUrl: globalThis.location?.origin,
    ...options,
    fetch: csrfFetch(options.fetch, platformTokenPath),
  });
}

/** The platform API's request and response shapes, by schema name. */
export type PlatformSchemas = components['schemas'];
