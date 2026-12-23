import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { ApiHttpClient } from './http-client';

/** An order is new or changed. It is a prompt to read the order again, not the order. */
export interface OrderChange {
  storeId: string;
  orderId: string;
  number: number;
  status: BackofficeSchemas['OrderStatus'];
  etag: string;
}

/** Waits before the next try, the last one from then on. A page that lost its access is let in again or not (D11.1 (3)). */
const waits = [500, 2_000, 10_000, 30_000];

/**
 * Tells of changes to a store's orders until the returned function is called. `onLive` says whether changes come in;
 * whatever happened while they didn't has to be read again.
 */
export function watchOrders(
  storeId: string,
  {
    onChange,
    onLive,
  }: { onChange: (change: OrderChange) => void; onLive: (live: boolean) => void },
): () => void {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/backoffice', { httpClient: new ApiHttpClient() })
    // A lost connection is expected and handled here, and isn't an error on the page.
    .configureLogging(LogLevel.None)
    .build();
  let stopped = false;
  let failures = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  connection.on('OrderChanged', (change: OrderChange) => {
    if (!stopped) {
      onChange(change);
    }
  });
  connection.onclose(() => {
    if (!stopped) {
      onLive(false);
      retry();
    }
  });

  function retry() {
    const wait = waits[Math.min(failures, waits.length - 1)] ?? 0;
    failures += 1;
    // Spread out, so that a restarted server isn't met by every page at once.
    timer = setTimeout(() => void open(), wait * (0.75 + Math.random() / 4));
  }

  async function open() {
    try {
      await connection.start();
    } catch {
      if (!stopped) {
        retry();
      }

      return;
    }

    if (stopped) {
      return;
    }

    try {
      if ((await connection.invoke<boolean>('WatchOrders', storeId)) && !stopped) {
        failures = 0;
        onLive(true);
      }
    } catch {
      // It closed in between, which is handled where it closes, or the server refused: then starting over is all there is.
      await connection.stop();
    }
  }

  void open();
  return () => {
    stopped = true;
    clearTimeout(timer);
    void connection.stop();
  };
}
