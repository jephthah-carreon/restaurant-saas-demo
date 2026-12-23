import type { LiveConnection, LiveConnectionOptions } from '@demo/ui/lib/realtime/live-connection';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { watchMenu } from './live-menu';
import { whenUsed } from './when-used';

interface Fake {
  options: LiveConnectionOptions | undefined;
  connection: { call: ReturnType<typeof vi.fn>; stop: ReturnType<typeof vi.fn> };
}

const hub = vi.hoisted((): Fake => ({
  options: undefined,
  connection: { call: vi.fn(() => Promise.resolve(true)), stop: vi.fn() },
}));

vi.mock('@demo/ui/lib/realtime/live-connection', () => ({
  webSocketOnly: {},
  stayConnected: (_: string, options: LiveConnectionOptions) => {
    hub.options = options;
    return hub.connection;
  },
}));

beforeEach(() => {
  vi.useFakeTimers();
  hub.connection.call.mockClear();
  hub.connection.stop.mockClear();
});

afterEach(() => vi.useRealTimers());

const opened = () => hub.options?.onOpen(hub.connection as unknown as LiveConnection);
const changed = () => (hub.options?.messages.MenuChanged as () => void)();

test('it watches the store it shows, or all of them on the list', async () => {
  watchMenu('chicago', () => {});
  await opened();
  expect(hub.connection.call).toHaveBeenLastCalledWith('WatchStore', 'chicago');

  watchMenu(null, () => {});
  await opened();
  expect(hub.connection.call).toHaveBeenLastCalledWith('WatchStores');
});

test('it reads again whenever it is connected, because it may have missed a change', async () => {
  const onChange = vi.fn();
  watchMenu('chicago', onChange);
  await vi.advanceTimersByTimeAsync(10_000);
  expect(onChange).not.toHaveBeenCalled();

  await opened();
  await vi.advanceTimersByTimeAsync(1_000);
  expect(onChange).toHaveBeenCalledOnce();

  await vi.advanceTimersByTimeAsync(60_000);
  await opened();
  await vi.advanceTimersByTimeAsync(1_000);
  expect(onChange).toHaveBeenCalledTimes(2);
});

test('a change is read within a second, and one edit after the other at most every five', async () => {
  const onChange = vi.fn();
  watchMenu('chicago', onChange);
  changed();
  changed();
  await vi.advanceTimersByTimeAsync(1_000);
  expect(onChange).toHaveBeenCalledOnce();

  for (let edit = 0; edit < 10; edit++) {
    changed();
    await vi.advanceTimersByTimeAsync(1_000);
  }

  expect(onChange.mock.calls.length).toBeLessThanOrEqual(3);
  await vi.advanceTimersByTimeAsync(5_000);
  const read = onChange.mock.calls.length;
  await vi.advanceTimersByTimeAsync(60_000);
  expect(onChange).toHaveBeenCalledTimes(read);
});

test('nothing is read after it is stopped', async () => {
  const onChange = vi.fn();
  const stop = watchMenu('chicago', onChange);
  changed();
  stop();

  await vi.advanceTimersByTimeAsync(1_000);
  expect(onChange).not.toHaveBeenCalled();
  expect(hub.connection.stop).toHaveBeenCalledOnce();
});

test('a page nobody touched for 15 minutes connects again when it is used', async () => {
  const wanted = vi.fn();
  const { signal } = new AbortController();
  window.dispatchEvent(new Event('pointerdown'));
  await whenUsed(signal);

  await vi.advanceTimersByTimeAsync(15 * 60_000);
  void whenUsed(signal).then(wanted);
  await vi.advanceTimersByTimeAsync(60_000);
  expect(wanted).not.toHaveBeenCalled();

  window.dispatchEvent(new Event('keydown'));
  await vi.advanceTimersByTimeAsync(0);
  expect(wanted).toHaveBeenCalledOnce();
});

test('a stopped page is not waited for', async () => {
  const stopped = new AbortController();
  await vi.advanceTimersByTimeAsync(20 * 60_000);
  const waiting = whenUsed(stopped.signal);
  stopped.abort();

  await expect(waiting).resolves.toBeUndefined();
});
