import { QueryClient } from '@tanstack/react-query';
import { createMemoryHistory, type RouterHistory } from '@tanstack/react-router';
import { render } from '@testing-library/react';
import { afterEach, expect, vi } from 'vitest';
import { App } from '../App';
import { createAppRouter } from '../router';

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
  ifMatch?: string;
}

export const fullSession = {
  email: 'staff@demo.test',
  displayName: 'Avery Staff',
  mfaSetupRequired: false,
  expiresAt: '2026-12-18T18:42:00Z',
  stepUpUntil: null,
  isDemo: false,
};

export const plans = [
  { key: 'starter', name: 'Starter', maxStores: 1, maxStaff: 10, maxDevices: 2 },
  { key: 'standard', name: 'Standard', maxStores: 5, maxStaff: 25, maxDevices: 10 },
  { key: 'business', name: 'Business', maxStores: 25, maxStaff: 250, maxDevices: 100 },
];

export const standardPlan = {
  plan: plans[1],
  stores: 2,
  staff: 4,
  devices: 3,
  features: [
    { key: 'devices', enabled: true },
    { key: 'promo-codes', enabled: true },
    { key: 'delivery', enabled: true },
  ],
  etag: '"AAAAAAAAB9E="',
};

export const tenantPayments = {
  account: {
    market: 'us',
    provider: 'Stripe',
    providerAccountId: 'acct_demo_us',
    mode: 'test',
    currency: 'USD',
    apiVersion: '2026-11-18.endive',
    secretKeyRef: 'Payments:Stripe:US:SecretKey',
    webhookSecretRef: 'Payments:Stripe:US:WebhookSecret',
  },
  currency: 'USD',
  notice:
    "Demo: payments go to the platform's test account. In production each restaurant would connect its own Stripe account.",
  stores: [],
};

/**
 * Answers the app's API calls from `routes` ("METHOD /path" → reply); the token endpoint always answers 204, and there
 * are no open support sessions or devices, and the payment settings are the US defaults, unless a test sets some.
 */
export function serve(routes: Record<string, Reply | Reply[]>) {
  const sent: Sent[] = [];
  const queues = new Map(
    Object.entries<Reply | Reply[]>({
      'GET /api/platform/support-sessions': Response.json({ sessions: [] }),
      'GET /api/platform/tenants/t1/devices': Response.json({ devices: [] }),
      'GET /api/platform/tenants/t1/payments': Response.json(tenantPayments),
      ...routes,
    }).map(([key, reply]) => [key, Array.isArray(reply) ? [...reply] : [reply]]),
  );
  vi.stubGlobal('fetch', async (request: Request) => {
    const path = new URL(request.url).pathname;
    const key = `${request.method} ${path}`;
    const text = request.method === 'GET' ? '' : await request.clone().text();
    if (path !== '/api/platform/auth/csrf-token') {
      sent.push({
        method: request.method,
        path,
        body: text ? JSON.parse(text) : undefined,
        ...(request.headers.has('If-Match') ? { ifMatch: request.headers.get('If-Match')! } : {}),
      });
    }

    if (path === '/api/platform/auth/csrf-token') {
      return new Response(null, { status: 204 });
    }

    const queue = queues.get(key);
    if (!queue || queue.length === 0) {
      throw new Error(`No reply set for ${key}`);
    }

    const reply = queue.length > 1 ? queue.shift()! : queue[0]!;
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

/** Renders the app at `path`; returns the router so tests can read where it went. */
export function open(
  path: string,
  history: RouterHistory = createMemoryHistory({ initialEntries: [path] }),
) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createAppRouter(queryClient, history);
  render(<App queryClient={queryClient} router={router} />);
  current = router;
  return { router, queryClient };
}
