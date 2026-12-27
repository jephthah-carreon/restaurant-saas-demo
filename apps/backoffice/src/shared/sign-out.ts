import type { QueryClient } from '@tanstack/react-query';
import { backoffice } from './api';
import { sessionKey, signedOut } from './session';

/** Signs this browser out and drops everything it had loaded; `false` when the server couldn't be told. */
export async function signOut(queryClient: QueryClient): Promise<boolean> {
  try {
    const { response } = await backoffice.POST('/api/auth/sign-out');
    if (!response.ok) {
      return false;
    }
  } catch {
    return false;
  }

  await queryClient.cancelQueries();
  queryClient.removeQueries({ predicate: (query) => query.queryKey[0] !== sessionKey[0] });
  queryClient.setQueryData(sessionKey, signedOut);
  return true;
}
