import { focusManager } from '@tanstack/react-query';
import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import {
  fullSession,
  open,
  plans,
  problem,
  serve,
  standardPlan,
  tenantPayments,
} from '../../test/serve';
import { tenantQuery } from './tenants-query';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const etag = '"AAAAAAAAB9E="';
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
  etag,
};
const session = {
  'GET /api/platform/auth/session': Response.json(fullSession),
  'GET /api/platform/tenants/t1/members': Response.json({ members: [] }),
  'GET /api/platform/tenants/t1/stores': Response.json({ stores: [] }),
  'GET /api/platform/plans': Response.json({ plans }),
  'GET /api/platform/tenants/t1/plan': Response.json(standardPlan),
};

test('a restaurant with its own database shows why its data is not here, and can still be suspended', async () => {
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json({ ...tenant, storeCount: null }),
  });
  open('/tenants/t1');

  expect(await screen.findByText(/database of its own/, {}, wait)).toBeVisible();
  expect(await screen.findByRole('button', { name: 'Suspend tenant' })).toBeVisible();
  expect(screen.queryByRole('heading', { name: 'Details' })).not.toBeInTheDocument();
  expect(screen.queryByText('Stores')).not.toBeInTheDocument();
});

test('creating a tenant sends its fields and opens it', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'POST /api/platform/tenants': Response.json(tenant, { status: 201 }),
    'GET /api/platform/tenants/t1': Response.json(tenant),
  });
  const { router } = open('/tenants/new');

  await user.type(await screen.findByLabelText('Slug', {}, wait), 'harbor-north');
  await user.type(screen.getByLabelText('Name'), 'Harbor North');
  await user.selectOptions(screen.getByLabelText('Market'), 'au');
  expect(screen.getByLabelText('Currency')).toHaveValue('AUD');
  await user.selectOptions(screen.getByLabelText('Currency'), 'NZD');
  await user.type(screen.getByLabelText('Time zone'), 'Pacific/Auckland');
  await user.click(screen.getByRole('button', { name: 'Create tenant' }));

  await waitFor(() => expect(router.state.location.pathname).toBe('/tenants/t1'), wait);
  expect(sent.find((request) => request.method === 'POST')?.body).toEqual({
    slug: 'harbor-north',
    name: 'Harbor North',
    market: 'au',
    currency: 'NZD',
    timeZone: 'Pacific/Auckland',
  });
});

test('a slug outside the rules is caught before sending, and a taken one is shown on the field', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'POST /api/platform/tenants': problem(409, 'tenant.slug_taken', {
      detail: 'Another tenant has the slug harbor-north.',
    }),
  });
  open('/tenants/new');

  await user.type(await screen.findByLabelText('Slug', {}, wait), 'Harbor North');
  await user.type(screen.getByLabelText('Name'), 'Harbor North');
  await user.type(screen.getByLabelText('Time zone'), 'America/New_York');
  await user.click(screen.getByRole('button', { name: 'Create tenant' }));
  expect(screen.getByLabelText('Slug')).toHaveAccessibleDescription(/lower-case letters/);
  expect(sent.filter((request) => request.method === 'POST')).toEqual([]);

  await user.clear(screen.getByLabelText('Slug'));
  await user.type(screen.getByLabelText('Slug'), 'harbor-north');
  await user.click(screen.getByRole('button', { name: 'Create tenant' }));

  await waitFor(() =>
    expect(screen.getByLabelText('Slug')).toHaveAccessibleDescription(
      /Another tenant has the slug harbor-north/,
    ),
  );
});

test('saving sends the version read, and a stale version offers a reload', async () => {
  const user = userEvent.setup();
  const renamed = { ...tenant, name: 'Harbor Renamed', etag: '"AAAAAAAAB9I="' };
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': [Response.json(tenant), Response.json(renamed)],
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'PUT /api/platform/tenants/t1': problem(412, 'request.precondition_failed'),
  });
  open('/tenants/t1');

  const name = await screen.findByLabelText('Name', {}, wait);
  await user.clear(name);
  await user.type(name, 'Harbor East');
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  expect(await screen.findByRole('button', { name: 'Reload' })).toBeVisible();
  expect(sent.find((request) => request.method === 'PUT')).toMatchObject({
    ifMatch: etag,
    body: { name: 'Harbor East' },
  });
  expect(screen.getByRole('button', { name: 'Save changes' })).toHaveAttribute(
    'aria-disabled',
    'true',
  );

  await user.click(screen.getByRole('button', { name: 'Reload' }));

  await waitFor(() => expect(screen.getByLabelText('Name')).toHaveValue('Harbor Renamed'));
  expect(screen.getByRole('button', { name: 'Save changes' })).not.toHaveAttribute(
    'aria-disabled',
    'true',
  );
});

test('a saved change shows and refreshes the version', async () => {
  const user = userEvent.setup();
  const saved = { ...tenant, timeZone: 'America/Chicago', etag: '"AAAAAAAAB9I="' };
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'PUT /api/platform/tenants/t1': [Response.json(saved), Response.json(saved)],
  });
  open('/tenants/t1');

  const zone = await screen.findByLabelText('Time zone', {}, wait);
  await user.clear(zone);
  await user.type(zone, 'America/Chicago');
  await user.click(screen.getByRole('button', { name: 'Save changes' }));
  expect(await screen.findByText('Saved.')).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  await waitFor(() => expect(sent.filter((request) => request.method === 'PUT')).toHaveLength(2));
  expect(
    sent.filter((request) => request.method === 'PUT').map((request) => request.ifMatch),
  ).toEqual([etag, '"AAAAAAAAB9I="']);
});

test('a new currency shows in the stores and payments on the page', async () => {
  const user = userEvent.setup();
  const pier = {
    id: 's1',
    slug: 'pier',
    name: 'Pier',
    timeZone: 'America/New_York',
    taxMarket: 'us',
    status: 'active',
    etag: '"s-1"',
  };
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants/t1/stores': [
      Response.json({ stores: [pier] }),
      Response.json({ stores: [{ ...pier, taxMarket: 'au', etag: '"s-2"' }] }),
    ],
    'GET /api/platform/tenants/t1/payments': [
      Response.json(tenantPayments),
      Response.json({ ...tenantPayments, currency: 'AUD' }),
    ],
    'PUT /api/platform/tenants/t1': Response.json({ ...tenant, market: 'au', currency: 'AUD' }),
  });
  open('/tenants/t1');

  expect(await screen.findByText(/pier, America\/New_York, US tax/, {}, wait)).toBeVisible();
  await user.selectOptions(screen.getByLabelText('Market'), 'au');
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  expect(
    await screen.findByText(/pier, America\/New_York, Australia and New Zealand tax/),
  ).toBeVisible();
  await waitFor(() =>
    expect(within(screen.getByRole('region', { name: 'Payments' })).getByText(/AUD/)).toBeVisible(),
  );
});

test('a tenant that is loading or fails to load has its own title', async () => {
  serve({
    ...session,
    'GET /api/platform/tenants/t1': problem(500, 'server.error'),
  });
  document.title = 'Tenants · Admin';
  open('/tenants/t1');

  expect(await screen.findByText(/The tenant didn't load/, {}, wait)).toBeVisible();
  expect(document.title).toBe('Tenant · Admin');
});

test('suspending asks first, then shows the new status', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'POST /api/platform/tenants/t1/suspend': Response.json({ ...tenant, status: 'suspended' }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Suspend tenant' }, wait));
  const dialog = screen.getByRole('dialog', { name: 'Suspend Harbor North?' });
  await user.click(within(dialog).getByRole('button', { name: 'Suspend tenant' }));

  expect(await screen.findByRole('button', { name: 'Reactivate tenant' })).toBeVisible();
  expect(screen.getByText('Suspended')).toBeVisible();
  expect(screen.getByText('Tenant suspended.')).toBeVisible();
  expect(screen.getByRole('heading', { name: 'Status' })).toHaveFocus();
  expect(
    sent.filter((request) => request.method === 'POST').map((request) => request.path),
  ).toEqual(['/api/platform/tenants/t1/suspend']);
});

test('deleting sends the version and goes back to the list', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'DELETE /api/platform/tenants/t1': new Response(null, { status: 204 }),
  });
  const { router } = open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Delete tenant' }, wait));
  await user.click(
    within(screen.getByRole('dialog', { name: 'Delete Harbor North?' })).getByRole('button', {
      name: 'Delete tenant',
    }),
  );

  await waitFor(() => expect(router.state.location.pathname).toBe('/'), wait);
  expect(sent.find((request) => request.method === 'DELETE')).toMatchObject({ ifMatch: etag });
});

test('a shared demo restaurant can be renamed but not suspended, deleted or moved to another market', async () => {
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json({ ...tenant, isSeeded: true }),
  });
  open('/tenants/t1');

  expect(await screen.findByText(/one of the demo’s shared restaurants/, {}, wait)).toBeVisible();
  expect(screen.getByLabelText('Name')).toBeEnabled();
  expect(screen.getByLabelText('Market')).toBeDisabled();
  expect(screen.getByLabelText('Currency')).toBeDisabled();
  expect(screen.queryByRole('button', { name: 'Suspend tenant' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Delete tenant' })).toBeNull();
});

test('a tenant that no longer exists says so', async () => {
  serve({ ...session, 'GET /api/platform/tenants/t1': problem(404, 'request.not_found') });
  open('/tenants/t1');

  expect(await screen.findByRole('heading', { name: 'Tenant not found' }, wait)).toBeVisible();
});

test('reactivating announces the new status and keeps focus in the section', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json({ ...tenant, status: 'suspended' }),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'POST /api/platform/tenants/t1/reactivate': Response.json(tenant),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Reactivate tenant' }, wait));

  expect(await screen.findByText('Tenant reactivated.')).toBeVisible();
  expect(screen.getByRole('heading', { name: 'Status' })).toHaveFocus();
  expect(screen.getByRole('button', { name: 'Suspend tenant' })).toBeVisible();
});

test('unsaved edits survive a suspension', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'POST /api/platform/tenants/t1/suspend': Response.json({
      ...tenant,
      status: 'suspended',
      etag: '"AAAAAAAAB9I="',
    }),
    'PUT /api/platform/tenants/t1': Response.json({
      ...tenant,
      name: 'Harbor Draft',
      status: 'suspended',
    }),
  });
  open('/tenants/t1');

  const name = await screen.findByLabelText('Name', {}, wait);
  await user.clear(name);
  await user.type(name, 'Harbor Draft');
  await user.click(screen.getByRole('button', { name: 'Suspend tenant' }));
  await user.click(
    within(screen.getByRole('dialog', { name: 'Suspend Harbor North?' })).getByRole('button', {
      name: 'Suspend tenant',
    }),
  );

  expect(await screen.findByText('Tenant suspended.')).toBeVisible();
  expect(screen.getByLabelText('Name')).toHaveValue('Harbor Draft');
  expect(screen.queryByText(/Someone changed this tenant/)).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  await waitFor(() =>
    expect(sent.find((request) => request.method === 'PUT')).toMatchObject({
      ifMatch: '"AAAAAAAAB9I="',
      body: { name: 'Harbor Draft' },
    }),
  );
});

test('a suspension that also carries someone else’s edit stops the save', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'POST /api/platform/tenants/t1/suspend': Response.json({
      ...tenant,
      status: 'suspended',
      timeZone: 'America/Chicago',
      etag: '"AAAAAAAAB9I="',
    }),
  });
  open('/tenants/t1');

  const name = await screen.findByLabelText('Name', {}, wait);
  await user.type(name, ' Draft');
  await user.click(screen.getByRole('button', { name: 'Suspend tenant' }));
  await user.click(
    within(screen.getByRole('dialog', { name: 'Suspend Harbor North?' })).getByRole('button', {
      name: 'Suspend tenant',
    }),
  );

  expect(await screen.findByText('Tenant suspended.')).toBeVisible();
  expect(
    screen
      .getAllByRole('status')
      .filter((region) => region.textContent?.includes('Someone changed this tenant')),
  ).toHaveLength(1);
  expect(screen.getByRole('button', { name: 'Save changes' })).toHaveAttribute(
    'aria-disabled',
    'true',
  );
  expect(sent.filter((request) => request.method === 'PUT')).toEqual([]);
});

test('cancelling the MFA check on suspend leaves the tenant as it was, with no error', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(tenant),
    'POST /api/platform/tenants/t1/suspend': problem(403, 'auth.step_up_required'),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Suspend tenant' }, wait));
  await user.click(
    within(screen.getByRole('dialog', { name: 'Suspend Harbor North?' })).getByRole('button', {
      name: 'Suspend tenant',
    }),
  );
  await user.click(await screen.findByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.queryByRole('alert')).toBeNull();
  expect(screen.getByRole('button', { name: 'Suspend tenant' })).not.toHaveAttribute(
    'aria-disabled',
    'true',
  );
  expect(
    sent.filter((request) => request.method === 'POST').map((request) => request.path),
  ).toEqual(['/api/platform/tenants/t1/suspend']);
});

test('a delete refused for a stale version reloads the tenant and says why', async () => {
  const user = userEvent.setup();
  const renamed = { ...tenant, name: 'Harbor Renamed', etag: '"AAAAAAAAB9I="' };
  serve({
    ...session,
    'GET /api/platform/tenants/t1': [Response.json(tenant), Response.json(renamed)],
    'DELETE /api/platform/tenants/t1': problem(412, 'request.precondition_failed'),
  });
  const { router } = open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Delete tenant' }, wait));
  await user.click(
    within(screen.getByRole('dialog', { name: 'Delete Harbor North?' })).getByRole('button', {
      name: 'Delete tenant',
    }),
  );

  expect(await screen.findByRole('alert')).toHaveTextContent(/so it wasn’t deleted/);
  expect(await screen.findByRole('heading', { level: 1, name: 'Harbor Renamed' })).toBeVisible();
  expect(router.state.location.pathname).toBe('/tenants/t1');
});

test('renaming a shared demo restaurant sends its own market and currency', async () => {
  const user = userEvent.setup();
  const seeded = { ...tenant, isSeeded: true };
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json(seeded),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
    'PUT /api/platform/tenants/t1': Response.json({ ...seeded, name: 'Harbor Renamed' }),
  });
  open('/tenants/t1');

  const name = await screen.findByLabelText('Name', {}, wait);
  await user.clear(name);
  await user.type(name, 'Harbor Renamed');
  await user.click(screen.getByRole('button', { name: 'Save changes' }));

  expect(await screen.findByText('Saved.')).toBeVisible();
  expect(sent.find((request) => request.method === 'PUT')?.body).toEqual({
    name: 'Harbor Renamed',
    market: 'us',
    currency: 'USD',
    timeZone: 'America/New_York',
  });
});

test.each([
  ['its visitor', true, 0],
  ['staff', false, 1],
])(
  "%s on a visitor's own restaurant: delete, and suspend only as staff",
  async (_, isDemo, count) => {
    serve({
      'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo }),
      'GET /api/platform/tenants/t1': Response.json({ ...tenant, isVisitors: true }),
    });
    open('/tenants/t1');

    expect(await screen.findByRole('button', { name: 'Delete tenant' }, wait)).toBeVisible();
    await waitFor(() =>
      expect(screen.queryAllByRole('button', { name: 'Suspend tenant' })).toHaveLength(count),
    );
  },
);

test('a demo admin can look at a restaurant that staff made but not change it', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo: true }),
    'GET /api/platform/tenants/t1': Response.json(tenant),
  });
  open('/tenants/t1');

  expect(await screen.findByText(/can look at this restaurant/, {}, wait)).toBeVisible();
  for (const name of ['Save changes', 'Suspend tenant', 'Delete tenant']) {
    expect(screen.queryByRole('button', { name })).toBeNull();
  }
});

test("deleting a visitor's own restaurant says that it goes for good", async () => {
  serve({
    ...session,
    'GET /api/platform/tenants/t1': Response.json({ ...tenant, isVisitors: true }),
  });
  open('/tenants/t1');

  await userEvent.click(await screen.findByRole('button', { name: 'Delete tenant' }, wait));

  const dialog = await screen.findByRole('dialog', { name: 'Delete Harbor North?' });
  expect(dialog).toHaveTextContent(
    'It is cleared away for good, with its orders, menu and history.',
  );
  expect(dialog).not.toHaveTextContent('can’t be used again');
});

test('demo admins see no way to create a tenant', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo: true }),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
  });
  const { router } = open('/');

  expect(await screen.findByText('No tenants yet.', {}, wait)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'New tenant' })).toBeNull();

  await router.navigate({ to: '/tenants/new' });

  expect(await screen.findByText(/can’t create tenants/, {}, wait)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Create tenant' })).toBeDisabled();
});

test('a change saved elsewhere while editing stops the save instead of overwriting it', async () => {
  const user = userEvent.setup();
  const theirs = { ...tenant, timeZone: 'America/Chicago', etag: '"AAAAAAAAB9I="' };
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': [Response.json(tenant), Response.json(theirs)],
  });
  open('/tenants/t1');

  const name = await screen.findByLabelText('Name', {}, wait);
  await user.clear(name);
  await user.type(name, 'Harbor Mine');
  act(() => {
    focusManager.setFocused(false);
    focusManager.setFocused(true);
  });

  expect(await screen.findByRole('button', { name: 'Reload' })).toBeVisible();
  expect(screen.getByLabelText('Name')).toHaveValue('Harbor Mine');
  expect(screen.getByRole('button', { name: 'Save changes' })).toHaveAttribute(
    'aria-disabled',
    'true',
  );
  expect(sent.filter((request) => request.method === 'PUT')).toEqual([]);
  focusManager.setFocused(undefined);
});

test('a change saved elsewhere is shown at once when nothing was being edited', async () => {
  const theirs = { ...tenant, timeZone: 'America/Chicago', etag: '"AAAAAAAAB9I="' };
  serve({
    ...session,
    'GET /api/platform/tenants/t1': [Response.json(tenant), Response.json(theirs)],
  });
  open('/tenants/t1');

  await screen.findByLabelText('Name', {}, wait);
  act(() => {
    focusManager.setFocused(false);
    focusManager.setFocused(true);
  });

  await waitFor(() => expect(screen.getByLabelText('Time zone')).toHaveValue('America/Chicago'));
  expect(screen.queryByText(/Someone changed this tenant/)).toBeNull();
  expect(screen.getByRole('button', { name: 'Save changes' })).not.toHaveAttribute(
    'aria-disabled',
    'true',
  );
  focusManager.setFocused(undefined);
});

test('a tenant that fails to load again keeps the page and what was typed', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/tenants/t1': [Response.json(tenant), problem(500, 'server.error')],
  });
  const { queryClient } = open('/tenants/t1');
  const name = await screen.findByLabelText('Name', {}, wait);
  await user.clear(name);
  await user.type(name, 'Red Door');

  await act(async () => {
    await queryClient.refetchQueries({ queryKey: tenantQuery('t1').queryKey });
    await new Promise((resolve) => setTimeout(resolve, 50));
  });

  expect(queryClient.getQueryState(tenantQuery('t1').queryKey)?.status).toBe('error');
  expect(screen.getByLabelText('Name')).toHaveValue('Red Door');
  expect(screen.queryByText(/The tenant didn't load/)).toBeNull();
  expect(document.title).toBe('Harbor North · Admin');
});
