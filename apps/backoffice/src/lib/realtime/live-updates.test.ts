import type { LiveConnection, LiveConnectionOptions } from '@demo/ui/lib/realtime/live-connection';
import { beforeEach, expect, test, vi } from 'vitest';
import { watchAccess, watchOrders, type OrderChange } from './live-updates';

const change: OrderChange = {
  storeId: 'austin',
  orderId: 'o1',
  number: 12,
  status: 'paid',
  etag: '"1"',
};

vi.unmock('./live-updates');

interface Fake {
  options: LiveConnectionOptions | undefined;
  opened: number;
  isOpen: boolean;
  call: ReturnType<typeof vi.fn<(method: string, storeId: string) => Promise<boolean>>>;
  stop: ReturnType<typeof vi.fn>;
  restart: ReturnType<typeof vi.fn>;
}

const hub = vi.hoisted((): Fake => ({
  options: undefined,
  opened: 0,
  isOpen: false,
  call: vi.fn(),
  stop: vi.fn(),
  restart: vi.fn(),
}));

const connection = {
  isOpen: () => hub.isOpen,
  call: hub.call,
  stop: hub.stop,
  restart: hub.restart,
} as unknown as LiveConnection;

vi.mock('@demo/ui/lib/realtime/live-connection', () => ({
  stayConnected: (_: string, options: LiveConnectionOptions) => {
    hub.options = options;
    hub.opened += 1;
    return connection;
  },
}));

beforeEach(() => {
  hub.opened = 0;
  hub.isOpen = false;
  hub.call.mockReset().mockResolvedValue(true);
  hub.stop.mockClear();
  hub.restart.mockClear();
});

const settled = () => new Promise((resolve) => setTimeout(resolve, 0));

async function connected() {
  hub.isOpen = true;
  await hub.options?.onOpen(connection);
}

function closed() {
  hub.isOpen = false;
  hub.options?.onClose?.();
}

const say = (message: OrderChange) =>
  (hub.options?.messages.OrderChanged as (message: OrderChange) => void)(message);

function watch(storeId: string) {
  const onChange = vi.fn<(change: OrderChange) => void>();
  const onLive = vi.fn<(live: boolean) => void>();
  return { onChange, onLive, stop: watchOrders(storeId, { onChange, onLive }) };
}

test('a store is live once the server lets it be watched, and only its own changes are passed on', async () => {
  const austin = watch('austin');
  const boston = watch('boston');
  await connected();
  say(change);

  expect(hub.call.mock.calls).toEqual([
    ['WatchOrders', 'austin'],
    ['WatchOrders', 'boston'],
  ]);
  expect(austin.onLive.mock.calls).toEqual([[true]]);
  expect(austin.onChange).toHaveBeenCalledWith(change);
  expect(boston.onChange).not.toHaveBeenCalled();
  austin.stop();
  boston.stop();
});

test('a store it may not watch is never live', async () => {
  hub.call.mockResolvedValue(false);
  const { onLive, stop } = watch('austin');
  await connected();

  expect(onLive).not.toHaveBeenCalled();
  stop();
});

test('a closed connection is no longer live, and watches again once it is back', async () => {
  const { onLive, stop } = watch('austin');
  await connected();
  closed();
  expect(onLive).toHaveBeenLastCalledWith(false);

  await connected();
  expect(onLive).toHaveBeenLastCalledWith(true);
  expect(hub.call).toHaveBeenCalledTimes(2);
  stop();
});

test('the whole app shares one connection, which ends with the last one that needs it', async () => {
  const stopAccess = watchAccess(() => {});
  await connected();
  const { onLive, stop } = watch('austin');
  await settled();
  expect(hub.opened).toBe(1);
  expect(onLive).toHaveBeenCalledWith(true);

  stop();
  expect(hub.call).toHaveBeenLastCalledWith('StopWatchingOrders', 'austin');
  expect(hub.stop).not.toHaveBeenCalled();
  stopAccess();
  expect(hub.stop).toHaveBeenCalledOnce();
});

test('a store that could not be watched on an open connection starts it over', async () => {
  const stopAccess = watchAccess(() => {});
  await connected();
  hub.call.mockRejectedValueOnce(new Error('Too many calls'));
  const { stop } = watch('austin');
  await settled();

  expect(hub.restart).toHaveBeenCalledOnce();
  stop();
  stopAccess();
});

test('what the member may do is asked once connected, and a moment after the connection closed', async () => {
  vi.useFakeTimers();
  const onDoubt = vi.fn();
  const stop = watchAccess(onDoubt);
  await connected();
  expect(onDoubt).toHaveBeenCalledTimes(1);
  closed();
  await vi.advanceTimersByTimeAsync(1_000);
  expect(onDoubt).toHaveBeenCalledTimes(2);

  closed();
  await connected();
  await vi.advanceTimersByTimeAsync(1_000);
  expect(onDoubt).toHaveBeenCalledTimes(3);
  stop();
  vi.useRealTimers();
});

test('somebody who signs out here is not asked about: that closes the connection too', async () => {
  vi.useFakeTimers();
  const onDoubt = vi.fn();
  const stop = watchAccess(onDoubt);
  closed();
  await vi.advanceTimersByTimeAsync(200);
  stop();

  await vi.advanceTimersByTimeAsync(5_000);
  expect(onDoubt).not.toHaveBeenCalled();
  vi.useRealTimers();
});
