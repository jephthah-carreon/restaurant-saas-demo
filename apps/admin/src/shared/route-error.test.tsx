import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, problem, serve } from '../test/serve';

afterEach(() => vi.unstubAllGlobals());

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
