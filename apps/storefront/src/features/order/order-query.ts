import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { queryOptions } from '@tanstack/react-query';
import { readOrNull, storefront } from '../../shared/api';

export type TrackedOrder = StorefrontSchemas['TrackedOrderResponse'];
export type OrderStatus = TrackedOrder['status'];

const finished: OrderStatus[] = ['completed', 'delivered', 'cancelled', 'expired'];
/** Nothing more happens to it. */
export const isFinished = ({ status }: TrackedOrder) => finished.includes(status);

/** The order of a private link; null when there is none. */
export function orderQuery(token: string) {
  return queryOptions({
    queryKey: ['order', token],
    queryFn: async () =>
      readOrNull(await storefront.POST('/api/storefront/orders/tracking', { body: { token } })),
    // Whether or not the live connection works.
    refetchInterval: ({ state }) => (state.data && !isFinished(state.data) ? 30_000 : false),
  });
}
