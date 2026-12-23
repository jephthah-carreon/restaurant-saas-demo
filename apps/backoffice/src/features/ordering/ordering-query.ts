import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type StoreOrdering = BackofficeSchemas['StoreOrderingResponse'];

export function orderingQuery(storeId: string) {
  return queryOptions({
    queryKey: ['ordering', storeId] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/ordering', {
          params: { path: { storeId } },
        }),
      ),
    // The form starts from what is read first, so opening the page again must not start from old settings.
    gcTime: 0,
  });
}
