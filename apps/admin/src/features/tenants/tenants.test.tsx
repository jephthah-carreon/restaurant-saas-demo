import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const harbor = {
  id: '1',
  slug: 'harbor-grill',
  name: 'Harbor Grill',
  status: 'active',
  market: 'us',
  isSeeded: true,
  storeCount: 2,
  etag: '"AAAAAAAAB9E="',
};

test('signed-out visitors go to sign-in and come back to the page they asked for', async () => {
  serve({ 'GET /api/platform/auth/session': new Response(null, { status: 401 }) });
  const { router } = open('/');

  await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), wait);
  expect(router.state.location.search).toEqual({ next: '/' });
});

test('a session that still needs MFA goes to setup', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json({ ...fullSession, mfaSetupRequired: true }),
  });
  const { router } = open('/');

  await waitFor(() => expect(router.state.location.pathname).toBe('/mfa-setup'), wait);
});

test('staff see their name, when the session ends, and the tenants', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json(fullSession),
    'GET /api/platform/tenants': Response.json({ tenants: [harbor] }),
  });
  open('/');

  const table = await screen.findByRole('table', { name: 'Tenants' }, wait);
  expect(within(table).getAllByRole('row')[1]).toHaveTextContent(
    'Harbor Grillharbor-grillUS2Active',
  );
  const nav = screen.getByRole('navigation', { name: 'Admin' });
  expect(within(nav).getByText('Avery Staff')).toBeVisible();
  expect(within(nav).getByText(/^Session ends /)).toBeVisible();
});

test('no tenants shows the empty message', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json(fullSession),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
  });
  open('/');

  expect(await screen.findByText('No tenants yet.', {}, wait)).toBeVisible();
});

test('a failed load says so', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json(fullSession),
    'GET /api/platform/tenants': new Response(null, { status: 500 }),
  });
  open('/');

  expect(await screen.findByRole('alert', {}, wait)).toHaveTextContent(
    "The tenant list didn't load.",
  );
});

test('a session that ends after the list loaded sends the user to sign in and back', async () => {
  serve({
    'GET /api/platform/auth/session': [
      Response.json(fullSession),
      new Response(null, { status: 401 }),
    ],
    'GET /api/platform/tenants': [
      Response.json({ tenants: [harbor] }),
      new Response(null, { status: 401 }),
    ],
  });
  const { router, queryClient } = open('/?page=2');
  expect(await screen.findByRole('cell', { name: 'harbor-grill' }, wait)).toBeVisible();

  await queryClient.refetchQueries({ queryKey: ['platform', 'tenants'] });

  await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), wait);
  expect(router.state.location.search).toEqual({ next: '/?page=2' });
});

test('a session check that comes back signed out sends the user to sign in', async () => {
  serve({
    'GET /api/platform/auth/session': [
      Response.json(fullSession),
      new Response(null, { status: 401 }),
    ],
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
  });
  const { router, queryClient } = open('/');
  await screen.findByRole('button', { name: 'Sign out' }, wait);

  await queryClient.refetchQueries({ queryKey: ['platform', 'session'] });

  await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), wait);
});

test('a failed sign-out says so and stays', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/platform/auth/session': Response.json(fullSession),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'POST /api/platform/auth/sign-out': new Response(null, { status: 500 }),
  });
  const { router } = open('/');

  await user.click(await screen.findByRole('button', { name: 'Sign out' }, wait));

  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't sign out.");
  expect(router.state.location.pathname).toBe('/');
});

test('sign out ends the session and goes to sign-in', async () => {
  const user = userEvent.setup();
  const sent = serve({
    'GET /api/platform/auth/session': [
      Response.json(fullSession),
      new Response(null, { status: 401 }),
    ],
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'POST /api/platform/auth/sign-out': new Response(null, { status: 204 }),
  });
  const { router } = open('/');

  await user.click(await screen.findByRole('button', { name: 'Sign out' }, wait));

  await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), wait);
  expect(sent.some((request) => request.path === '/api/platform/auth/sign-out')).toBe(true);
  expect(router.state.location.search).toEqual({ next: '/' });
});

test('a next that leaves the host is ignored after sign-in', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json(fullSession),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
  });
  const { router } = open('/sign-in?next=%2F%2Fevil.test');

  await waitFor(() => expect(router.state.location.pathname).toBe('/'), wait);
});
