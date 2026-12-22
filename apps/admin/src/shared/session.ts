import type { PlatformSchemas } from '@demo/api-client/platform';
import type { QueryClient } from '@tanstack/react-query';
import { queryOptions } from '@tanstack/react-query';
import { redirect } from '@tanstack/react-router';
import { platform } from './api';

export type PlatformSession = Omit<
  PlatformSchemas['PlatformSessionResponse'],
  'expiresAt' | 'stepUpUntil'
> & {
  expiresAt: string;
  stepUpUntil: string | null;
};

export const platformSessionKey = ['platform', 'session'] as const;

/** The signed-in platform session, or `null` when there is none. */
export function platformSessionQuery() {
  return queryOptions({
    queryKey: platformSessionKey,
    queryFn: async (): Promise<PlatformSession | null> => {
      const { data, response } = await platform.GET('/api/platform/auth/session');
      if (response.status === 401) {
        return null;
      }

      if (!data) {
        throw new Error(`The session check failed: ${response.status}`);
      }

      return data as PlatformSession;
    },
    staleTime: 30_000,
  });
}

/** `beforeLoad` for staff routes: no session goes to sign-in (back to this page after), a setup-only session to MFA setup. */
export async function requireStaff({
  context,
  location,
}: {
  context: { queryClient: QueryClient };
  location: { href: string };
}) {
  const session = await context.queryClient.ensureQueryData(platformSessionQuery());
  if (!session) {
    throw redirect({ to: '/sign-in', search: { next: location.href } });
  }

  if (session.mfaSetupRequired) {
    throw redirect({ to: '/mfa-setup', search: { next: location.href } });
  }

  return { session };
}
