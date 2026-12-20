import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type UserAccount = PlatformSchemas['UserAccountResponse'];
export type Member = PlatformSchemas['MemberResponse'];

/** The account with this whole email, or `null` when there's none. */
export function userQuery(email: string) {
  return queryOptions({
    queryKey: ['platform', 'users', email.trim().toLowerCase()] as const,
    queryFn: async (): Promise<UserAccount | null> => {
      const { data, response } = await platform.GET('/api/platform/users', {
        params: { query: { email } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (response.status === 404) {
        return null;
      }

      if (!data) {
        throw new Error(`The account lookup failed: ${response.status}`);
      }

      return data;
    },
  });
}

export function membersQuery(tenantId: string) {
  return queryOptions({
    queryKey: ['platform', 'tenants', tenantId, 'members'] as const,
    queryFn: async (): Promise<Member[]> => {
      const { data, response } = await platform.GET('/api/platform/tenants/{tenantId}/members', {
        params: { path: { tenantId } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The member list failed to load: ${response.status}`);
      }

      return data.members;
    },
  });
}
