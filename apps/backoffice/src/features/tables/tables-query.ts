import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type StoreTables = BackofficeSchemas['StoreTablesResponse'];
export type StoreTable = BackofficeSchemas['StoreTableResponse'];

export function tablesQuery(storeId: string) {
  return queryOptions({
    queryKey: ['tables', storeId] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/tables', {
          params: { path: { storeId } },
        }),
      ),
  });
}
