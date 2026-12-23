import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { watchOrders } from '../../lib/realtime/live-updates';
import { kitchenQuery } from './orders-query';

const onBoard = new Set(['paid', 'preparing', 'ready', 'outForDelivery']);

/** Reads a store's orders again when one changes, and all of them when the connection is back; says whether it is live. */
export function useLiveOrders(storeId: string) {
  const queryClient = useQueryClient();
  const [live, setLive] = useState(false);

  useEffect(() => {
    const { queryKey } = kitchenQuery(storeId);
    const refresh = () => void queryClient.invalidateQueries({ queryKey });
    return watchOrders(storeId, {
      onChange: ({ orderId, status, etag }) => {
        const shown = queryClient.getQueryData(queryKey)?.orders.find(({ id }) => id === orderId);
        if (shown ? shown.etag !== etag : onBoard.has(status)) {
          refresh();
        }
      },
      onLive: (now) => {
        setLive(now);
        if (now) {
          refresh();
        }
      },
    });
  }, [queryClient, storeId]);

  return live;
}
