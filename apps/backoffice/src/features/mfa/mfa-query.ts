import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions, useQueryClient } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';
import { useWrite } from '../../shared/use-write';

export type MfaStatus = BackofficeSchemas['MfaStatusResponse'];

export function mfaQuery() {
  return queryOptions({
    queryKey: ['mfa'],
    queryFn: async () => read(await backoffice.GET('/api/auth/mfa')),
  });
}

/** Writes to the person's MFA; a refusal can mean it changed elsewhere, so the status is read again. */
export function useMfaWrite(onRefused?: () => void) {
  const queryClient = useQueryClient();
  return useWrite({
    onRefused: () => {
      onRefused?.();
      void queryClient.invalidateQueries({ queryKey: mfaQuery().queryKey });
    },
  });
}
