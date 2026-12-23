import { stayConnected, webSocketOnly } from '@demo/ui/lib/realtime/live-connection';

/** The server ends a customer's connection after this long without a question, to free its place (D11.1 (7)). */
const idleAfter = 15 * 60_000;
/** Pages wait up to this long, so one edit doesn't bring every open page at the same moment. */
const spread = 1_000;
/** One edit after the other is read together, so guests behind one address stay under its limits. */
const gap = 5_000;

let lastUsed = Date.now();
const waiting = new Set<() => void>();

function noteUse() {
  lastUsed = Date.now();
  waiting.forEach((resume) => resume());
  waiting.clear();
}

for (const event of ['pointerdown', 'keydown', 'scroll', 'focus']) {
  window.addEventListener(event, noteUse, { capture: true, passive: true });
}

document.addEventListener('visibilitychange', () => {
  if (document.visibilityState === 'visible') {
    noteUse();
  }
});

/** Resolves once somebody uses the page: at once when they just did, or when it is stopped. */
export function whenUsed(stopped: AbortSignal): Promise<void> {
  if (Date.now() - lastUsed < idleAfter) {
    return Promise.resolve();
  }

  return new Promise((resolve) => {
    waiting.add(resolve);
    stopped.addEventListener(
      'abort',
      () => {
        waiting.delete(resolve);
        resolve();
      },
      { once: true },
    );
  });
}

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
