import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { fullSession, open, problem, serve } from '../../test/serve';

const wait = { timeout: 10_000 };
const me = {
  id: 's1',
  displayName: 'Avery Staff',
  email: 'staff@demo.test',
  mfaEnabled: true,
  isSuspended: false,
  isYou: true,
};
const blake = {
  id: 's2',
  displayName: 'Blake Ops',
  email: 'blake@demo.test',
  mfaEnabled: false,
  isSuspended: false,
  isYou: false,
};
const session = { 'GET /api/platform/auth/session': Response.json(fullSession) };
const list = { 'GET /api/platform/staff': Response.json({ staff: [me, blake] }) };

test('the list shows each person, with no actions on yourself', async () => {
  serve({ ...session, ...list });
  open('/staff');

  expect(await screen.findByText('Avery Staff (you)', {}, wait)).toBeVisible();
  expect(screen.getByText(/blake@demo.test, active, MFA not set up/)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Suspend: Blake Ops' })).toBeVisible();
  expect(screen.queryByRole('button', { name: /Avery Staff/ })).not.toBeInTheDocument();
});

test('a demo admin gets no actions', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo: true }),
    ...list,
  });
  open('/staff');

  expect(await screen.findByText('Blake Ops', {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: /Blake Ops/ })).not.toBeInTheDocument();
});

test('suspending asks first, then shows the person as suspended', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    ...list,
    'POST /api/platform/staff/s2/suspend': Response.json({ ...blake, isSuspended: true }),
  });
  open('/staff');

  await user.click(await screen.findByRole('button', { name: 'Suspend: Blake Ops' }, wait));
  expect(sent.filter((request) => request.method === 'POST')).toEqual([]);
  await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Suspend' }));

  expect(await screen.findByText('Suspended Blake Ops.', {}, wait)).toBeVisible();
  expect(screen.getByText(/blake@demo.test, suspended/)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Unsuspend: Blake Ops' })).toBeVisible();
});

test('a refusal shows its reason', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    ...list,
    'POST /api/platform/staff/s2/sign-out': problem(409, 'conflict', {
      detail: 'The account changed at the same time. Try again.',
    }),
  });
  open('/staff');

  await user.click(await screen.findByRole('button', { name: 'End sessions: Blake Ops' }, wait));
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', { name: 'End sessions' }),
  );

  expect(
    await screen.findByText('The account changed at the same time. Try again.', {}, wait),
  ).toBeVisible();
});

test('a session that has ended goes to sign-in', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    ...list,
    'POST /api/platform/staff/s2/suspend': new Response(null, { status: 401 }),
  });
  const { router } = open('/staff');

  await user.click(await screen.findByRole('button', { name: 'Suspend: Blake Ops' }, wait));
  await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Suspend' }));

  expect(
    await screen.findByRole('heading', { name: 'Sign in to the admin app' }, wait),
  ).toBeVisible();
  expect(router.state.location.pathname).toBe('/sign-in');
});

test('a list that fails to load says so', async () => {
  serve({ ...session, 'GET /api/platform/staff': problem(500, 'server.error') });
  open('/staff');

  expect(await screen.findByText(/The staff list didn.t load/, {}, wait)).toBeVisible();
});
