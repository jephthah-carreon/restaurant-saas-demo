import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type Health = PlatformSchemas['PlatformHealthResponse'];

export function healthQuery() {
  return queryOptions({
    queryKey: ['platform', 'health'] as const,
    queryFn: async (): Promise<Health> => {
      const { data, response } = await platform.GET('/api/platform/health');
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The health page failed to load: ${response.status}`);
      }

      return data;
    },
  });
}
