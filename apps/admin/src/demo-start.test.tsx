import { QueryClient } from '@tanstack/react-query';
import { createMemoryHistory } from '@tanstack/react-router';
import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from './App';
import { createAppRouter } from './router';

const origin = 'https://admin.demo.localhost';
const savedLocation = window.location;
let replace: ReturnType<typeof vi.fn>;
let sent: string[];

function serve(demoStatus: number) {
  sent = [];
  vi.stubGlobal('fetch', (request: Request) => {
    const url = new URL(request.url);
    sent.push(`${request.method} ${url.pathname}`);
    if (url.pathname === '/api/platform/auth/csrf-token') {
      return Promise.resolve(new Response(null, { status: 204 }));
    }

    return Promise.resolve(
      demoStatus === 200
        ? Response.json({ mfaSetupRequired: false })
        : new Response(null, { status: demoStatus }),
    );
  });
}

function open(path: string) {
  const queryClient = new QueryClient();
  render(
    <App
      queryClient={queryClient}
      router={createAppRouter(queryClient, createMemoryHistory({ initialEntries: [path] }))}
    />,
  );
}

beforeEach(() => {
  replace = vi.fn();
  Object.defineProperty(window, 'location', {
    configurable: true,
    value: { ...savedLocation, origin, replace },
  });
});

afterEach(() => {
  Object.defineProperty(window, 'location', { configurable: true, value: savedLocation });
  vi.unstubAllGlobals();
});

test('the page signs in as a demo admin through the platform client, token first, then goes to next', async () => {
  serve(200);

  open('/demo/start?next=%2Ftenants');

  await waitFor(() => expect(replace).toHaveBeenCalledWith('/tenants'));
  expect(sent).toEqual(['GET /api/platform/auth/csrf-token', 'POST /api/platform/auth/demo']);
});

test('a next that leaves the host goes to the admin home instead', async () => {
  serve(200);

  open('/demo/start?next=%2F%2Fevil.example%2F');

  await waitFor(() => expect(replace).toHaveBeenCalledWith('/'));
});

test('with demo sign-in off the page shows a message and stays', async () => {
  serve(404);

  open('/demo/start');

  expect(
    await screen.findByText("The demo admin sign-in isn't available right now."),
  ).toBeVisible();
  expect(replace).not.toHaveBeenCalled();
});

test('too many demo sign-ins asks to wait, not to pick something else', async () => {
  serve(429);

  open('/demo/start');

  expect(await screen.findByText(/^Too many demo sign-ins from your network/)).toBeVisible();
});
