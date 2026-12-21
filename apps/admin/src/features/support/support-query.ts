import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type SupportSession = PlatformSchemas['SupportSessionResponse'];

/** Every open support session; a demo admin gets only their own. */
export function supportSessionsQuery() {
  return queryOptions({
    queryKey: ['platform', 'support-sessions'] as const,
    queryFn: async (): Promise<SupportSession[]> => {
      const { data, response } = await platform.GET('/api/platform/support-sessions');
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The support sessions failed to load: ${response.status}`);
      }

      return data.sessions;
    },
  });
}
