import { QueryObserver } from '@tanstack/react-query';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { ProblemError, SessionEndedError } from './api';
import { createQueryClient } from './query-client';

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

async function attempts(error: Error) {
  const queryFn = vi.fn(() => Promise.reject(error));
  const observer = new QueryObserver(createQueryClient(), { queryKey: ['orders'], queryFn });
  const stop = observer.subscribe(() => {});
  await vi.advanceTimersByTimeAsync(60_000);
  stop();
  return queryFn.mock.calls.length;
}

test('a refused read is not sent again; one that failed is, once', async () => {
  expect(await attempts(new SessionEndedError())).toBe(1);
  expect(await attempts(new ProblemError(403, {}))).toBe(1);
  expect(await attempts(new ProblemError(500, {}))).toBe(2);
  expect(await attempts(new TypeError('Failed to fetch'))).toBe(2);
});
