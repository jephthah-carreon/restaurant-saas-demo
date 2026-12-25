import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { infiniteQueryOptions, queryOptions } from '@tanstack/react-query';
import { backoffice, ProblemError, read } from '../../shared/api';

export type Customer = BackofficeSchemas['CustomerResponse'];
export type CustomerOrder = BackofficeSchemas['CustomerOrderResponse'];

/** Everything read about customers. */
export const customersKey = ['customers'] as const;

/** What was searched for last, kept for coming back from a customer. It is in no address, since it can be a name. */
export const searchKey = [...customersKey, 'searched'] as const;

const isRefusal = (error: Error) => error instanceof ProblemError && error.status === 403;

const paged = {
  initialPageParam: '',
  staleTime: 0,
  getNextPageParam: (page: { nextCursor?: string | null }) => page.nextCursor ?? undefined,
  // Coming back to the tab would reload every page already loaded, one after another.
  refetchOnWindowFocus: false,
  networkMode: 'always',
  // A permission taken away mid-session shows the refusal page, as other screens do.
  throwOnError: isRefusal,
} as const;

export function customersQuery(search: string) {
  return infiniteQueryOptions({
    ...paged,
    queryKey: [...customersKey, 'list', search] as const,
    queryFn: async ({ pageParam }) =>
      read(
        await backoffice.POST('/api/backoffice/customers/search', {
          body: { ...(search ? { search } : {}), ...(pageParam ? { cursor: pageParam } : {}) },
        }),
      ),
  });
}

export function customerQuery(customerId: string) {
  return queryOptions({
    queryKey: [...customersKey, 'one', customerId] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/customers/{customerId}', {
          params: { path: { customerId } },
        }),
      ),
    networkMode: 'always',
    throwOnError: isRefusal,
  });
}

/** Their orders in the stores the member works in, the latest first. */
export function customerOrdersQuery(customerId: string) {
  return infiniteQueryOptions({
    ...paged,
    queryKey: [...customersKey, 'orders', customerId] as const,
    queryFn: async ({ pageParam }) =>
      read(
        await backoffice.GET('/api/backoffice/customers/{customerId}/orders', {
          params: {
            path: { customerId },
            query: pageParam ? { cursor: pageParam } : {},
          },
        }),
      ),
  });
}
