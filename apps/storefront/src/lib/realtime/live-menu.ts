import { stayConnected, webSocketOnly } from '@demo/ui/lib/realtime/live-connection';
import { whenUsed } from './when-used';

/** Pages wait up to this long, so one edit doesn't bring every open page at the same moment. */
const spread = 1_000;
/** One edit after the other is read together, so guests behind one address stay under its limits. */
const gap = 5_000;

/**
 * Says that a store's menu, prices or hours may be different, until the returned function is called. Without a store it
 * is about the list of them.
 */
export function watchMenu(storeSlug: string | null, onChange: () => void): () => void {
  let lastRead = -Infinity;
  let timer: ReturnType<typeof setTimeout> | undefined;

  function changed() {
    timer ??= setTimeout(
      () => {
        timer = undefined;
        lastRead = Date.now();
        onChange();
      },
      Math.max(Math.random() * spread, lastRead + gap - Date.now()),
    );
  }

  const connection = stayConnected('/hubs/storefront', {
    // A web socket or nothing: without one the page still reads the menu again every minute.
    transport: webSocketOnly,
    messages: { MenuChanged: changed },
    onOpen: async ({ call }) => {
      await (storeSlug === null ? call('WatchStores') : call('WatchStore', storeSlug));
      // What changed since the page read it wasn't sent here.
      changed();
    },
    whenWanted: whenUsed,
  });

  return () => {
    clearTimeout(timer);
    connection.stop();
  };
}
