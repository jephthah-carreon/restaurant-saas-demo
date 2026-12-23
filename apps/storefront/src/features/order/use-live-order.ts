import { whenLoaded } from '@demo/ui/lib/realtime/when-loaded';
import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { orderQuery } from './order-query';

/** Reads the order again when the store changes it, until it is finished. */
export function useLiveOrder(token: string, isActive: boolean) {
  const queryClient = useQueryClient();
  useEffect(() => {
    if (!isActive) {
      return;
    }

    return whenLoaded(async () => {
      const { watchOrder } = await import('../../lib/realtime/live-order');
      return watchOrder(token, () => {
        void queryClient.invalidateQueries({ queryKey: orderQuery(token).queryKey });
      });
    });
  }, [queryClient, token, isActive]);
}
