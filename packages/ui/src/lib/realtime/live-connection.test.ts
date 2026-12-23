import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { stayConnected } from './live-connection';

const hub = vi.hoisted(() => ({
  start: vi.fn<() => Promise<void>>(),
  stop: vi.fn(() => Promise.resolve()),
  invoke: vi.fn<(method: string, ...args: unknown[]) => Promise<unknown>>(),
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
  hub.handlers.clear();
});

afterEach(() => vi.useRealTimers());

function connect(whenWanted?: () => Promise<void>) {
  const onOpen = vi.fn<() => Promise<void>>(() => Promise.resolve());
  const onClose = vi.fn();
  const onMessage = vi.fn<(message: unknown) => void>();
  const connection = stayConnected('/hubs/any', {
    messages: { Changed: onMessage },
    onOpen,
    onClose,
    ...(whenWanted ? { whenWanted } : {}),
  });
  return { connection, onOpen, onClose, onMessage };
}

const later = (ms: number) => vi.advanceTimersByTimeAsync(ms);

test('it says when it is open, answers calls and passes messages on', async () => {
  const { connection, onOpen, onMessage } = connect();
  expect(connection.isOpen()).toBe(false);
  await later(0);
  hub.handlers.get('Changed')?.('news');

  expect(onOpen).toHaveBeenCalledOnce();
  expect(connection.isOpen()).toBe(true);
  expect(onMessage).toHaveBeenCalledWith('news');
  expect(await connection.call('Watch', 'austin')).toBe(true);
  expect(hub.invoke).toHaveBeenCalledWith('Watch', 'austin');
  connection.stop();
});

test('a closed connection is opened again, sooner at first and then every 30 seconds', async () => {
  const { connection, onOpen, onClose } = connect();
  await later(0);
  hub.start.mockRejectedValue(new Error('offline'));
  hub.closed();
  expect(onClose).toHaveBeenCalledOnce();
  expect(connection.isOpen()).toBe(false);

  await later(1_000);
  expect(hub.start).toHaveBeenCalledTimes(2);
  await later(120_000);
  const tries = hub.start.mock.calls.length;
  expect(tries).toBeGreaterThan(4);
  expect(tries).toBeLessThan(9);

  hub.start.mockResolvedValue(undefined);
  await later(31_000);
  expect(onOpen).toHaveBeenCalledTimes(2);
  connection.stop();
});

test('one the server closes right after opening is not tried again and again at once', async () => {
  hub.start.mockImplementation(() => {
    setTimeout(() => hub.closed(), 10);
    return Promise.resolve();
  });
  const { connection } = connect();

  await later(60_000);

  expect(hub.start.mock.calls.length).toBeLessThan(7);
  connection.stop();
});

test('one that was open for a while is back soon, however often it failed before', async () => {
  hub.start.mockRejectedValue(new Error('offline'));
  const { connection } = connect();
  await later(100_000);
  hub.start.mockResolvedValue(undefined);
  await later(31_000);
  await later(60_000);
  hub.start.mockClear();
  hub.closed();

  await later(500);
  expect(hub.start).toHaveBeenCalledOnce();
  connection.stop();
});

test('it starts over when what it asks once open fails', async () => {
  const { connection, onOpen } = connect();
  onOpen.mockRejectedValueOnce(new Error('refused'));
  await later(0);

  expect(hub.stop).toHaveBeenCalledOnce();
  connection.stop();
});

test('it waits with opening again until it is wanted', async () => {
  let want = () => {};
  const { connection } = connect(() => new Promise((resolve) => (want = resolve)));
  await later(0);
  hub.closed();
  await later(60_000);
  expect(hub.start).toHaveBeenCalledOnce();

  want();
  await later(500);
  expect(hub.start).toHaveBeenCalledTimes(2);
  connection.stop();
});

test('stopping ends it for good, also while it connects', async () => {
  let started = () => {};
  hub.start.mockReturnValue(new Promise((resolve) => (started = resolve)));
  const { connection, onOpen, onClose, onMessage } = connect();
  connection.stop();
  started();
  await later(0);
  hub.handlers.get('Changed')?.('news');
  hub.closed();
  await later(60_000);

  expect(hub.stop).toHaveBeenCalled();
  expect(hub.start).toHaveBeenCalledOnce();
  expect(onOpen).not.toHaveBeenCalled();
  expect(onClose).not.toHaveBeenCalled();
  expect(onMessage).not.toHaveBeenCalled();
});
