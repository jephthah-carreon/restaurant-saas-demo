import { expect, test, vi } from 'vitest';
import { whenLoaded } from './when-loaded';

const settled = () => new Promise((resolve) => setTimeout(resolve, 0));

test('it stops what it started, also when that starts only after it was stopped', async () => {
  const ended = vi.fn();
  const stop = whenLoaded(() => Promise.resolve(ended));
  await settled();
  expect(ended).not.toHaveBeenCalled();
  stop();
  expect(ended).toHaveBeenCalledOnce();

  whenLoaded(() => Promise.resolve(ended))();
  await settled();
  expect(ended).toHaveBeenCalledTimes(2);
});

test('code that cannot be loaded leaves the page as it is', async () => {
  const stop = whenLoaded(() => Promise.reject(new Error('gone')));
  await settled();
  expect(stop).not.toThrow();
});
