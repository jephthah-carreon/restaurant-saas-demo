import type { LiveConnection, LiveConnectionOptions } from '@demo/ui/lib/realtime/live-connection';
import { beforeEach, expect, test, vi } from 'vitest';
import { watchOrder } from './live-order';

interface Fake {
  url: string;
  options: LiveConnectionOptions | undefined;
  connection: { call: ReturnType<typeof vi.fn>; stop: ReturnType<typeof vi.fn> };
}

const hub = vi.hoisted((): Fake => ({
  url: '',
  options: undefined,
  connection: { call: vi.fn(() => Promise.resolve(true)), stop: vi.fn() },
}));

vi.mock('@demo/ui/lib/realtime/live-connection', () => ({
  webSocketOnly: { skipNegotiation: true },
  stayConnected: (url: string, options: LiveConnectionOptions) => {
    Object.assign(hub, { url, options });
    return hub.connection;
  },
}));

beforeEach(() => vi.clearAllMocks());

const opened = () => hub.options?.onOpen(hub.connection as unknown as LiveConnection);

test('the token is asked with, never put in the address', async () => {
  const onChange = vi.fn();
  const stop = watchOrder('abc', onChange);

  expect(hub.url).toBe('/hubs/storefront');
  expect(hub.options?.transport).toEqual({ skipNegotiation: true });
  await opened();
  expect(hub.connection.call).toHaveBeenCalledWith('WatchOrder', 'abc');
  // What changed since the page read it wasn't sent here.
  expect(onChange).toHaveBeenCalledOnce();

  (hub.options?.messages.OrderChanged as () => void)();
  expect(onChange).toHaveBeenCalledTimes(2);
  stop();
  expect(hub.connection.stop).toHaveBeenCalledOnce();
});
