import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

/** What a store has work on, and how many milliseconds this device's clock is ahead of the server's. */
export type Kitchen = BackofficeSchemas['KitchenResponse'] & { clockAhead: number };
export type KitchenOrder = BackofficeSchemas['KitchenOrderResponse'];
export type Order = BackofficeSchemas['OrderResponse'];
export type OrderStatus = BackofficeSchemas['OrderStatus'];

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
        await backoffice.GET('/api/backoffice/stores/{storeId}/orders', {
          params: { path: { storeId }, query: { status: 'awaitingPayment' } },
        }),
      ),
    refetchInterval: 30_000,
    networkMode: 'always',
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
  });
}
