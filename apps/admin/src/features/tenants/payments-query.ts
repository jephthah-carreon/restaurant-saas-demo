import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type TenantPayments = PlatformSchemas['PlatformPaymentSettingsResponse'];

export function tenantPaymentsQuery(tenantId: string) {
  return queryOptions({
    queryKey: ['platform', 'tenants', tenantId, 'payments'] as const,
    queryFn: async (): Promise<TenantPayments> => {
      const { data, response } = await platform.GET('/api/platform/tenants/{tenantId}/payments', {
        params: { path: { tenantId } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The payment settings failed to load: ${response.status}`);
      }

      return data;
    },
  });
}
