import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, problem, serve } from '../test/serve';

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const wait = { timeout: 10_000 };

test.each([
  ['/health', 'Health', Response.json(fullSession)],
  ['/sign-in', 'Sign in to the admin app', new Response(null, { status: 401 })],
])('a failed session check on %s can be tried again', async (path, heading, answer) => {
  serve({
    'GET /api/platform/auth/session': [problem(500, 'server.unexpected'), answer],
    'GET /api/platform/health': problem(500, 'server.unexpected'),
  });
  open(path);

  expect(await screen.findByRole('heading', { name: "This page didn't load" }, wait)).toBeVisible();
  await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

  expect(await screen.findByRole('heading', { name: heading }, wait)).toBeVisible();
});

test('a page that broke on its data reads it again', async () => {
  const health = {
    checkedAt: '2026-12-20T09:00:00Z',
    jobs: [],
    problemRuns: [],
    outbox: { pending: 0, lagSeconds: 0, dead: 0 },
    email: { pending: 0, sent: 0, failed: 0 },
    migrations: { applied: 1, latest: 'Initial', pending: [] },
    rateLimits: { countedSince: '2026-12-20T07:00:00Z', limits: [] },
    backups: 'notSetUp',
  };
  vi.spyOn(console, 'error').mockImplementation(() => {});
  let answerSession = () => {};
  const slowSession = new Promise<Response>((resolve) => {
    answerSession = () => resolve(Response.json(fullSession));
  });
  serve({
    'GET /api/platform/auth/session': [Response.json(fullSession), () => slowSession],
    'GET /api/platform/health': [Response.json({ ...health, outbox: null }), Response.json(health)],
  });
  open('/health');

  await userEvent.click(await screen.findByRole('button', { name: 'Try again' }, wait));

  expect(screen.getByRole('navigation', { name: 'Admin' })).toBeVisible();
  answerSession();
  expect(await screen.findByRole('heading', { name: 'Health' }, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull();
});
