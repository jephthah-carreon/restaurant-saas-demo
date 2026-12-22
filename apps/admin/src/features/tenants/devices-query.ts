import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type Device = PlatformSchemas['DeviceResponse'];

export function devicesQuery(tenantId: string) {
  return queryOptions({
    queryKey: ['platform', 'tenants', tenantId, 'devices'] as const,
    queryFn: async (): Promise<Device[]> => {
      const { data, response } = await platform.GET('/api/platform/tenants/{tenantId}/devices', {
        params: { path: { tenantId } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The devices failed to load: ${response.status}`);
      }

      return data.devices;
    },
  });
}
