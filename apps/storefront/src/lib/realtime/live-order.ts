import { stayConnected, webSocketOnly } from '@demo/ui/lib/realtime/live-connection';
import { whenUsed } from './when-used';

/** Says that an order may have changed, until the returned function is called. */
export function watchOrder(token: string, onChange: () => void): () => void {
  const connection = stayConnected('/hubs/storefront', {
    // A web socket or nothing: without one the page still asks every half minute.
    transport: webSocketOnly,
    messages: { OrderChanged: onChange },
    onOpen: async ({ call }) => {
      await call('WatchOrder', token);
      // What changed since the page read it wasn't sent here.
      onChange();
    },
    whenWanted: whenUsed,
  });
  return connection.stop;
}
