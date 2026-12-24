import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, plans, problem, serve, standardPlan } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const tenant = {
  id: 't1',
  slug: 'harbor-north',
  name: 'Harbor North',
  market: 'us',
  currency: 'USD',
  timeZone: 'America/Chicago',
  status: 'active',
  isSeeded: false,
  isVisitors: false,
  storeCount: 1,
  hosts: [{ host: 'harbor-north.demo.localhost', isPrimary: true }],
  createdAt: '2026-12-18T01:00:00Z',
  etag: '"AAAAAAAAB9E="',
};
const device = (id: string, name: string, type: 'pos' | 'kiosk', status: string) => ({
  id,
  storeId: 's1',
  storeName: 'Uptown',
  type,
  name,
  status,
  pairingCodeExpiresAt: null,
  readerId: null,
  lastSeenAt: null,
  allowCash: true,
  idleResetSeconds: 90,
  etag: '"AAAAAAAAB9I="',
});
const till = device('d1', 'Front counter', 'pos', 'active');
const kiosk = device('d2', 'Lobby kiosk', 'kiosk', 'disabled');
const devices = '/api/platform/tenants/t1/devices';
const session = {
  'GET /api/platform/auth/session': Response.json(fullSession),
  'GET /api/platform/tenants/t1': Response.json(tenant),
  'GET /api/platform/tenants/t1/members': Response.json({ members: [] }),
  'GET /api/platform/tenants/t1/stores': Response.json({ stores: [] }),
  'GET /api/platform/plans': Response.json({ plans }),
  'GET /api/platform/tenants/t1/plan': Response.json(standardPlan),
};
const deviceList = () => screen.findByRole('list', { name: 'POS terminals and kiosks' }, wait);

test('staff see each device and disable one after confirming', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${devices}`]: [
      Response.json({ devices: [till, kiosk] }),
      Response.json({ devices: [{ ...till, status: 'disabled' }, kiosk] }),
    ],
    [`POST ${devices}/d1/disable`]: Response.json({ ...till, status: 'disabled' }),
  });
  open('/tenants/t1');

  const list = await deviceList();
  expect(within(list).getByText('POS at Uptown, active')).toBeVisible();
  expect(within(list).getByText('Kiosk at Uptown, disabled')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Disable Lobby kiosk' })).toBeNull();
  expect(screen.getByText('3 of 10')).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Disable Front counter' }));
  expect(await screen.findByRole('dialog', { name: 'Disable Front counter?' })).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Disable device' }));

  expect(await screen.findByText('Front counter is disabled.')).toHaveFocus();
  expect(within(list).getByText('POS at Uptown, disabled')).toBeVisible();
  expect(sent.filter((request) => request.method === 'POST').map(({ path }) => path)).toEqual([
    `${devices}/d1/disable`,
  ]);
});

test('a refused disable says why and keeps the list', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    [`GET ${devices}`]: Response.json({ devices: [till] }),
    [`POST ${devices}/d1/disable`]: problem(403, 'demo.action_blocked', {
      detail: "This is one of the demo's shared restaurants, so its devices can't change.",
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Disable Front counter' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Disable device' }));

  expect(await screen.findByRole('alert')).toHaveTextContent('shared restaurants');
  expect(within(await deviceList()).getByText('POS at Uptown, active')).toBeVisible();
});

test.each([
  ['a shared demo restaurant', { ...tenant, isSeeded: true }, fullSession],
  ['a demo admin', tenant, { ...fullSession, isDemo: true }],
])('%s shows devices without changes', async (_, shown, signedIn) => {
  serve({
    ...session,
    'GET /api/platform/auth/session': Response.json(signedIn),
    'GET /api/platform/tenants/t1': Response.json(shown),
    [`GET ${devices}`]: Response.json({ devices: [till] }),
  });
  open('/tenants/t1');

  expect(within(await deviceList()).getByText('Front counter')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Disable Front counter' })).toBeNull();
});

test('a tenant without devices says so', async () => {
  serve({ ...session });
  open('/tenants/t1');
  expect(await screen.findByText('No devices yet.', {}, wait)).toBeVisible();
});

test('devices that fail to load say so', async () => {
  serve({ ...session, [`GET ${devices}`]: problem(500, 'server.error') });
  open('/tenants/t1');

  expect(await screen.findByText(/device list didn’t load/, {}, { timeout: 12000 })).toBeVisible();
});
