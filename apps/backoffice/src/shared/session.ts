import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { isProblem } from '@demo/api-client/problems';
import type { QueryClient } from '@tanstack/react-query';
import { queryOptions } from '@tanstack/react-query';
import { redirect } from '@tanstack/react-router';
import { backoffice, ProblemError, read } from './api';

export type Me = BackofficeSchemas['MeResponse'];

/** Who is using the back office; `mfa-setup` is a session that can only set MFA up. */
export type Session = { state: 'signed-out' | 'mfa-setup' } | { state: 'signed-in'; me: Me };

export const sessionKey = ['session'] as const;

export const signedOut: Session = { state: 'signed-out' };

export function sessionQuery() {
  return queryOptions({
    queryKey: sessionKey,
    queryFn: async ({ client }): Promise<Session> => {
      const result = await backoffice.GET('/api/backoffice/me');
      if (result.response.status === 401) {
        return signedOut;
      }

      if (isProblem(result.error, 'auth.mfa_setup_required')) {
        return { state: 'mfa-setup' };
      }

      const me = read(result);
      const last = client.getQueryData<Session>(sessionKey);
      // Someone else signed in from another tab: nothing the last person loaded may show.
      if (last?.state === 'signed-in' && last.me.membershipId !== me.membershipId) {
        client.removeQueries({ predicate: ({ queryKey }) => queryKey[0] !== sessionKey[0] });
      }

      return { state: 'signed-in', me };
    },
    staleTime: 30_000,
  });
}

/** `beforeLoad` for signed-in routes: no session goes to sign-in and back here after, a setup-only one to MFA setup. */
export async function requireSession({
  context,
  location,
}: {
  context: { queryClient: QueryClient };
  location: { href: string };
}) {
  const session = await context.queryClient.ensureQueryData(sessionQuery());
  if (session.state === 'signed-in') {
    return { me: session.me };
  }

  if (session.state === 'mfa-setup') {
    throw redirect({ to: '/mfa-setup', search: { next: location.href } });
  }

  throw redirect({ to: '/sign-in', search: { next: location.href } });
}

/** `beforeLoad` for a route inside the signed-in layout that needs a permission; without it the 403 page shows instead. */
export function requirePermission(permission: string, { allStores = false } = {}) {
  return ({ context }: { context: { me: Me } }) => {
    if (!context.me.permissions.includes(permission)) {
      throw new ProblemError(403, { code: 'permission.denied', permission });
    }

    if (allStores && !context.me.stores.allStores) {
      throw new ProblemError(403, { code: 'permission.all_stores_required' });
    }
  };
}
