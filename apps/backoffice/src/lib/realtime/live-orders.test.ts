import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { watchOrders, type OrderChange } from './live-orders';

const change: OrderChange = {
  storeId: 'austin',
  orderId: 'o1',
  number: 12,
  status: 'paid',
  etag: '"1"',
};

const hub = vi.hoisted(() => ({
  start: vi.fn<() => Promise<void>>(),
  stop: vi.fn(() => Promise.resolve()),
  invoke: vi.fn<(method: string, storeId: string) => Promise<boolean>>(),
  closed: () => {},
  handlers: new Map<string, (message: unknown) => void>(),
}));

vi.mock('@microsoft/signalr', async (original) => ({
  ...(await original<typeof import('@microsoft/signalr')>()),
  HubConnectionBuilder: class {
    withUrl() {
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      return {
        start: hub.start,
        stop: hub.stop,
        invoke: hub.invoke,
        on: (name: string, handler: (message: unknown) => void) => hub.handlers.set(name, handler),
        onclose: (handler: () => void) => (hub.closed = handler),
      };
    }
  },
}));

beforeEach(() => {
  vi.useFakeTimers();
  hub.start.mockReset().mockResolvedValue(undefined);
  hub.stop.mockClear();
  hub.invoke.mockReset().mockResolvedValue(true);
});

afterEach(() => vi.useRealTimers());

function watch() {
  const onChange = vi.fn<(change: OrderChange) => void>();
  const onLive = vi.fn<(live: boolean) => void>();
  return { onChange, onLive, stop: watchOrders('austin', { onChange, onLive }) };
}

test('it is live once the server lets it watch the store, and passes changes on', async () => {
  const { onChange, onLive, stop } = watch();
  await vi.advanceTimersByTimeAsync(0);
  hub.handlers.get('OrderChanged')?.(change);

  expect(hub.invoke).toHaveBeenCalledWith('WatchOrders', 'austin');
  expect(onLive.mock.calls).toEqual([[true]]);
  expect(onChange).toHaveBeenCalledWith(change);
  stop();
});

test('a store it may not watch is never live', async () => {
  hub.invoke.mockResolvedValue(false);
  const { onLive, stop } = watch();
  await vi.advanceTimersByTimeAsync(0);

  expect(onLive).not.toHaveBeenCalledWith(true);
  stop();
});

test('a closed connection is opened and watched again, sooner at first and then every 30 seconds', async () => {
  const { onLive, stop } = watch();
  await vi.advanceTimersByTimeAsync(0);
  hub.start.mockRejectedValue(new Error('offline'));
  hub.closed();
  expect(onLive).toHaveBeenLastCalledWith(false);

  await vi.advanceTimersByTimeAsync(1_000);
  expect(hub.start).toHaveBeenCalledTimes(2);
  await vi.advanceTimersByTimeAsync(120_000);
  const tries = hub.start.mock.calls.length;
  expect(tries).toBeGreaterThan(4);
  expect(tries).toBeLessThan(9);

  hub.start.mockResolvedValue(undefined);
  await vi.advanceTimersByTimeAsync(31_000);
  expect(onLive).toHaveBeenLastCalledWith(true);
  expect(hub.invoke).toHaveBeenCalledTimes(2);
  stop();
});

test('stopping ends the connection for good, also while it connects', async () => {
  let started = () => {};
  hub.start.mockReturnValue(new Promise((resolve) => (started = resolve)));
  const { onChange, onLive, stop } = watch();
  stop();
  started();
  await vi.advanceTimersByTimeAsync(0);
  hub.handlers.get('OrderChanged')?.(change);
  hub.closed();
  await vi.advanceTimersByTimeAsync(60_000);

  expect(hub.stop).toHaveBeenCalled();
  expect(hub.start).toHaveBeenCalledTimes(1);
  expect(onLive).not.toHaveBeenCalled();
  expect(onChange).not.toHaveBeenCalled();
});
