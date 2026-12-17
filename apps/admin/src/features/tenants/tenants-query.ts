import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type TenantSummary = PlatformSchemas['TenantSummaryResponse'];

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
