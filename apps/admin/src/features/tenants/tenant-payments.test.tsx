import { screen, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, plans, serve, standardPlan, tenantPayments } from '../../test/serve';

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
  storeCount: 2,
  hosts: [{ host: 'harbor-north.demo.localhost', isPrimary: true }],
  createdAt: '2026-12-18T01:00:00Z',
  etag: '"AAAAAAAAB9E="',
};
const session = {
  'GET /api/platform/auth/session': Response.json(fullSession),
  'GET /api/platform/tenants/t1': Response.json(tenant),
  'GET /api/platform/tenants/t1/members': Response.json({ members: [] }),
  'GET /api/platform/tenants/t1/stores': Response.json({ stores: [] }),
  'GET /api/platform/plans': Response.json({ plans }),
  'GET /api/platform/tenants/t1/plan': Response.json(standardPlan),
};
const store = (id: string, name: string, extra: Record<string, unknown> = {}) => ({
  storeId: id,
  storeName: name,
  webCard: true,
  webWallets: true,
  posCash: true,
  posCard: true,
  kioskCard: true,
  tipsEnabled: false,
  tipPercentages: [10, 15, 20],
  deliveryFeeMinor: 0,
  saved: false,
  etag: '"AAAAAAAAAAA="',
  ...extra,
});

test('staff see the account, where its keys are kept and each store settings', async () => {
  serve({
    ...session,
    'GET /api/platform/tenants/t1/payments': Response.json({
      ...tenantPayments,
      currency: 'NZD',
      stores: [
        store('s1', 'Midtown'),
        store('s2', 'Uptown', {
          webCard: false,
          webWallets: false,
          posCash: false,
          tipsEnabled: true,
          tipPercentages: [18, 20],
          deliveryFeeMinor: 499,
          surcharge: {
            name: 'Weekend rate',
            percent: 12.5,
            onSundays: true,
            dates: ['2026-12-25', '2027-01-01'],
          },
          saved: true,
        }),
      ],
    }),
  });
  open('/tenants/t1');

  const section = await screen.findByRole('region', { name: 'Payments' }, wait);
  const stores = await within(section).findByRole('list', { name: 'Store payment settings' }, wait);
  expect(within(section).getByText(/payments go to the platform's test account/)).toBeVisible();
  expect(within(section).getByText('Stripe acct_demo_us (test, USD, US)')).toBeVisible();
  expect(within(section).getByText('Payments:Stripe:US:SecretKey')).toBeVisible();
  expect(within(section).getByText('Payments:Stripe:US:WebhookSecret')).toBeVisible();
  expect(within(stores).getByText('Midtown (defaults)')).toBeVisible();
  expect(within(stores).getByText('Takes storefront cards, POS cards, kiosk cards.')).toBeVisible();
  expect(
    within(stores).getByText(/Tips offered: 18%, 20%\. Delivery fee 4\.99 NZD\./),
  ).toBeVisible();
  expect(
    within(stores).getByText('Weekend rate: 12.5% on Sundays and 2 listed dates.'),
  ).toBeVisible();
});

test('a failed load says so', async () => {
  serve({
    ...session,
    'GET /api/platform/tenants/t1/payments': new Response(null, { status: 500 }),
  });
  open('/tenants/t1');

  const section = await screen.findByRole('region', { name: 'Payments' }, wait);
  expect(await within(section).findByText(/payment settings didn.t load/, {}, wait)).toBeVisible();
});
