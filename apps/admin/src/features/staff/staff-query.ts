import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type StaffMember = PlatformSchemas['StaffMemberResponse'];

export function staffQuery() {
  return queryOptions({
    queryKey: ['platform', 'staff'] as const,
    queryFn: async (): Promise<StaffMember[]> => {
      const { data, response } = await platform.GET('/api/platform/staff');
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The staff list failed to load: ${response.status}`);
      }

      return data.staff;
    },
  });
}
