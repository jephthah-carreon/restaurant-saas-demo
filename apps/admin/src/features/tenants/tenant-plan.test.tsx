import { screen, waitFor } from '@testing-library/react';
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
  etag: standardPlan.etag,
};
const path = '/api/platform/tenants/t1/plan';
const session = {
  'GET /api/platform/auth/session': Response.json(fullSession),
  'GET /api/platform/tenants/t1': Response.json(tenant),
  'GET /api/platform/tenants/t1/members': Response.json({ members: [] }),
  'GET /api/platform/tenants/t1/stores': Response.json({ stores: [] }),
  'GET /api/platform/plans': Response.json({ plans }),
  [`GET ${path}`]: Response.json(standardPlan),
};
const starterPlan = {
  ...standardPlan,
  plan: plans[0],
  features: standardPlan.features.map((feature) => ({
    ...feature,
    enabled: feature.key !== 'delivery',
  })),
  etag: '"AAAAAAAAB9I="',
};

test('the plan shows its use against the limits', async () => {
  serve(session);
  open('/tenants/t1');

  expect(await screen.findByLabelText('Plan', {}, wait)).toHaveValue('standard');
  expect(screen.getByText('2 of 5')).toBeVisible();
  expect(screen.getByText('4 of 25')).toBeVisible();
  expect(screen.getByLabelText('Delivery')).toBeChecked();
});

test('saving sends the plan and the features left on, and the details form stays usable', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    'GET /api/platform/tenants/t1': [
      Response.json(tenant),
      Response.json({ ...tenant, etag: starterPlan.etag }),
    ],
    [`PUT ${path}`]: Response.json(starterPlan),
    'PUT /api/platform/tenants/t1': Response.json({ ...tenant, etag: '"AAAAAAAAB9M="' }),
  });
  open('/tenants/t1');

  await user.selectOptions(await screen.findByLabelText('Plan', {}, wait), 'starter');
  await user.click(screen.getByLabelText('Delivery'));
  await user.click(screen.getByRole('button', { name: 'Save plan' }));

  expect(await screen.findByText('Plan and features saved.', {}, wait)).toBeVisible();
  expect(screen.getByText('2 of 1')).toBeVisible();
  await waitFor(() => expect(screen.getByText('Plan and features saved.')).toHaveFocus());
  const put = sent.find((request) => request.method === 'PUT');
  expect(put?.body).toEqual({ plan: 'starter', features: ['devices', 'promo-codes'] });
  expect(put?.ifMatch).toBe(standardPlan.etag);

  await waitFor(() => expect(screen.getByRole('button', { name: 'Save changes' })).toBeEnabled());
  expect(screen.queryByText(/Someone changed this tenant/)).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Save changes' }));
  await waitFor(
    () =>
      expect(
        sent.find((request) => request.method === 'PUT' && request.path.endsWith('/t1'))?.ifMatch,
      ).toBe(starterPlan.etag),
    wait,
  );
});

test('a change made elsewhere must be reloaded before saving again', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${path}`]: [Response.json(standardPlan), Response.json(starterPlan)],
    [`PUT ${path}`]: [problem(412, 'request.precondition_failed'), Response.json(starterPlan)],
  });
  open('/tenants/t1');

  await user.selectOptions(await screen.findByLabelText('Plan', {}, wait), 'business');
  await user.click(screen.getByRole('button', { name: 'Save plan' }));
  const reload = await screen.findByRole('button', { name: 'Reload plan' }, wait);
  expect(
    screen
      .getAllByRole('status')
      .filter((region) => region.textContent?.includes('Someone changed this tenant')),
  ).toHaveLength(1);
  await user.click(reload);

  await waitFor(() => expect(screen.getByLabelText('Plan')).toHaveValue('starter'), wait);
  expect(screen.getByLabelText('Delivery')).not.toBeChecked();
  expect(screen.queryByRole('button', { name: 'Reload plan' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Save plan' }));
  await waitFor(() =>
    expect(
      sent.filter((request) => request.method === 'PUT').map((request) => request.ifMatch),
    ).toEqual([standardPlan.etag, starterPlan.etag]),
  );
});

test('a failed save keeps the choice and says so', async () => {
  const user = userEvent.setup();
  serve({ ...session, [`PUT ${path}`]: problem(500, 'server.error') });
  open('/tenants/t1');

  await user.selectOptions(await screen.findByLabelText('Plan', {}, wait), 'business');
  await user.click(screen.getByRole('button', { name: 'Save plan' }));

  expect(await screen.findByRole('alert', {}, wait)).toBeVisible();
  expect(screen.getByLabelText('Plan')).toHaveValue('business');
  expect(screen.getByRole('button', { name: 'Save plan' })).toBeEnabled();
});

test.each([
  ['a shared demo restaurant', { ...tenant, isSeeded: true }, fullSession],
  ['a demo admin', tenant, { ...fullSession, isDemo: true }],
])('%s shows the plan and can’t change it', async (_, shown, staff) => {
  serve({
    ...session,
    'GET /api/platform/auth/session': Response.json(staff),
    'GET /api/platform/tenants/t1': Response.json(shown),
  });
  open('/tenants/t1');

  expect(await screen.findByLabelText('Plan', {}, wait)).toBeDisabled();
  expect(screen.getByLabelText('Devices')).toBeDisabled();
  expect(screen.queryByRole('button', { name: 'Save plan' })).toBeNull();
});

test('a plan that fails to load says so', async () => {
  serve({ ...session, [`GET ${path}`]: problem(500, 'server.error') });
  open('/tenants/t1');

  expect(await screen.findByText(/The plan didn.t load/, {}, wait)).toBeVisible();
});

test('a store past the limit shows the plan’s reason', async () => {
  const user = userEvent.setup();
  const detail =
    'The Starter plan allows 1 active store. Deactivate one or move the tenant to a larger plan.';
  serve({
    ...session,
    'POST /api/platform/tenants/t1/stores': problem(409, 'plan.limit_reached', { detail }),
  });
  open('/tenants/t1');

  await user.type(await screen.findByLabelText('Store name', {}, wait), 'Uptown');
  await user.type(screen.getByLabelText('Store slug'), 'uptown');
  await user.click(screen.getByRole('button', { name: 'Add store' }));

  expect(await screen.findByText(detail, {}, wait)).toBeVisible();
  expect(screen.getByLabelText('Store slug')).not.toBeInvalid();
});
