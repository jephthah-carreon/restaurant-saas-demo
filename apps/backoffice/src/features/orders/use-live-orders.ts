import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { watchOrders } from '../../lib/realtime/live-updates';
import { kitchenQuery, unpaidQuery } from './orders-query';

const onBoard = new Set(['paid', 'preparing', 'ready', 'outForDelivery']);

/** Reads a store's orders again when one changes, and all of them when the connection is back; says whether it is live, or null until it has tried. */
export function useLiveOrders(storeId: string) {
  const queryClient = useQueryClient();
  const [live, setLive] = useState<boolean | null>(null);

  useEffect(() => {
    const { queryKey } = kitchenQuery(storeId);
    const { queryKey: unpaidKey } = unpaidQuery(storeId);
    const refresh = () => void queryClient.invalidateQueries({ queryKey });
    const refreshUnpaid = () => void queryClient.invalidateQueries({ queryKey: unpaidKey });
    return watchOrders(storeId, {
      onChange: ({ orderId, status, etag }) => {
        const shown = queryClient.getQueryData(queryKey)?.orders.find(({ id }) => id === orderId);
        // A read under way may have seen the order before this change.
        const isReading = (key: readonly unknown[]) =>
          queryClient.isFetching({ queryKey: key }) > 0;
        if (shown ? shown.etag !== etag : onBoard.has(status) || isReading(queryKey)) {
          refresh();
        }

        const waiting = queryClient
          .getQueryData(unpaidKey)
          ?.orders.find(({ id }) => id === orderId);
        if (
          waiting ? waiting.etag !== etag : status === 'awaitingPayment' || isReading(unpaidKey)
        ) {
          refreshUnpaid();
        }
      },
      onLive: (now) => {
        setLive(now);
        if (now) {
          refresh();
          refreshUnpaid();
        }
      },
    });
  }, [queryClient, storeId]);

  return live;
}
