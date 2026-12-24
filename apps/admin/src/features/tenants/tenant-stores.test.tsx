import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, plans, problem, serve, standardPlan } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const tenant = {
  id: 't1',
  slug: 'harbor-north',
  name: 'Harbor North',
  market: 'au',
  currency: 'AUD',
  timeZone: 'Australia/Sydney',
  status: 'active',
  isSeeded: false,
  isVisitors: false,
  storeCount: 1,
  hosts: [{ host: 'harbor-north.demo.localhost', isPrimary: true }],
  createdAt: '2026-12-18T01:00:00Z',
  etag: '"AAAAAAAAB9E="',
};
const uptown = {
  id: 's1',
  slug: 'uptown',
  name: 'Uptown',
  timeZone: 'America/Chicago',
  taxMarket: 'us',
  status: 'active',
  etag: '"AAAAAAAAB9I="',
};
const stores = '/api/platform/tenants/t1/stores';
const session = {
  'GET /api/platform/auth/session': Response.json(fullSession),
  'GET /api/platform/tenants/t1': Response.json(tenant),
  'GET /api/platform/tenants/t1/members': Response.json({ members: [] }),
  'GET /api/platform/plans': Response.json({ plans }),
  'GET /api/platform/tenants/t1/plan': Response.json(standardPlan),
};

const storeList = () => screen.findByRole('list', { name: 'Stores' }, wait);

test('adding a store starts from the tenant’s time zone and market and lists it', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${stores}`]: [Response.json({ stores: [] }), Response.json({ stores: [uptown] })],
    [`POST ${stores}`]: Response.json(uptown, { status: 201 }),
  });
  open('/tenants/t1');

  expect(await screen.findByText('No stores yet.', {}, wait)).toBeVisible();
  expect(await screen.findByLabelText('Store tax market', {}, wait)).toHaveValue('au');
  await user.type(screen.getByLabelText('Store name'), 'Uptown');
  await user.type(screen.getByLabelText('Store slug'), 'uptown');
  await user.click(screen.getByRole('button', { name: 'Add store' }));

  expect(await screen.findByText('Uptown added.', {}, wait)).toBeVisible();
  expect(within(await storeList()).getByText('Uptown')).toBeVisible();
  expect(screen.getByLabelText('Store name')).toHaveValue('');
  expect(screen.getByLabelText('Store slug')).toHaveValue('');
  expect(sent.find((request) => request.method === 'POST')?.body).toEqual({
    name: 'Uptown',
    slug: 'uptown',
    timeZone: 'Australia/Sydney',
    taxMarket: 'au',
  });
});

test('a slug outside the rules is caught before sending, and a taken one is shown on the field', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${stores}`]: Response.json({ stores: [uptown] }),
    [`POST ${stores}`]: problem(409, 'store.slug_taken', {
      detail: 'This restaurant already has, or had, a store at /uptown.',
    }),
  });
  open('/tenants/t1');

  await user.type(await screen.findByLabelText('Store name', {}, wait), 'Second');
  await user.type(screen.getByLabelText('Store slug'), 'Up Town');
  await user.click(screen.getByRole('button', { name: 'Add store' }));
  await waitFor(() =>
    expect(screen.getByLabelText('Store slug')).toHaveAccessibleDescription(/lower-case letters/),
  );
  expect(sent.filter((request) => request.method === 'POST')).toEqual([]);

  await user.clear(screen.getByLabelText('Store slug'));
  await user.type(screen.getByLabelText('Store slug'), 'uptown');
  await user.click(screen.getByRole('button', { name: 'Add store' }));
  await waitFor(
    () => expect(screen.getByLabelText('Store slug')).toHaveAccessibleDescription(/already has/),
    wait,
  );
});

test('editing a store sends the version read, and a stale one says so', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${stores}`]: [
      Response.json({ stores: [uptown] }),
      Response.json({
        stores: [{ ...uptown, timeZone: 'America/Denver', etag: '"AAAAAAAAB9M="' }],
      }),
    ],
    [`PUT ${stores}/s1`]: [
      problem(412, 'request.precondition_failed'),
      Response.json({ ...uptown, taxMarket: 'au' }),
    ],
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Edit Uptown' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.selectOptions(within(dialog).getByLabelText('Store tax market'), 'au');
  await user.click(within(dialog).getByRole('button', { name: 'Save store' }));
  expect(await within(dialog).findByText(/Someone changed this store/, {}, wait)).toBeVisible();
  expect(within(dialog).getByRole('button', { name: 'Save store' })).toBeDisabled();

  await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
  await waitFor(
    () => expect(within(dialog).getByLabelText('Store time zone')).toHaveValue('America/Denver'),
    wait,
  );
  expect(within(dialog).getByLabelText('Store time zone')).toHaveFocus();
  await user.selectOptions(within(dialog).getByLabelText('Store tax market'), 'au');
  await user.click(within(dialog).getByRole('button', { name: 'Save store' }));
  expect(await screen.findByText('Uptown saved.', {}, wait)).toBeInTheDocument();
  expect(sent.filter((request) => request.method === 'PUT')).toMatchObject([
    { ifMatch: uptown.etag, body: { timeZone: 'America/Chicago', taxMarket: 'au' } },
    { ifMatch: '"AAAAAAAAB9M="', body: { timeZone: 'America/Denver', taxMarket: 'au' } },
  ]);
});

test('a reload that fails keeps the dialog, and one answered after Cancel leaves a reopened dialog alone', async () => {
  const user = userEvent.setup();
  let answer: (response: Response) => void = () => undefined;
  const sent = serve({
    ...session,
    [`GET ${stores}`]: [
      Response.json({ stores: [uptown] }),
      () => Promise.reject(new TypeError('offline')),
      () => new Promise<Response>((resolve) => (answer = resolve)),
    ],
    [`PUT ${stores}/s1`]: problem(412, 'request.precondition_failed'),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Edit Uptown' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save store' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }, wait));
  expect(await within(dialog).findByRole('alert', {}, wait)).toBeVisible();

  await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
  await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.getByText(/list may be out of date/)).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Edit Uptown' }));
  const again = await screen.findByRole('dialog');
  answer(Response.json({ stores: [{ ...uptown, name: 'Uptown East', etag: '"AAAAAAAAB9M="' }] }));
  expect(await screen.findByText('Uptown East', {}, wait)).toBeInTheDocument();
  expect(screen.queryByText(/list may be out of date/)).toBeNull();
  await user.click(within(again).getByRole('button', { name: 'Save store' }));
  expect(await within(again).findByText(/Someone changed this store/, {}, wait)).toBeVisible();
  expect(
    sent.filter((request) => request.method === 'PUT').map((request) => request.ifMatch),
  ).toEqual([uptown.etag, uptown.etag]);
});

test('changing the tenant’s market changes what a new store starts from', async () => {
  const user = userEvent.setup();
  const moved = { ...tenant, market: 'us', currency: 'USD', etag: '"AAAAAAAAB9M="' };
  serve({
    ...session,
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    [`GET ${stores}`]: Response.json({ stores: [] }),
    'PUT /api/platform/tenants/t1': Response.json(moved),
  });
  open('/tenants/t1');

  await user.type(await screen.findByLabelText('Store name', {}, wait), 'Uptown');
  await user.selectOptions(screen.getByLabelText('Market'), 'us');
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  await waitFor(() => expect(screen.getByLabelText('Store tax market')).toHaveValue('us'), wait);
  expect(screen.getByLabelText('Store name')).toHaveValue('Uptown');
});

test('deactivating asks first, and reactivating doesn’t', async () => {
  const user = userEvent.setup();
  const inactive = { ...uptown, status: 'inactive' };
  serve({
    ...session,
    [`GET ${stores}`]: [
      Response.json({ stores: [uptown] }),
      Response.json({ stores: [inactive] }),
      Response.json({ stores: [uptown] }),
    ],
    [`POST ${stores}/s1/deactivate`]: Response.json(inactive),
    [`POST ${stores}/s1/reactivate`]: Response.json(uptown),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Deactivate Uptown' }, wait));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Deactivate store' }),
  );
  expect(await screen.findByText('Uptown is inactive.', {}, wait)).toBeInTheDocument();

  await user.click(await screen.findByRole('button', { name: 'Reactivate Uptown' }, wait));
  expect(await screen.findByText('Uptown is active again.', {}, wait)).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: 'Deactivate Uptown' }, wait)).toBeVisible();
});

test('a refused deactivation says why', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    [`GET ${stores}`]: Response.json({ stores: [uptown] }),
    [`POST ${stores}/s1/deactivate`]: problem(409, 'request.conflict', {
      detail: 'This store changed at the same moment. Refresh and try again.',
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Deactivate Uptown' }, wait));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Deactivate store' }),
  );

  expect(await screen.findByText(/changed at the same moment/, {}, wait)).toBeVisible();
});

test.each([
  ['a shared demo restaurant', { ...tenant, isSeeded: true }, fullSession],
  ['a demo admin', tenant, { ...fullSession, isDemo: true }],
])('%s shows stores without changes', async (_, shown, signedIn) => {
  serve({
    ...session,
    'GET /api/platform/auth/session': Response.json(signedIn),
    'GET /api/platform/tenants/t1': Response.json(shown),
    [`GET ${stores}`]: Response.json({ stores: [uptown] }),
  });
  open('/tenants/t1');

  expect(within(await storeList()).getByText('Uptown')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Edit Uptown' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Deactivate Uptown' })).toBeNull();
  expect(screen.queryByLabelText('Store name')).toBeNull();
});

test('stores that fail to load say so', async () => {
  serve({ ...session, [`GET ${stores}`]: problem(500, 'server.error') });
  open('/tenants/t1');

  expect(await screen.findByText(/store list didn’t load/, {}, { timeout: 12000 })).toBeVisible();
}, 15000);

test('a store change refused because the session ended goes to sign-in', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    [`GET ${stores}`]: Response.json({ stores: [uptown] }),
    [`POST ${stores}/s1/deactivate`]: new Response(null, { status: 401 }),
  });
  const { router } = open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Deactivate Uptown' }, wait));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Deactivate store' }),
  );

  expect(
    await screen.findByRole('heading', { name: 'Sign in to the admin app' }, wait),
  ).toBeVisible();
  expect(router.state.location.pathname).toBe('/sign-in');
});
