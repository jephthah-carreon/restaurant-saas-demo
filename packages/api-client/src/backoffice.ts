import createClient, { type ClientOptions } from 'openapi-fetch';
import { csrfFetch } from './csrf';
import type { paths } from './generated/backoffice';

export type BackofficePaths = paths;

/** Typed client for the backoffice API document; paths carry their full `/api/...` prefix. Writes carry the antiforgery header. */
export function createBackofficeClient(options: ClientOptions = {}) {
  return createClient<paths>({
    baseUrl: globalThis.location?.origin,
    ...options,
    fetch: csrfFetch(options.fetch),
  });
}
