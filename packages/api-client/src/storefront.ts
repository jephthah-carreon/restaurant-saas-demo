import createClient, { type ClientOptions } from 'openapi-fetch';
import type { paths } from './generated/storefront';

export type StorefrontPaths = paths;

/** Typed client for the storefront API document; paths carry their full `/api/...` prefix. */
export function createStorefrontClient(options: ClientOptions = {}) {
  return createClient<paths>({ baseUrl: globalThis.location?.origin, ...options });
}
