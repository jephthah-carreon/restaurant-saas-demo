import createClient, { type ClientOptions } from 'openapi-fetch';
import { csrfFetch } from './csrf';
import type { components, paths } from './generated/storefront';

export type StorefrontPaths = paths;
export type StorefrontSchemas = components['schemas'];

/** Typed client for the storefront API document; paths carry their full `/api/...` prefix. Writes carry the antiforgery header. */
export function createStorefrontClient(options: ClientOptions = {}) {
  return createClient<paths>({
    baseUrl: globalThis.location?.origin,
    ...options,
    fetch: csrfFetch(options.fetch),
  });
}
