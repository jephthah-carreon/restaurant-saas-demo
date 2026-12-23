import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { stayConnected, type LiveConnection } from '@demo/ui/lib/realtime/live-connection';
import { ApiHttpClient } from './http-client';

/** An order is new or changed. It is a prompt to read the order again, not the order. */
export interface OrderChange {
  storeId: string;
  orderId: string;
  number: number;
  status: BackofficeSchemas['OrderStatus'];
  etag: string;
}

interface OrderWatcher {
  storeId: string;
  onChange: (change: OrderChange) => void;
  /** Whether changes come in; whatever happened while they didn't has to be read again. */
  onLive: (live: boolean) => void;
}

interface AccessWatcher {
  onOpen: () => void;
  onClose: () => void;
}

/** Signing out here closes the connection as well, and is done by then. */
const askAfterClose = 1_000;

const orders = new Set<OrderWatcher>();
const access = new Set<AccessWatcher>();
/** The one connection of the app, open for as long as something watches. */
let connection: LiveConnection | undefined;

/** Tells of changes to a store's orders until the returned function is called. */
export function watchOrders(storeId: string, watcher: Omit<OrderWatcher, 'storeId'>): () => void {
  const added = { storeId, ...watcher };
  orders.add(added);
  const open = join();
  if (open.isOpen()) {
    watch(open, added).catch(open.restart);
  }

  return () => {
    orders.delete(added);
    if (open.isOpen() && ![...orders].some((other) => other.storeId === storeId)) {
      // When this fails the connection is gone, and so is the watching.
      open.call('StopWatchingOrders', storeId).catch(() => {});
    }

    leave();
  };
}

/**
 * Says when to ask again what the member may do, until the returned function is called. The server closes the
 * connection when that changes (D11.1 (3)), and a change while it was closed is noticed once it is back.
 */
export function watchAccess(onDoubt: () => void): () => void {
  let timer: ReturnType<typeof setTimeout> | undefined;
  const added = {
    onOpen: () => {
      clearTimeout(timer);
      onDoubt();
    },
    onClose: () => {
      clearTimeout(timer);
      timer = setTimeout(onDoubt, askAfterClose);
    },
  };
  access.add(added);
  join();
  return () => {
    clearTimeout(timer);
    access.delete(added);
    leave();
  };
}

function join() {
  connection ??= stayConnected('/hubs/backoffice', {
    transport: { httpClient: new ApiHttpClient() },
    messages: {
      OrderChanged: (change: OrderChange) => {
        for (const { storeId, onChange } of orders) {
          if (storeId === change.storeId) {
            onChange(change);
          }
        }
      },
    },
    onOpen: async (open) => {
      access.forEach(({ onOpen }) => onOpen());
      await Promise.all([...orders].map((watcher) => watch(open, watcher)));
    },
    onClose: () => {
      access.forEach(({ onClose }) => onClose());
      orders.forEach(({ onLive }) => onLive(false));
    },
  });
  return connection;
}

function leave() {
  if (orders.size === 0 && access.size === 0) {
    connection?.stop();
    connection = undefined;
  }
}

async function watch(open: LiveConnection, watcher: OrderWatcher) {
  if ((await open.call<boolean>('WatchOrders', watcher.storeId)) && orders.has(watcher)) {
    watcher.onLive(true);
  }
}
