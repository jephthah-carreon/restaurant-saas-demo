import { QueryClient } from '@tanstack/react-query';
import { createMemoryHistory } from '@tanstack/react-router';
import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from './App';
import { createAppRouter } from './router';

const origin = 'https://harbor-grill.demo.localhost';
const savedLocation = window.location;
let replace: ReturnType<typeof vi.fn>;
let sent: string[];

function serve(demoStatus: number) {
  sent = [];
  vi.stubGlobal('fetch', (request: Request) => {
    const url = new URL(request.url);
    sent.push(`${request.method} ${url.pathname}`);
    if (url.pathname === '/api/auth/csrf-token') {
      return Promise.resolve(new Response(null, { status: 204 }));
    }

    return Promise.resolve(
      demoStatus === 200
        ? Response.json({
            sessionId: crypto.randomUUID(),
            expiresAt: new Date().toISOString(),
            mfaSetupRequired: false,
          })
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

test('the page signs in as the persona through the API client, token first, then goes to next', async () => {
  serve(200);

  open('/demo/start?persona=manager&next=%2Fmanage%2Forders');

  await waitFor(() => expect(replace).toHaveBeenCalledWith('/manage/orders'));
  expect(sent).toEqual(['GET /api/auth/csrf-token', 'POST /api/auth/demo/manager']);
});

test('a next that leaves the host goes to the back office instead', async () => {
  serve(200);

  open('/demo/start?persona=owner&next=https%3A%2F%2Fevil.example%2F');

  await waitFor(() => expect(replace).toHaveBeenCalledWith('/manage/'));
});

test('a persona the restaurant does not have shows a message and stays', async () => {
  serve(404);

  open('/demo/start?persona=chef');

  expect(
    await screen.findByText("This demo sign-in isn't available. Go back and pick another persona."),
  ).toBeVisible();
  expect(replace).not.toHaveBeenCalled();
});

test('too many demo sign-ins asks to wait, not to pick something else', async () => {
  serve(429);

  open('/demo/start?persona=owner');

  expect(await screen.findByText(/^Too many demo sign-ins from your network/)).toBeVisible();
});
