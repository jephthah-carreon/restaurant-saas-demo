import createClient, { type ClientOptions } from 'openapi-fetch';
import type { paths } from './generated/platform';

export type PlatformPaths = paths;

/** Typed client for the platform API document; paths carry their full `/api/...` prefix. */
export function createPlatformClient(options: ClientOptions = {}) {
  return createClient<paths>({ baseUrl: globalThis.location?.origin, ...options });
}
