import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type Store = PlatformSchemas['StoreResponse'];

export function storesQuery(tenantId: string) {
  return queryOptions({
    queryKey: ['platform', 'tenants', tenantId, 'stores'] as const,
    queryFn: async (): Promise<Store[]> => {
      const { data, response } = await platform.GET('/api/platform/tenants/{tenantId}/stores', {
        params: { path: { tenantId } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The stores failed to load: ${response.status}`);
      }

      return data.stores;
    },
  });
}
