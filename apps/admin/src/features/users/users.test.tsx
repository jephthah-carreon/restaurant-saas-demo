import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, plans, problem, serve, standardPlan } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const session = {
  'GET /api/platform/auth/session': Response.json(fullSession),
  'GET /api/platform/tenants/t1/stores': Response.json({ stores: [] }),
  'GET /api/platform/plans': Response.json({ plans }),
  'GET /api/platform/tenants/t1/plan': Response.json(standardPlan),
};
const demoSession = {
  'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo: true }),
};
const account = {
  id: 'u1',
  email: 'sam@harbor.test',
  isDemoPersona: false,
  isLocked: false,
  mfaEnabled: true,
  memberships: [
    {
      tenantId: 't1',
      tenantSlug: 'harbor-north',
      tenantName: 'Harbor North',
      membershipId: 'm1',
      displayName: 'Sam',
      role: 'Manager',
      isOwner: false,
    },
  ],
};
const tenant = {
  id: 't1',
  slug: 'harbor-north',
  name: 'Harbor North',
  market: 'us',
  currency: 'USD',
  timeZone: 'America/New_York',
  status: 'active',
  isSeeded: false,
  isVisitors: false,
  storeCount: 1,
  hosts: [{ host: 'harbor-north.demo.localhost', isPrimary: true }],
  createdAt: '2026-12-18T01:00:00Z',
  etag: '"AAAAAAAAB9E="',
};

function member(overrides: Record<string, unknown>) {
  return {
    membershipId: 'm1',
    userId: 'u1',
    displayName: 'Olive',
    email: 'olive@harbor.test',
    role: 'Owner',
    isOwner: true,
    status: 'active',
    isLocked: false,
    mfaEnabled: false,
    isDemoPersona: false,
    ...overrides,
  };
}

const olive = member({});
const mo = member({
  membershipId: 'm2',
  userId: 'u2',
  displayName: 'Mo',
  email: 'mo@harbor.test',
  role: 'Manager',
  isOwner: false,
});

test('finding an account shows where the person belongs, linking to each tenant', async () => {
  const user = userEvent.setup();
  serve({ ...session, 'GET /api/platform/users': Response.json(account) });
  const { router } = open('/users');

  await user.type(await screen.findByLabelText('Email', {}, wait), 'sam@harbor.test');
  await user.click(screen.getByRole('button', { name: 'Find' }));

  expect(await screen.findByRole('heading', { name: 'sam@harbor.test' }, wait)).toBeVisible();
  expect(router.state.location.search).toEqual({ email: 'sam@harbor.test' });
  expect(screen.getByRole('link', { name: 'Harbor North' })).toHaveAttribute('href', '/tenants/t1');
  expect(screen.getByText(/as Sam, Manager/)).toBeVisible();
});

test('an email with no account says so', async () => {
  serve({ ...session, 'GET /api/platform/users': problem(404, 'not_found') });
  open('/users?email=nobody%40harbor.test');

  expect(
    await screen.findByText('No account has the email nobody@harbor.test.', {}, wait),
  ).toBeVisible();
});

test('finding the same email again retries a lookup that failed', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/users': [problem(404, 'not_found'), Response.json(account)],
  });
  open('/users?email=sam%40harbor.test');
  await screen.findByText('No account has the email sam@harbor.test.', {}, wait);

  await user.click(screen.getByRole('button', { name: 'Find' }));

  expect(await screen.findByRole('heading', { name: 'sam@harbor.test' }, wait)).toBeVisible();
});

test("withdrawing a tenant's only invite says so", async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants/t1/members': [
      Response.json({ members: [member({ userId: null, displayName: 'Ivy', status: 'invited' })] }),
      Response.json({ members: [] }),
    ],
    'DELETE /api/platform/tenants/t1/owners/m1': new Response(null, { status: 204 }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Withdraw invite' }, wait));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Withdraw invite' }),
  );

  const status = await screen.findByText("Ivy's invite was withdrawn.", {}, wait);
  await waitFor(() => expect(status).toHaveFocus());
  expect(screen.getByText('No one has joined or been invited yet.')).toBeVisible();
});

test('locking asks first, then shows the account locked', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/users': Response.json(account),
    'POST /api/platform/users/u1/lock': Response.json({ ...account, isLocked: true }),
  });
  open('/users?email=sam%40harbor.test');

  await user.click(await screen.findByRole('button', { name: 'Lock account' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Lock account' }));

  expect(await screen.findByText('Account locked.', {}, wait)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Unlock account' })).toBeVisible();
  expect(
    sent.filter((request) => request.method === 'POST').map((request) => request.path),
  ).toEqual(['/api/platform/users/u1/lock']);
});

test('a refused action shows the reason', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/users': Response.json(account),
    'POST /api/platform/users/u1/sign-out': problem(403, 'demo.action_blocked', {
      detail: 'Demo accounts are shared.',
    }),
  });
  open('/users?email=sam%40harbor.test');

  await user.click(await screen.findByRole('button', { name: 'Sign out everywhere' }, wait));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Sign out everywhere' }),
  );

  expect(await screen.findByText('Demo accounts are shared.', {}, wait)).toBeVisible();
});

test('a demo account and a demo admin get no actions', async () => {
  serve({
    ...demoSession,
    'GET /api/platform/users': Response.json({ ...account, isDemoPersona: true }),
  });
  open('/users?email=sam%40harbor.test');

  expect(await screen.findByText(/shared demo account/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Lock account' })).toBeNull();
});

test('a tenant lists its members, Owners first, and invites an Owner', async () => {
  const user = userEvent.setup();
  const invited = member({
    membershipId: 'm3',
    userId: null,
    displayName: 'Ivy',
    email: 'ivy@harbor.test',
    status: 'invited',
  });
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants/t1/members': [
      Response.json({ members: [olive, mo] }),
      Response.json({ members: [invited, olive, mo] }),
    ],
    'POST /api/platform/tenants/t1/owners': Response.json(invited, { status: 201 }),
  });
  open('/tenants/t1');

  const list = await screen.findByRole('list', { name: 'Members' }, wait);
  expect(
    within(list)
      .getAllByRole('listitem')
      .map((item) => item.textContent),
  ).toEqual([expect.stringContaining('Olive'), expect.stringContaining('Mo')]);
  await user.type(screen.getByLabelText("Owner's email"), 'ivy@harbor.test');
  await user.type(screen.getByLabelText("Owner's name"), 'Ivy');
  await user.click(screen.getByRole('button', { name: 'Send invite' }));

  expect(await screen.findByText('Invite sent to ivy@harbor.test.', {}, wait)).toBeVisible();
  expect(sent.find((request) => request.method === 'POST')?.body).toEqual({
    email: 'ivy@harbor.test',
    displayName: 'Ivy',
  });
  expect(await screen.findByRole('button', { name: 'Withdraw invite' }, wait)).toBeVisible();
});

test('making a member an Owner sends who moves to Manager', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants/t1/members': Response.json({ members: [olive, mo] }),
    'POST /api/platform/tenants/t1/ownership': Response.json({
      members: [
        { ...mo, role: 'Owner', isOwner: true },
        { ...olive, role: 'Manager', isOwner: false },
      ],
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Make Owner' }, wait));
  const dialog = await screen.findByRole('dialog');
  expect(within(dialog).getByLabelText('Owner who becomes a Manager')).toHaveValue('m1');
  await user.click(within(dialog).getByRole('button', { name: 'Transfer ownership' }));

  expect(await screen.findByText('Mo is now an Owner.', {}, wait)).toBeVisible();
  expect(sent.find((request) => request.method === 'POST')?.body).toEqual({
    fromMembershipId: 'm1',
    toMembershipId: 'm2',
  });
});

test('removing the last Owner shows why it was refused', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants/t1/members': Response.json({ members: [olive, mo] }),
    'DELETE /api/platform/tenants/t1/owners/m1': problem(409, 'member.last_owner', {
      detail: "This is the restaurant's only Owner who has joined and can sign in.",
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Remove Owner' }, wait));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove Owner' }),
  );

  expect(
    await screen.findByText(
      "This is the restaurant's only Owner who has joined and can sign in.",
      {},
      wait,
    ),
  ).toBeVisible();
});

test.each([{ isSeeded: true }, { isVisitors: true }])(
  'a demo restaurant (%o) shows its members without changes',
  async (kind) => {
    serve({
      ...session,
      'GET /api/platform/tenants/t1': Response.json({ ...tenant, ...kind }),
      'GET /api/platform/tenants/t1/members': Response.json({ members: [olive, mo] }),
    });
    open('/tenants/t1');

    expect(await screen.findByText('Olive', {}, wait)).toBeVisible();
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Remove Owner' })).toBeNull());
    expect(screen.queryByRole('button', { name: 'Make Owner' })).toBeNull();
    expect(screen.queryByLabelText("Owner's email")).toBeNull();
  },
);
