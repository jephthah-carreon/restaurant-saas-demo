import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { infiniteQueryOptions, keepPreviousData, queryOptions } from '@tanstack/react-query';
import { backoffice, ProblemError, read } from '../../shared/api';

/** What a store has work on, and how many milliseconds this device's clock is ahead of the server's. */
export type Kitchen = BackofficeSchemas['KitchenResponse'] & { clockAhead: number };
export type KitchenOrder = BackofficeSchemas['KitchenOrderResponse'];
export type Order = BackofficeSchemas['OrderResponse'];
export type OrderStatus = BackofficeSchemas['OrderStatus'];
export type OrderSummary = BackofficeSchemas['OrderSummaryResponse'];
export type Payment = Order['payments'][number];
export type Refund = Order['refunds'][number];

export interface OrderFilterValues {
  search?: string;
  status?: OrderStatus;
  from?: string;
  to?: string;
  refundFailed?: true;
}

/** Everything read about a store's orders. */
export const ordersKey = (storeId: string) => ['orders', storeId] as const;

export function kitchenQuery(storeId: string) {
  return queryOptions({
    queryKey: [...ordersKey(storeId), 'kitchen'] as const,
    queryFn: async (): Promise<Kitchen> => {
      const result = await backoffice.GET('/api/backoffice/stores/{storeId}/orders/kitchen', {
        params: { path: { storeId } },
      });
      const answeredAt = Date.parse(result.response.headers.get('Date') ?? '');
      return { ...read(result), clockAhead: answeredAt ? Date.now() - answeredAt : 0 };
    },
    // What makes up for a live change that never came (D11.1 (4)), also in a tab behind another, which can still sound.
    refetchInterval: 30_000,
    refetchIntervalInBackground: true,
    // Without a network this fails and the board says so, instead of waiting in silence.
    networkMode: 'always',
    // Opening the page again starts from what is there now, so only what comes in later is new.
    gcTime: 0,
  });
}

/** The orders that wait for their payment, newest first. The kitchen gets them once they are paid. */
export function unpaidQuery(storeId: string) {
  return queryOptions({
    queryKey: [...ordersKey(storeId), 'unpaid'] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/orders/unpaid', {
          params: { path: { storeId } },
        }),
      ),
    refetchInterval: 30_000,
    networkMode: 'always',
  });
}

/** All of a store's orders, newest first. Not live: read when the page opens, for other filters and after a change. */
export function allOrdersQuery(storeId: string, filters: OrderFilterValues) {
  return infiniteQueryOptions({
    queryKey: [...ordersKey(storeId), 'all', filters] as const,
    queryFn: async ({ pageParam }) =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/orders', {
          params: {
            path: { storeId },
            query: { ...filters, ...(pageParam ? { cursor: pageParam } : {}) },
          },
        }),
      ),
    initialPageParam: '',
    // Going back to an earlier search reads it again.
    staleTime: 0,
    getNextPageParam: (page) => page.nextCursor ?? undefined,
    // Coming back to the tab would reload every page already loaded, one after another.
    refetchOnWindowFocus: false,
    networkMode: 'always',
    // A permission taken away mid-session shows the refusal page, as other screens do.
    throwOnError: (error) => error instanceof ProblemError && error.status === 403,
  });
}

/** One order. `version` is what the board shows of it, so that another version is read again. */
export function orderQuery(storeId: string, orderId: string, version: string | undefined) {
  return queryOptions({
    queryKey: [...ordersKey(storeId), 'order', orderId, version] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/orders/{orderId}', {
          params: { path: { storeId, orderId } },
        }),
      ),
    networkMode: 'always',
    placeholderData: keepPreviousData,
    // The provider confirms a refund a little later, and no other change of the order tells. One that takes longer than
    // about ten minutes isn't asked about any more, or a forgotten dialog would keep the session open.
    refetchInterval: ({ state }) =>
      state.dataUpdateCount < 60 && state.data?.refunds.some(({ status }) => status === 'pending')
        ? 10_000
        : false,
  });
}
