import { createMemoryHistory, type RouterHistory } from '@tanstack/react-router';
import { render } from '@testing-library/react';
import { afterEach, expect, vi } from 'vitest';
import { App } from '../App';
import { createAppRouter } from '../router';
import { createQueryClient } from '../shared/query-client';
import type { Me } from '../shared/session';

let current: ReturnType<typeof createAppRouter> | undefined;

// A page still loading when the last test ends would touch a window that is gone.
afterEach(async () => {
  const router = current;
  current = undefined;
  await vi.waitFor(() => expect(router?.state.isLoading ?? false).toBe(false), {
    timeout: 20_000,
  });
}, 30_000);

type Reply = Response | ((request: Request) => Response | Promise<Response>);

export interface Sent {
  method: string;
  path: string;
  body: unknown;
}

export const chicago = { id: '0b0f7c1e-0000-4000-8000-000000000001', name: 'Chicago' };
export const austin = { id: '0b0f7c1e-0000-4000-8000-000000000002', name: 'Austin' };

export const owner: Me = {
  membershipId: '0b0f7c1e-0000-4000-8000-00000000000a',
  displayName: 'Olive Owner',
  restaurant: 'Harbor Grill',
  role: { id: '0b0f7c1e-0000-4000-8000-00000000000b', name: 'Owner' },
  permissions: ['audit.read', 'settings.read'],
  stores: { allStores: true, storeIds: [], open: [austin, chicago] },
  features: ['devices', 'delivery'],
  version: '1',
  demo: null,
  support: null,
};

export const signedOutReply = () => new Response(null, { status: 401 });

/** Answers the app's API calls from `routes` ("METHOD /path" → reply, or replies in order); the last one repeats. */
export function serve(routes: Record<string, Reply | Reply[]>) {
  const sent: Sent[] = [];
  const queues = new Map(
    Object.entries(routes).map(([key, reply]) => [
      key,
      Array.isArray(reply) ? [...reply] : [reply],
    ]),
  );
  vi.stubGlobal('fetch', async (request: Request) => {
    const { pathname } = new URL(request.url);
    if (pathname === '/api/auth/csrf-token') {
      return new Response(null, { status: 204 });
    }

    const text = request.method === 'GET' ? '' : await request.clone().text();
    const isJson = request.headers.get('Content-Type')?.includes('json');
    sent.push({
      method: request.method,
      path: pathname,
      body: text ? (isJson ? JSON.parse(text) : text) : undefined,
    });
    const queue = queues.get(`${request.method} ${pathname}`);
    const reply = queue && queue.length > 1 ? queue.shift() : queue?.[0];
    if (!reply) {
      throw new Error(`No reply set for ${request.method} ${pathname}`);
    }

    return typeof reply === 'function' ? reply(request) : reply.clone();
  });
  return sent;
}

export function problem(status: number, code: string, extra: Record<string, unknown> = {}) {
  return Response.json(
    { status, code, ...extra },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  );
}

/** Renders the app at `path` as the browser shows it, `/manage/` included. */
export function open(
  path: string,
  history: RouterHistory = createMemoryHistory({ initialEntries: [path] }),
) {
  const queryClient = createQueryClient();
  const router = createAppRouter(queryClient, history);
  render(<App queryClient={queryClient} router={router} />);
  current = router;
  return { queryClient, history };
}
