import { QueryClient } from '@tanstack/react-query';
import { createMemoryHistory } from '@tanstack/react-router';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';

const origin = 'https://demo-07.demo.localhost';
const savedLocation = window.location;
let replace: ReturnType<typeof vi.fn>;

function serve(...answers: (number | 'offline')[]) {
  const sent: string[] = [];
  vi.stubGlobal('fetch', (request: Request) => {
    sent.push(
      `${request.method} ${new URL(request.url).pathname} ${request.headers.get('X-Visit-Code')}`,
    );
    const answer = answers.length > 1 ? answers.shift() : answers[0];
    return answer === 'offline'
      ? Promise.reject(new TypeError('Failed to fetch'))
      : Promise.resolve(new Response(null, { status: answer ?? 500 }));
  });
  return sent;
}

function open(path: string) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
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

test.each([
  ['/visit#code=abc', '/'],
  ['/visit#code=abc&to=manage', '/demo/start?persona=owner&next=%2Fmanage%2F'],
  ['/visit#code=abc&to=https%3A%2F%2Fevil.example', '/'],
])('%s lets the browser in and goes to %s', async (path, target) => {
  const sent = serve(204);

  open(path);

  await waitFor(() => expect(replace).toHaveBeenCalledWith(target));
  expect(sent).toEqual(['POST /api/auth/visit abc']);
});

test('an old code says what to do', async () => {
  serve(404);

  open('/visit#code=abc');

  expect(
    await screen.findByRole('heading', { name: 'This link doesn’t work any more' }),
  ).toBeVisible();
  expect(replace).not.toHaveBeenCalled();
});

test('without a code nothing is sent', async () => {
  const sent = serve(204);

  open('/visit');

  expect(
    await screen.findByRole('heading', { name: 'This link doesn’t work any more' }),
  ).toBeVisible();
  expect(sent).toEqual([]);
});

test('a lost connection can be tried again', async () => {
  const user = userEvent.setup();
  serve('offline', 204);

  open('/visit#code=abc');
  await user.click(await screen.findByRole('button', { name: 'Try again' }));

  await waitFor(() => expect(replace).toHaveBeenCalledWith('/'));
});
