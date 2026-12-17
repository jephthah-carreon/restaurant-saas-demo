import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type TenantSummary = PlatformSchemas['TenantSummaryResponse'];
export type Tenant = PlatformSchemas['TenantResponse'];

export function tenantsQuery() {
  return queryOptions({
    queryKey: ['platform', 'tenants'] as const,
    queryFn: async (): Promise<TenantSummary[]> => {
      const { data, response } = await platform.GET('/api/platform/tenants');
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The tenant list failed to load: ${response.status}`);
      }

      return data.tenants;
    },
  });
}

/** One tenant, or `null` when there's no such tenant (deleted, or a wrong id). */
export function tenantQuery(id: string) {
  return queryOptions({
    queryKey: ['platform', 'tenants', id] as const,
    queryFn: async (): Promise<Tenant | null> => {
      const { data, response } = await platform.GET('/api/platform/tenants/{id}', {
        params: { path: { id } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (response.status === 404) {
        return null;
      }

      if (!data) {
        throw new Error(`The tenant failed to load: ${response.status}`);
      }

      return data;
    },
  });
}
