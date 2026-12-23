import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type StoreHours = BackofficeSchemas['StoreHoursResponse'];
export type Day = BackofficeSchemas['DayOfWeek'];

export function hoursQuery(storeId: string) {
  return queryOptions({
    queryKey: ['hours', storeId] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/hours', {
          params: { path: { storeId } },
        }),
      ),
    // Whether the store is open changes by itself.
    refetchInterval: 60_000,
    // The form starts from what is read first, so opening the page again must not start from an old week.
    gcTime: 0,
  });
}
